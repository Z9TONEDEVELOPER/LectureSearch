using System.Security.Claims;
using LectureSearch.Domain.Entities;
using LectureSearch.Infrastructure.AI;
using LectureSearch.Infrastructure.Persistence;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace LectureSearch.Api.Controllers;

public sealed record UpdateLanguageModelSettingsRequest(string Provider, string Model, string? ApiKey, bool ClearApiKey = false);

[Authorize]
[ApiController]
[Route("api/v1/account/language-model")]
public sealed class LanguageModelSettingsController : ControllerBase
{
    private const string ProtectorPurpose = "LectureSearch.UserLanguageModelApiKey.v1";
    private readonly LectureSearchDbContext _db;
    private readonly IDataProtector _protector;
    private readonly IConfiguration _configuration;

    public LanguageModelSettingsController(
        LectureSearchDbContext db,
        IDataProtectionProvider protectionProvider,
        IConfiguration configuration)
    {
        _db = db;
        _protector = protectionProvider.CreateProtector(ProtectorPurpose);
        _configuration = configuration;
    }

    [HttpGet]
    public async Task<IActionResult> Get(CancellationToken ct)
    {
        var ownerId = GetOwnerId();
        var settings = await _db.UserLanguageModelSettings.AsNoTracking()
            .SingleOrDefaultAsync(x => x.OwnerId == ownerId, ct);
        var serverProvider = _configuration["LLM:Provider"];
        var serverProviderConfigured = string.Equals(serverProvider, "GigaChat", StringComparison.OrdinalIgnoreCase)
            ? !string.IsNullOrWhiteSpace(_configuration["LLM:ClientId"]) &&
              !string.IsNullOrWhiteSpace(_configuration["LLM:ClientSecret"])
            : !string.IsNullOrWhiteSpace(_configuration["LLM:Endpoint"]);
        return Ok(new
        {
            configured = settings is not null,
            provider = settings?.Provider ?? "",
            model = settings?.Model ?? "",
            hasApiKey = settings is not null,
            serverProviderConfigured
        });
    }

    [HttpPut]
    public async Task<IActionResult> Update(UpdateLanguageModelSettingsRequest request, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(request.Provider) || request.Provider.Length > 40 ||
            !LanguageModelServiceFactory.TryGetUserProviderEndpoint(request.Provider, out _))
            return ValidationProblem("Select a supported API-key provider.");
        if (string.IsNullOrWhiteSpace(request.Model) || request.Model.Trim().Length > 200)
            return ValidationProblem("Model is required and cannot exceed 200 characters.");
        if (request.ApiKey?.Length > 4000)
            return ValidationProblem("API key cannot exceed 4000 characters.");

        var ownerId = GetOwnerId();
        var settings = await _db.UserLanguageModelSettings
            .SingleOrDefaultAsync(x => x.OwnerId == ownerId, ct);

        if (request.ClearApiKey)
        {
            if (settings is not null) _db.UserLanguageModelSettings.Remove(settings);
            await _db.SaveChangesAsync(ct);
            return Ok(new { configured = false, hasApiKey = false });
        }

        var apiKey = request.ApiKey?.Trim();
        var protectedKey = string.IsNullOrWhiteSpace(apiKey)
            ? settings?.ProtectedApiKey
            : _protector.Protect(apiKey);
        if (string.IsNullOrWhiteSpace(protectedKey))
            return ValidationProblem("Enter an API key to save these settings.");

        if (settings is null)
            _db.UserLanguageModelSettings.Add(new UserLanguageModelSettings(
                ownerId, request.Provider, request.Model, protectedKey));
        else
            settings.Update(request.Provider, request.Model, protectedKey);

        await _db.SaveChangesAsync(ct);
        return Ok(new { configured = true, provider = request.Provider.Trim(), model = request.Model.Trim(), hasApiKey = true });
    }

    private Guid GetOwnerId()
    {
        var value = User.FindFirstValue(ClaimTypes.NameIdentifier);
        return Guid.TryParse(value, out var id) ? id : throw new UnauthorizedAccessException();
    }
}
