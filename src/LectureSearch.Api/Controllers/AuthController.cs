using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using LectureSearch.Infrastructure.Persistence;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;

namespace LectureSearch.Api.Controllers;

public sealed record RegisterRequest(string Email, string Password, string? DisplayName);
public sealed record LoginRequest(string Email, string Password);
public sealed record RefreshRequest(string RefreshToken);
public sealed record AuthResponse(string AccessToken, DateTimeOffset AccessTokenExpiresAt, string RefreshToken);

[ApiController]
[Route("api/v1/auth")]
public sealed class AuthController : ControllerBase
{
    private readonly UserManager<ApplicationUser> _users;
    private readonly LectureSearchDbContext _db;
    private readonly IConfiguration _config;

    public AuthController(UserManager<ApplicationUser> users, LectureSearchDbContext db, IConfiguration config)
    {
        _users = users;
        _db = db;
        _config = config;
    }

    [HttpPost("register")]
    public async Task<IActionResult> Register(RegisterRequest request, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(request.Email) || string.IsNullOrWhiteSpace(request.Password))
            return ValidationProblem("Email and password are required");

        var user = new ApplicationUser
        {
            Id = Guid.NewGuid(),
            Email = request.Email.Trim(),
            UserName = request.Email.Trim(),
            EmailConfirmed = true
        };
        var result = await _users.CreateAsync(user, request.Password);
        if (!result.Succeeded) return ValidationProblem(string.Join("; ", result.Errors.Select(x => x.Description)));
        var roleResult = await _users.AddToRoleAsync(user, "User");
        if (!roleResult.Succeeded)
        {
            await _users.DeleteAsync(user);
            return Problem("The account was created but could not be assigned its default role",
                statusCode: StatusCodes.Status500InternalServerError);
        }
        return await IssueTokensAsync(user, ct);
    }

    [HttpPost("login")]
    public async Task<IActionResult> Login(LoginRequest request, CancellationToken ct)
    {
        var user = await _users.FindByEmailAsync(request.Email.Trim());
        if (user is null || !await _users.CheckPasswordAsync(user, request.Password))
            return Unauthorized(new ProblemDetails { Title = "Invalid credentials", Status = 401 });
        return await IssueTokensAsync(user, ct);
    }

    [Authorize]
    [HttpGet("me")]
    public async Task<IActionResult> Me()
    {
        var id = User.FindFirstValue(ClaimTypes.NameIdentifier);
        var user = id is null ? null : await _users.FindByIdAsync(id);
        if (user is null) return Unauthorized();
        var roles = await _users.GetRolesAsync(user);
        var ownerId = user.Id;
        var videos = _db.Videos.AsNoTracking();
        if (!roles.Contains("Administrator")) videos = videos.Where(x => x.OwnerId == ownerId);
        var totalVideos = await videos.CountAsync();
        var readyVideos = await videos.CountAsync(x => x.Status == LectureSearch.Domain.Enums.VideoStatus.Ready);
        var failedVideos = await videos.CountAsync(x =>
            x.Status == LectureSearch.Domain.Enums.VideoStatus.Failed ||
            x.Status == LectureSearch.Domain.Enums.VideoStatus.Cancelled);
        return Ok(new
        {
            user.Id,
            user.Email,
            Roles = roles,
            TotalVideos = totalVideos,
            ReadyVideos = readyVideos,
            ProcessingVideos = totalVideos - readyVideos - failedVideos,
            FailedVideos = failedVideos
        });
    }

    [HttpPost("refresh")]
    public async Task<IActionResult> Refresh(RefreshRequest request, CancellationToken ct)
    {
        var hash = ComputeHash(request.RefreshToken);
        var token = await _db.RefreshTokens.FirstOrDefaultAsync(x => x.TokenHash == hash && x.RevokedAt == null && x.ExpiresAt > DateTimeOffset.UtcNow, ct);
        if (token is null) return Unauthorized();
        token.Revoke();
        await _db.SaveChangesAsync(ct);
        return await IssueTokensAsync(await _users.FindByIdAsync(token.UserId.ToString()) ?? throw new UnauthorizedAccessException(), ct);
    }

    [Authorize]
    [HttpPost("logout")]
    public async Task<IActionResult> Logout(RefreshRequest request, CancellationToken ct)
    {
        var hash = ComputeHash(request.RefreshToken);
        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (!Guid.TryParse(userId, out var ownerId)) return Unauthorized();
        var tokens = _db.RefreshTokens.Where(x => x.TokenHash == hash && x.UserId == ownerId);
        await foreach (var token in tokens.AsAsyncEnumerable().WithCancellation(ct)) token.Revoke();
        await _db.SaveChangesAsync(ct);
        return NoContent();
    }

    private async Task<IActionResult> IssueTokensAsync(ApplicationUser user, CancellationToken ct)
    {
        var accessMinutes = int.Parse(_config["Jwt:AccessTokenMinutes"] ?? "60");
        var expires = DateTimeOffset.UtcNow.AddMinutes(accessMinutes);
        var roles = await _users.GetRolesAsync(user);

        var claims = new List<Claim>
        {
            new(ClaimTypes.NameIdentifier, user.Id.ToString()),
            new(ClaimTypes.Name, user.UserName ?? user.Email ?? ""),
            new(ClaimTypes.Email, user.Email ?? "")
        };
        claims.AddRange(roles.Select(role => new Claim(ClaimTypes.Role, role)));

        var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(_config["Jwt:Key"]!));
        var credentials = new SigningCredentials(key, SecurityAlgorithms.HmacSha256);
        var jwt = new JwtSecurityToken(_config["Jwt:Issuer"], _config["Jwt:Audience"], claims,
            expires: expires.UtcDateTime, signingCredentials: credentials);

        var refresh = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
        _db.RefreshTokens.Add(new LectureSearch.Domain.Entities.RefreshToken(user.Id, ComputeHash(refresh),
            DateTimeOffset.UtcNow.AddDays(14)));
        await _db.SaveChangesAsync(ct);

        return Ok(new AuthResponse(new JwtSecurityTokenHandler().WriteToken(jwt), expires, refresh));
    }

    private static string ComputeHash(string value) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(value)));
}
