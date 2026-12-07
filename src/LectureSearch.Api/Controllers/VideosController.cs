using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using LectureSearch.Application.Abstractions.Storage;
using LectureSearch.Domain.Entities;
using LectureSearch.Domain.Enums;
using LectureSearch.Domain;
using LectureSearch.Infrastructure.Persistence;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;

namespace LectureSearch.Api.Controllers;

[Authorize]
[ApiController]
[Route("api/v1/videos")]
public sealed class VideosController : ControllerBase
{
    private readonly LectureSearchDbContext _db;
    private readonly IVideoStorage _storage;
    private readonly IConfiguration _config;

    public VideosController(LectureSearchDbContext db, IVideoStorage storage, IConfiguration config)
    {
        _db = db;
        _storage = storage;
        _config = config;
    }

    [HttpGet]
    public async Task<IActionResult> List(
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 20,
        [FromQuery] string? search = null,
        [FromQuery] VideoStatus? status = null,
        CancellationToken ct = default)
    {
        if (search?.Length > 200) return ValidationProblem("Search text cannot exceed 200 characters");
        var ownerId = GetOwnerId();
        var isAdmin = User.IsInRole("Administrator");
        pageSize = Math.Clamp(pageSize, 1, 100);
        page = Math.Clamp(page, 1, int.MaxValue / pageSize + 1);
        var query = _db.Videos.AsNoTracking();
        if (!isAdmin) query = query.Where(x => x.OwnerId == ownerId);
        if (!string.IsNullOrWhiteSpace(search))
        {
            var escapedSearch = search.Trim().Replace("\\", "\\\\").Replace("%", "\\%").Replace("_", "\\_");
            query = query.Where(x => EF.Functions.ILike(x.Title, $"%{escapedSearch}%"));
        }
        if (status.HasValue) query = query.Where(x => x.Status == status.Value);

        var total = await query.CountAsync(ct);
        var items = await query.OrderByDescending(x => x.CreatedAt).Skip((Math.Max(page, 1) - 1) * pageSize).Take(pageSize).ToListAsync(ct);
        return Ok(new { total, page, pageSize, items });
    }

    [HttpPost]
    [RequestSizeLimit(2147483648)]
    [RequestFormLimits(MultipartBodyLengthLimit = 2147483648)]
    public async Task<IActionResult> Upload(CancellationToken ct)
    {
        var file = Request.Form.Files.GetFile("file") ?? Request.Form.Files.FirstOrDefault();
        if (file is null || file.Length == 0) return ValidationProblem("Video file is required");
        if (file.Length < 12) return ValidationProblem("Video file is too small to be a valid MP4 or WebM container");

        var maxBytes = long.Parse(_config["Media:MaxUploadSizeBytes"] ?? "2147483648");
        if (file.Length > maxBytes) return ValidationProblem("File exceeds configured size limit");

        await using var probe = file.OpenReadStream();
        var signature = new byte[Math.Min(16, file.Length)];
        await probe.ReadExactlyAsync(signature.AsMemory(0, signature.Length), ct);
        probe.Position = 0;

        var extension = Path.GetExtension(file.FileName);
        var isMp4 = IsMp4(signature);
        var isWebM = IsWebM(signature);
        if (!(isMp4 && extension.Equals(".mp4", StringComparison.OrdinalIgnoreCase)) &&
            !(isWebM && extension.Equals(".webm", StringComparison.OrdinalIgnoreCase)))
            return ValidationProblem("The file is not a valid MP4 or WebM container");

        var mimeType = isMp4 ? "video/mp4" : "video/webm";
        if (!string.IsNullOrWhiteSpace(file.ContentType) &&
            file.ContentType != "application/octet-stream" &&
            !file.ContentType.Equals(mimeType, StringComparison.OrdinalIgnoreCase))
            return ValidationProblem("The file MIME type does not match its media format");

        var title = Request.Form["title"].FirstOrDefault();
        if (string.IsNullOrWhiteSpace(title)) title = Path.GetFileNameWithoutExtension(file.FileName);
        if (title.Length > 300) return ValidationProblem("Title cannot exceed 300 characters");
        if (file.FileName.Length > 500) return ValidationProblem("File name cannot exceed 500 characters");

        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        var buffer = new byte[81920];
        int read;
        while ((read = await probe.ReadAsync(buffer.AsMemory(0, buffer.Length), ct)) > 0)
            hash.AppendData(buffer.AsSpan(0, read));
        probe.Position = 0;
        var key = await _storage.SaveAsync(probe, file.FileName, mimeType, ct);

        var checksum = Convert.ToHexString(hash.GetHashAndReset()).ToLowerInvariant();
        var video = new Video(GetOwnerId(), title, Request.Form["description"].FirstOrDefault(),
            file.FileName, key, mimeType, file.Length, checksum);
        video.SetDeleteMediaAfterProcessing(
            bool.TryParse(Request.Form["deleteAfterProcessing"].FirstOrDefault(), out var deleteAfterProcessing) &&
            deleteAfterProcessing);

        var job = new ProcessingJob(video.Id, int.Parse(_config["Processing:MaxAttempts"] ?? "3"));
        video.Queue();
        _db.Videos.Add(video);
        _db.ProcessingJobs.Add(job);
        try
        {
            await _db.SaveChangesAsync(ct);
        }
        catch
        {
            await _storage.DeleteAsync(key, CancellationToken.None);
            throw;
        }

        return Accepted(new
        {
            videoId = video.Id,
            title = video.Title,
            status = video.Status.ToString(),
            processingJobId = job.Id
        });
    }

