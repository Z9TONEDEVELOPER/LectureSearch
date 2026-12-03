using System.Diagnostics;
using LectureSearch.Application.Abstractions.Media;
using LectureSearch.Domain;

namespace LectureSearch.Infrastructure.Media;

public sealed class YtDlpVideoSourceDownloader(string command) : IVideoSourceDownloader
{
    private static readonly HashSet<string> SupportedExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".mp4", ".webm", ".mkv", ".mov"
    };

    public async Task<string> DownloadAsync(Uri source, string destinationDirectory, long maxBytes, CancellationToken ct = default)
    {
        if (!VideoSourceUrlPolicy.TryParse(source.AbsoluteUri, out _))
            throw new InvalidOperationException("The video source is not supported.");
        if (maxBytes <= 0) throw new ArgumentOutOfRangeException(nameof(maxBytes));

        Directory.CreateDirectory(destinationDirectory);
        var fullDirectory = Path.GetFullPath(destinationDirectory);
        var outputTemplate = Path.Combine(fullDirectory, "%(id)s.%(ext)s");
        var startInfo = new ProcessStartInfo
        {
            FileName = command,
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            CreateNoWindow = true
        };
        foreach (var argument in new[]
        {
            "--ignore-config", "--no-playlist", "--no-warnings", "--no-progress",
            "--no-overwrites", "--socket-timeout", "30", "--retries", "2",
            "--fragment-retries", "2", "--max-filesize", maxBytes.ToString(),
            "--format", "bv*+ba/b", "--merge-output-format", "mp4",
            "--output", outputTemplate, source.AbsoluteUri
        })
            startInfo.ArgumentList.Add(argument);

        using var process = new Process { StartInfo = startInfo };
        if (!process.Start()) throw new InvalidOperationException("Unable to start yt-dlp.");

        try
        {
            var stdoutTask = process.StandardOutput.ReadToEndAsync(ct);
            var stderrTask = process.StandardError.ReadToEndAsync(ct);
            await process.WaitForExitAsync(ct);
            var stderr = await stderrTask;
            _ = await stdoutTask;

            if (process.ExitCode != 0)
            {
                var details = stderr.Trim();
                details = details.Replace(source.AbsoluteUri, $"{source.Scheme}://{source.Host}/[redacted]", StringComparison.OrdinalIgnoreCase);
                if (details.Length > 1000) details = details[^1000..];
                throw new InvalidOperationException(string.IsNullOrWhiteSpace(details)
                    ? $"yt-dlp exited with code {process.ExitCode}."
                    : $"Unable to download video: {details}");
            }

            var downloadedFiles = Directory.EnumerateFiles(fullDirectory)
                .Where(path => SupportedExtensions.Contains(Path.GetExtension(path)))
                .ToArray();
            if (downloadedFiles.Length != 1)
                throw new InvalidOperationException("The source did not produce exactly one supported video file.");

            var downloadedPath = Path.GetFullPath(downloadedFiles[0]);
            if (!downloadedPath.StartsWith(fullDirectory + Path.DirectorySeparatorChar, StringComparison.Ordinal))
                throw new InvalidOperationException("yt-dlp returned a path outside the download directory.");
            var file = new FileInfo(downloadedPath);
            if (!file.Exists || file.Length == 0)
                throw new InvalidOperationException("The downloaded video is empty.");
            if (file.Length > maxBytes)
                throw new InvalidOperationException("The video exceeds the configured size limit.");

            return downloadedPath;
        }
        catch (OperationCanceledException)
        {
            if (!process.HasExited) process.Kill(entireProcessTree: true);
            throw;
        }
    }
}
