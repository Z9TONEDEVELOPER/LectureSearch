namespace LectureSearch.Application.Abstractions.AI;

public sealed record TranscriptionSegment(decimal StartSeconds, decimal EndSeconds, string Text, float? Confidence);
public sealed record TranscriptionResult(string Language, string RawText, IReadOnlyList<TranscriptionSegment> Segments);

public interface ITranscriptionService
{
    Task<TranscriptionResult> TranscribeAsync(string audioPath, CancellationToken ct = default);
}
