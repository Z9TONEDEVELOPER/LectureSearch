using LectureSearch.Application.Abstractions.Persistence;
using LectureSearch.Domain.Entities;
using LectureSearch.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace LectureSearch.Infrastructure.Persistence;

public sealed class ProcessingJobRepository : IProcessingJobRepository
{
    private readonly LectureSearchDbContext _db;

    public ProcessingJobRepository(LectureSearchDbContext db) => _db = db;

    public async Task<ProcessingJob?> ClaimNextAsync(CancellationToken ct = default)
    {
        await using var transaction = await _db.Database.BeginTransactionAsync(ct);
        var jobs = await _db.ProcessingJobs
            .FromSqlInterpolated($"SELECT * FROM \"ProcessingJobs\" WHERE \"Status\" = 'Queued' ORDER BY \"CreatedAt\" FOR UPDATE SKIP LOCKED LIMIT 1")
            .ToListAsync(ct);
        var job = jobs.FirstOrDefault();
        if (job is null)
        {
            await transaction.CommitAsync(ct);
            return null;
        }

        job.Start();
        await _db.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);
        return job;
    }

    public Task SaveAsync(CancellationToken ct = default) => _db.SaveChangesAsync(ct);
}
