using System.Security.Claims;
using LectureSearch.Infrastructure.Persistence;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace LectureSearch.Api.Controllers;

public sealed record SearchRequest(string Query, Guid[]? VideoIds, Guid? CourseId, int Limit = 10, string Mode = "hybrid");

[Authorize]
[ApiController]
[Route("api/v1/search")]
public sealed class SearchController : ControllerBase
{
    private readonly LectureSearchDbContext _db;

    public SearchController(LectureSearchDbContext db) => _db = db;

    [HttpPost]
    public async Task<IActionResult> Search(SearchRequest request, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(request.Query)) return ValidationProblem("Query is required");
        var ownerId = Guid.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);
        var isAdmin = User.IsInRole("Administrator");

        var query = _db.SearchChunks.AsNoTracking().Join(_db.Videos.AsNoTracking(), c => c.VideoId, v => v.Id,
            (c, v) => new { Chunk = c, Video = v });
        if (!isAdmin) query = query.Where(x => x.Video.OwnerId == ownerId);
        if (request.VideoIds is { Length: > 0 }) query = query.Where(x => request.VideoIds.Contains(x.Chunk.VideoId));

        var term = request.Query.Trim();
        var matches = await query.Where(x => EF.Functions.ILike(x.Chunk.Text, $"%{term}%"))
            .OrderByDescending(x => x.Chunk.CreatedAt).Take(Math.Clamp(request.Limit, 1, 50)).ToListAsync(ct);

        var results = matches.Select(x => new
        {
            videoId = x.Video.Id,
            videoTitle = x.Video.Title,
            chunkId = x.Chunk.Id,
            text = x.Chunk.Text,
            startSeconds = x.Chunk.StartSeconds,
            endSeconds = x.Chunk.EndSeconds,
            score = 1.0
        });
        return Ok(new { results });
    }
}
