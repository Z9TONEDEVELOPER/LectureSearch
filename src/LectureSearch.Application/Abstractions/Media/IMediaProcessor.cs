namespace LectureSearch.Application.Abstractions.Media;

public sealed record MediaInfo(decimal DurationSeconds, string? AudioCodec, string? VideoCodec);

public interface IMediaProcessor
{
    Task<MediaInfo> GetInfoAsync(string path, CancellationToken ct = default);
    Task<string> ExtractAudioAsync(string path, CancellationToken ct = default);
}