    [HttpPost("import")]
    public async Task<IActionResult> ImportFromUrl([FromBody] VideoUrlImportRequest request, CancellationToken ct)
    {
        if (!VideoSourceUrlPolicy.TryParse(request.Url, out _))
            return ValidationProblem("Use an HTTPS video link from YouTube, Vimeo, Dailymotion, Rutube, or VK Video.");
        if (request.Title?.Length > 300)
            return ValidationProblem("Title cannot exceed 300 characters");
        if (request.Description?.Length > 5000)
            return ValidationProblem("Description cannot exceed 5000 characters");

        var video = new Video(GetOwnerId(), request.Url, request.Title, request.Description);
        video.SetDeleteMediaAfterProcessing(request.DeleteAfterProcessing);
        var job = new ProcessingJob(video.Id, int.Parse(_config["Processing:MaxAttempts"] ?? "3"));
        video.Queue();
        _db.Videos.Add(video);
        _db.ProcessingJobs.Add(job);
        await _db.SaveChangesAsync(ct);

        return Accepted(new
        {
            videoId = video.Id,
            title = video.Title,
            status = video.Status.ToString(),
            processingJobId = job.Id
        });
    }

    [HttpGet("{id:guid}")]
    public async Task<IActionResult> Get(Guid id, CancellationToken ct)
    {
        var video = await _db.Videos.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id, ct);
        if (video is null) return NotFound();
        if (!CanAccess(video)) return StatusCode(403);
        VideoSourceUrlPolicy.TryCreateEmbedUrl(video.SourceUrl, out var embedUrl);
        return Ok(new
        {
            video.Id,
            video.Title,
            video.Description,
            video.Status,
            video.ErrorMessage,
            video.MediaAvailable,
            sourceUrl = video.SourceUrl,
            embedUrl
        });
    }

    [HttpGet("{id:guid}/status")]
    public async Task<IActionResult> Status(Guid id, CancellationToken ct)
    {
        var video = await _db.Videos.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id, ct);
        if (video is null) return NotFound();
        if (!CanAccess(video)) return StatusCode(403);
        var job = await _db.ProcessingJobs.AsNoTracking().Where(x => x.VideoId == id)
            .OrderByDescending(x => x.CreatedAt).FirstOrDefaultAsync(ct);
        return Ok(new { video.Status, video.ErrorMessage, job });
    }

    [HttpPost("{id:guid}/process")]
    public async Task<IActionResult> Process(Guid id, CancellationToken ct)
    {
        var video = await _db.Videos.FirstOrDefaultAsync(x => x.Id == id, ct);
        if (video is null) return NotFound();
        if (!CanAccess(video)) return StatusCode(403);
        var activeJob = await _db.ProcessingJobs.AsNoTracking().FirstOrDefaultAsync(
            x => x.VideoId == id && (x.Status == ProcessingJobStatus.Queued || x.Status == ProcessingJobStatus.Running), ct);
        if (activeJob is not null)
            return Accepted(new { processingJobId = activeJob.Id, status = activeJob.Status.ToString() });

        var job = new ProcessingJob(id, int.Parse(_config["Processing:MaxAttempts"] ?? "3"));
        video.Queue();
        _db.ProcessingJobs.Add(job);
        await _db.SaveChangesAsync(ct);
        return Accepted(new { processingJobId = job.Id, status = "Queued" });
    }

    [HttpPost("{id:guid}/stream-token")]
    public async Task<IActionResult> CreateStreamToken(Guid id, CancellationToken ct)
    {
        var video = await _db.Videos.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id, ct);
        if (video is null) return NotFound();
        if (!CanAccess(video)) return StatusCode(403);

        var expiresAt = DateTimeOffset.UtcNow.AddMinutes(5);
        var key = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(_config["Jwt:Key"]!));
        var token = new JwtSecurityToken(
            _config["Jwt:Issuer"],
            _config["Jwt:Audience"],
            [new Claim("video_id", video.Id.ToString()), new Claim(ClaimTypes.NameIdentifier, video.OwnerId.ToString())],
            expires: expiresAt.UtcDateTime,
            signingCredentials: new SigningCredentials(key, SecurityAlgorithms.HmacSha256));

        var signedToken = new JwtSecurityTokenHandler().WriteToken(token);
        return Ok(new { url = $"/api/v1/videos/{video.Id}/stream?token={Uri.EscapeDataString(signedToken)}", expiresAt });
    }

    [HttpDelete("{id:guid}")]
    public async Task<IActionResult> Delete(Guid id, CancellationToken ct)
    {
        var video = await _db.Videos.FirstOrDefaultAsync(x => x.Id == id, ct);
        if (video is null) return NotFound();
        if (!CanAccess(video)) return StatusCode(403);
        _db.Videos.Remove(video);
        await _db.SaveChangesAsync(ct);
        await _storage.DeleteAsync(video.StorageKey, ct);
        return NoContent();
    }

    [AllowAnonymous]
    [HttpGet("{id:guid}/stream")]
    public async Task<IActionResult> Stream(Guid id, [FromQuery] string? token, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(token)) return Unauthorized();

        ClaimsPrincipal principal;
        try
        {
            principal = new JwtSecurityTokenHandler().ValidateToken(token, new TokenValidationParameters
            {
                ValidateIssuer = true,
                ValidateAudience = true,
                ValidateLifetime = true,
                ValidateIssuerSigningKey = true,
                ValidIssuer = _config["Jwt:Issuer"],
                ValidAudience = _config["Jwt:Audience"],
                IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(_config["Jwt:Key"]!)),
                ClockSkew = TimeSpan.FromSeconds(5)
            }, out _);
        }
        catch (Exception ex) when (ex is SecurityTokenException or ArgumentException)
        {
            return Unauthorized();
        }

        if (!Guid.TryParse(principal.FindFirstValue("video_id"), out var tokenVideoId) || tokenVideoId != id)
            return Forbid();

        var video = await _db.Videos.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id, ct);
        if (video is null) return NotFound();
        if (!video.MediaAvailable) return StatusCode(StatusCodes.Status410Gone);

        var stream = await _storage.OpenReadAsync(video.StorageKey, ct);
        return File(stream, video.MimeType, enableRangeProcessing: true);
    }

    private Guid GetOwnerId()
    {
        var value = User.FindFirstValue(ClaimTypes.NameIdentifier);
        return Guid.TryParse(value, out var id) ? id : throw new UnauthorizedAccessException();
    }

    private bool CanAccess(Video video) => User.IsInRole("Administrator") || video.OwnerId == GetOwnerId();

    private static bool IsMp4(byte[] data) => data.Length >= 12 && data[4] == 0x66 && data[5] == 0x74 && data[6] == 0x79 && data[7] == 0x70;
    private static bool IsWebM(byte[] data) => data.Length >= 4 && data[0] == 0x1A && data[1] == 0x45 && data[2] == 0xDF && data[3] == 0xA3;

    public sealed record VideoUrlImportRequest(
        string Url, string? Title, string? Description, bool DeleteAfterProcessing = false);
}
