using LectureSearch.Domain.Entities;

namespace LectureSearch.Application.Abstractions.Persistence;

public interface IProcessingJobRepository
{
    Task<ProcessingJob?> ClaimNextAsync(CancellationToken ct = default);
    Task SaveAsync(CancellationToken ct = default);
}
