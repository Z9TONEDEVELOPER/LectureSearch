using System.Security.Claims;
using LectureSearch.Domain.Entities;
using LectureSearch.Infrastructure.Persistence;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace LectureSearch.Api.Controllers;

[Authorize]
[ApiController]
[Route("api/v1/videos/{videoId:guid}")]
public sealed class SummariesController : ControllerBase
{
    private readonly LectureSearchDbContext _db;

    public SummariesController(LectureSearchDbContext db) => _db = db;

    [HttpGet("summary")]
    public async Task<IActionResult> Summary(Guid videoId, CancellationToken ct)
    {
        var video = await _db.Videos.AsNoTracking().FirstOrDefaultAsync(x => x.Id == videoId, ct);
        if (video is null) return NotFound();
        if (!CanAccess(video)) return StatusCode(403);
        var summary = await _db.Summaries.AsNoTracking().Where(x => x.VideoId == videoId)
            .OrderByDescending(x => x.CreatedAt).FirstOrDefaultAsync(ct);
        return summary is null ? NotFound() : Ok(summary);
    }

    [HttpPost("summary/generate")]
    public async Task<IActionResult> GenerateSummary(Guid videoId, CancellationToken ct)
    {
        var video = await _db.Videos.FirstOrDefaultAsync(x => x.Id == videoId, ct);
        if (video is null) return NotFound();
        if (!CanAccess(video)) return StatusCode(403);
        var job = new ProcessingJob(videoId);
        _db.ProcessingJobs.Add(job);
        await _db.SaveChangesAsync(ct);
        return Accepted(new { processingJobId = job.Id, status = "Queued" });
    }

    [HttpGet("outline")]
    public async Task<IActionResult> Outline(Guid videoId, CancellationToken ct)
    {
        var video = await _db.Videos.AsNoTracking().FirstOrDefaultAsync(x => x.Id == videoId, ct);
        if (video is null) return NotFound();
        if (!CanAccess(video)) return StatusCode(403);
        var sections = await _db.Sections.AsNoTracking().Where(x => x.VideoId == videoId)
            .OrderBy(x => x.Sequence).ToListAsync(ct);
        return Ok(new { sections });
    }

    [HttpPost("outline/generate")]
    public async Task<IActionResult> GenerateOutline(Guid videoId, CancellationToken ct)
    {
        var video = await _db.Videos.FirstOrDefaultAsync(x => x.Id == videoId, ct);
        if (video is null) return NotFound();
        if (!CanAccess(video)) return StatusCode(403);
        var job = new ProcessingJob(videoId);
        _db.ProcessingJobs.Add(job);
        await _db.SaveChangesAsync(ct);
        return Accepted(new { processingJobId = job.Id, status = "Queued" });
    }

    private bool CanAccess(Video video) => User.IsInRole("Administrator") ||
        video.OwnerId == Guid.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);
}
