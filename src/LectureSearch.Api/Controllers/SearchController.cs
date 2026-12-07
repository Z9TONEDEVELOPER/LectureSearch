using System.Security.Claims;
using LectureSearch.Application.Abstractions.AI;
using LectureSearch.Infrastructure.Persistence;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Pgvector;

namespace LectureSearch.Api.Controllers;

public sealed record SearchRequest(string Query, Guid[]? VideoIds, Guid? CourseId, int Limit = 10, string Mode = "hybrid");

[Authorize]
[ApiController]
[Route("api/v1/search")]
public sealed class SearchController : ControllerBase
{
    private readonly LectureSearchDbContext _db;
    private readonly IEmbeddingService _embeddings;
    private readonly ILogger<SearchController> _logger;

    public SearchController(LectureSearchDbContext db, IEmbeddingService embeddings, ILogger<SearchController> logger)
    {
        _db = db;
        _embeddings = embeddings;
        _logger = logger;
    }

    [HttpPost]
    public async Task<IActionResult> Search(SearchRequest request, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(request.Query))
            return BadRequest(new ValidationProblemDetails
            {
                Errors = new Dictionary<string, string[]> { ["query"] = ["Query is required"] }
            });
        if (request.Query.Length > 1000)
            return BadRequest(new ValidationProblemDetails
            {
                Errors = new Dictionary<string, string[]> { ["query"] = ["Query cannot exceed 1000 characters"] }
            });
        if (request.CourseId is not null)
            return UnprocessableEntity(new ProblemDetails { Title = "Course search is not available yet", Status = 422 });

        var mode = request.Mode.Trim().ToLowerInvariant();
        if (mode is not ("hybrid" or "semantic" or "fulltext"))
            return BadRequest(new ValidationProblemDetails
            {
                Errors = new Dictionary<string, string[]> { ["mode"] = ["Mode must be hybrid, semantic, or fulltext"] }
            });

        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (!Guid.TryParse(userId, out var ownerId)) return Unauthorized();
        var isAdmin = User.IsInRole("Administrator");
        var includeVector = mode is "hybrid" or "semantic";
        var includeText = mode is "hybrid" or "fulltext";
        float[] vectorValues;
        try
        {
            vectorValues = includeVector
                ? await _embeddings.GenerateQueryAsync(request.Query.Trim(), ct)
                : new float[768];
        }
        catch (HttpRequestException ex)
        {
            _logger.LogError(ex, "Search embedding provider request failed");
            return StatusCode(StatusCodes.Status503ServiceUnavailable, new ProblemDetails
            {
                Title = "Сервис эмбеддингов недоступен.",
                Detail = "Проверьте адрес и доступность Embedding__Endpoint из контейнера API.",
                Status = StatusCodes.Status503ServiceUnavailable
            });
        }
        catch (InvalidOperationException ex)
        {
            _logger.LogError(ex, "Search embedding provider returned an invalid response");
            return StatusCode(StatusCodes.Status503ServiceUnavailable, new ProblemDetails
            {
                Title = "Сервис эмбеддингов вернул некорректный ответ.",
                Detail = "Проверьте модель и размерность эмбеддингов в конфигурации.",
                Status = StatusCodes.Status503ServiceUnavailable
            });
        }

        if (vectorValues.Length != _embeddings.Dimensions || vectorValues.Length != 768)
        {
            _logger.LogError("Search embedding provider returned {Dimensions} dimensions; expected {ExpectedDimensions}",
                vectorValues.Length, _embeddings.Dimensions);
            return StatusCode(StatusCodes.Status503ServiceUnavailable, new ProblemDetails
            {
                Title = "Сервис эмбеддингов вернул несовместимую размерность.",
                Detail = "Текущий поисковый индекс требует 768 измерений.",
                Status = StatusCodes.Status503ServiceUnavailable
            });
        }

        var vector = new Vector(vectorValues);
        var videoIds = request.VideoIds ?? [];
        var filterVideos = videoIds.Length > 0;
        var candidateLimit = Math.Clamp(request.Limit, 1, 50) * 5;
        var resultLimit = Math.Clamp(request.Limit, 1, 50);
        var term = request.Query.Trim();

        FormattableString sql = $"""
            WITH vector_matches AS (
                SELECT c."Id" AS "ChunkId", c."VideoId",
                       1.0 / (60 + ROW_NUMBER() OVER (ORDER BY c."Embedding" <=> {vector})) AS "RankScore"
                FROM "SearchChunks" AS c
                INNER JOIN "Videos" AS v ON v."Id" = c."VideoId"
                WHERE {includeVector}
                  AND c."Embedding" IS NOT NULL
                  AND c."EmbeddingModel" = {_embeddings.ModelName}
                  AND ({isAdmin} OR v."OwnerId" = {ownerId})
                  AND (NOT {filterVideos} OR c."VideoId" = ANY({videoIds}))
                ORDER BY c."Embedding" <=> {vector}
                LIMIT {candidateLimit}
            ),
            text_matches AS (
                SELECT c."Id" AS "ChunkId", c."VideoId",
                       1.0 / (60 + ROW_NUMBER() OVER (ORDER BY ts_rank_cd(
                           to_tsvector('simple', c."Text"),
                           websearch_to_tsquery('simple', {term})) DESC)) AS "RankScore"
                FROM "SearchChunks" AS c
                INNER JOIN "Videos" AS v ON v."Id" = c."VideoId"
                WHERE {includeText}
                  AND to_tsvector('simple', c."Text") @@ websearch_to_tsquery('simple', {term})
                  AND ({isAdmin} OR v."OwnerId" = {ownerId})
                  AND (NOT {filterVideos} OR c."VideoId" = ANY({videoIds}))
                ORDER BY ts_rank_cd(
                    to_tsvector('simple', c."Text"),
                    websearch_to_tsquery('simple', {term})) DESC
                LIMIT {candidateLimit}
            ),
            ranked AS (
                SELECT "ChunkId", "RankScore" FROM vector_matches
                UNION ALL
                SELECT "ChunkId", "RankScore" FROM text_matches
            ),
            scores AS (
                SELECT "ChunkId", SUM("RankScore") AS "Score"
                FROM ranked
                GROUP BY "ChunkId"
            )
            SELECT v."Id" AS "VideoId", v."Title" AS "VideoTitle", c."Id" AS "ChunkId",
                   c."Text", c."StartSeconds", c."EndSeconds", scores."Score"::double precision AS "Score"
            FROM scores
            INNER JOIN "SearchChunks" AS c ON c."Id" = scores."ChunkId"
            INNER JOIN "Videos" AS v ON v."Id" = c."VideoId"
            ORDER BY scores."Score" DESC
            LIMIT {resultLimit}
            """;

        var results = await _db.Database.SqlQuery<SearchHitRow>(sql).ToListAsync(ct);
        return Ok(new { query = term, mode, results });
    }
}
