namespace LectureSearch.Application.Abstractions.Media;

public interface IVideoSourceDownloader
{
    Task<string> DownloadAsync(Uri source, string destinationDirectory, long maxBytes, CancellationToken ct = default);
}
