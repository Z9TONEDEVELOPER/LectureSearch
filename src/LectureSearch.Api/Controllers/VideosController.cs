using System.Security.Claims;
using System.Security.Cryptography;
using LectureSearch.Application.Abstractions.Storage;
using LectureSearch.Domain.Entities;
using LectureSearch.Domain.Enums;
using LectureSearch.Infrastructure.Persistence;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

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
    public async Task<IActionResult> List([FromQuery] int page = 1, [FromQuery] int pageSize = 20, CancellationToken ct = default)
    {
        var ownerId = GetOwnerId();
        var isAdmin = User.IsInRole("Administrator");
        pageSize = Math.Clamp(pageSize, 1, 100);
        var query = _db.Videos.AsNoTracking();
        if (!isAdmin) query = query.Where(x => x.OwnerId == ownerId);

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

        var maxBytes = long.Parse(_config["Media:MaxUploadSizeBytes"] ?? "2147483648");
        if (file.Length > maxBytes) return ValidationProblem("File exceeds configured size limit");

        await using var probe = file.OpenReadStream();
        var signature = new byte[Math.Min(16, file.Length)];
        await probe.ReadExactlyAsync(signature.AsMemory(0, signature.Length), ct);
        probe.Position = 0;

        if (!IsMp4(signature) && !IsWebM(signature))
            return ValidationProblem("The file is not a valid MP4 or WebM container");

        var title = Request.Form["title"].FirstOrDefault();
        if (string.IsNullOrWhiteSpace(title)) title = Path.GetFileNameWithoutExtension(file.FileName);

        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        var buffer = new byte[81920];
        int read;
        while ((read = await probe.ReadAsync(buffer.AsMemory(0, buffer.Length), ct)) > 0)
            hash.AppendData(buffer.AsSpan(0, read));
        probe.Position = 0;
        var key = await _storage.SaveAsync(probe, file.FileName, file.ContentType, ct);

        var checksum = Convert.ToHexString(hash.GetHashAndReset()).ToLowerInvariant();
        var video = new Video(GetOwnerId(), title, Request.Form["description"].FirstOrDefault(),
            file.FileName, key, file.ContentType, file.Length, checksum);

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
        return Ok(video);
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
        var job = new ProcessingJob(id, int.Parse(_config["Processing:MaxAttempts"] ?? "3"));
        video.Queue();
        _db.ProcessingJobs.Add(job);
        await _db.SaveChangesAsync(ct);
        return Accepted(new { processingJobId = job.Id, status = "Queued" });
    }

    [HttpDelete("{id:guid}")]
    public async Task<IActionResult> Delete(Guid id, CancellationToken ct)
    {
        var video = await _db.Videos.FirstOrDefaultAsync(x => x.Id == id, ct);
        if (video is null) return NotFound();
        if (!CanAccess(video)) return StatusCode(403);
        await _storage.DeleteAsync(video.StorageKey, ct);
        _db.Videos.Remove(video);
        await _db.SaveChangesAsync(ct);
        return NoContent();
    }

    [AllowAnonymous]
    [HttpGet("{id:guid}/stream")]
    public async Task<IActionResult> Stream(Guid id, CancellationToken ct)
    {
        var video = await _db.Videos.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id, ct);
        if (video is null) return NotFound();
        if (!User.Identity?.IsAuthenticated == true || !CanAccess(video)) return StatusCode(403);

        var stream = await _storage.OpenReadAsync(video.StorageKey, ct);
        return await ServeRangeAsync(stream, video.MimeType, video.Id.ToString(), ct);
    }

    private async Task<IActionResult> ServeRangeAsync(Stream stream, string contentType, string name, CancellationToken ct)
    {
        var length = stream.CanSeek ? stream.Length : 0;
        var range = Request.Headers.Range.FirstOrDefault();
        if (string.IsNullOrEmpty(range) || !range.StartsWith("bytes=", StringComparison.OrdinalIgnoreCase) || length == 0)
            return File(stream, contentType, enableRangeProcessing: true);

        var parts = range[6..].Split('-', 2);
        if (!long.TryParse(parts[0], out var start) || !long.TryParse(parts.ElementAtOrDefault(1), out var end) || end == 0)
            end = length - 1;
        end = Math.Min(end, length - 1);
        if (start > end || end >= length) return StatusCode(416);

        stream.Position = start;
        Response.StatusCode = 206;
        Response.Headers.AcceptRanges = "bytes";
        Response.Headers.ContentRange = $"bytes {start}-{end}/{length}";
        Response.ContentLength = end - start + 1;
        Response.ContentType = contentType;

        var remaining = end - start + 1;
        var buffer = new byte[81920];
        while (remaining > 0)
        {
            var read = await stream.ReadAsync(buffer.AsMemory(0, (int)Math.Min(buffer.Length, remaining)), ct);
            if (read == 0) break;
            await Response.Body.WriteAsync(buffer.AsMemory(0, read), ct);
            remaining -= read;
        }
        await stream.DisposeAsync();
        return new EmptyResult();
    }

    private Guid GetOwnerId()
    {
        var value = User.FindFirstValue(ClaimTypes.NameIdentifier);
        return Guid.TryParse(value, out var id) ? id : throw new UnauthorizedAccessException();
    }

    private bool CanAccess(Video video) => User.IsInRole("Administrator") || video.OwnerId == GetOwnerId();

    private static bool IsMp4(byte[] data) => data.Length >= 12 && data[4] == 0x66 && data[5] == 0x74 && data[6] == 0x79 && data[7] == 0x70;
    private static bool IsWebM(byte[] data) => data.Length >= 4 && data[0] == 0x1A && data[1] == 0x45 && data[2] == 0xDF && data[3] == 0xA3;
}
