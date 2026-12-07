using System.Security.Claims;
using LectureSearch.Domain.Entities;
using LectureSearch.Infrastructure.Persistence;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace LectureSearch.Api.Controllers;

[Authorize]
[ApiController]
[Route("api/v1/videos/{videoId:guid}/transcript")]
public sealed class TranscriptsController : ControllerBase
{
    private readonly LectureSearchDbContext _db;

    public TranscriptsController(LectureSearchDbContext db) => _db = db;

    [HttpGet]
    public async Task<IActionResult> Get(Guid videoId, CancellationToken ct)
    {
        var video = await _db.Videos.AsNoTracking().FirstOrDefaultAsync(x => x.Id == videoId, ct);
        if (video is null) return NotFound();
        if (!CanAccess(video)) return StatusCode(403);

        var transcript = await _db.Transcripts.AsNoTracking().Where(x => x.VideoId == videoId)
            .OrderByDescending(x => x.CreatedAt).FirstOrDefaultAsync(ct);
        if (transcript is null) return Ok(new { transcript = (object?)null, segments = Array.Empty<object>() });

        var segments = await _db.TranscriptSegments.AsNoTracking().Where(x => x.TranscriptId == transcript.Id)
            .OrderBy(x => x.Sequence).ToListAsync(ct);
        return Ok(new { transcript, segments });
    }

    [HttpGet("segments")]
    public async Task<IActionResult> Segments(
        Guid videoId,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 100,
        [FromQuery] int? offset = null,
        [FromQuery] int? limit = null,
        CancellationToken ct = default)
    {
        var video = await _db.Videos.AsNoTracking().FirstOrDefaultAsync(x => x.Id == videoId, ct);
        if (video is null) return NotFound();
        if (!CanAccess(video)) return StatusCode(403);

        var transcript = await _db.Transcripts.Where(x => x.VideoId == videoId).OrderByDescending(x => x.CreatedAt).FirstOrDefaultAsync(ct);
        if (transcript is null) return Ok(new { total = 0, items = Array.Empty<TranscriptSegment>() });
        var query = _db.TranscriptSegments.AsNoTracking().Where(x => x.TranscriptId == transcript.Id);
        var total = await query.CountAsync(ct);
        var take = Math.Clamp(limit ?? pageSize, 1, 200);
        var skip = Math.Max(offset ?? (Math.Max(page, 1) - 1) * take, 0);
        var items = await query.OrderBy(x => x.Sequence).Skip(skip).Take(take).ToListAsync(ct);
        return Ok(new { total, offset = skip, limit = take, items });
    }

    private bool CanAccess(Video video)
    {
        if (User.IsInRole("Administrator") || video.OwnerId == Guid.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!)) return true;
        return false;
    }
}
