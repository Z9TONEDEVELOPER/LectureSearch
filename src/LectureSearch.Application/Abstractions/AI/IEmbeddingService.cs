namespace LectureSearch.Application.Abstractions.AI;

public interface IEmbeddingService
{
    string ModelName { get; }
    int Dimensions { get; }
    Task<IReadOnlyList<float[]>> GenerateAsync(IReadOnlyList<string> texts, CancellationToken ct = default);
    Task<float[]> GenerateQueryAsync(string text, CancellationToken ct = default);
}
