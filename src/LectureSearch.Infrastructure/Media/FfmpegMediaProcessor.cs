using System.Diagnostics;
using System.Globalization;
using LectureSearch.Application.Abstractions.Media;

namespace LectureSearch.Infrastructure.Media;

public sealed class FfmpegMediaProcessor : IMediaProcessor
{
    private readonly string _ffmpeg;
    private readonly string _ffprobe;

    public FfmpegMediaProcessor(string ffmpeg = "ffmpeg", string ffprobe = "ffprobe")
    {
        _ffmpeg = ffmpeg;
        _ffprobe = ffprobe;
    }

    public async Task<MediaInfo> GetInfoAsync(string path, CancellationToken ct = default)
    {
        var result = await RunAsync(_ffprobe, $"-v error -show_entries format=duration -of default=noprint_wrappers=1:nokey=1 \"{path}\"", ct);
        if (result.ExitCode != 0) throw new InvalidOperationException(result.Error);
        if (!decimal.TryParse(result.Output.Trim(), NumberStyles.Any, CultureInfo.InvariantCulture, out var duration))
            throw new InvalidOperationException("FFprobe could not determine media duration");
        return new MediaInfo(duration, null, null);
    }

    public async Task<string> ExtractAudioAsync(string path, CancellationToken ct = default)
    {
        var output = Path.Combine(Path.GetTempPath(), $"lecturesearch-{Guid.NewGuid():N}.wav");
        var result = await RunAsync(_ffmpeg, $"-y -v error -i \"{path}\" -vn -ac 1 -ar 16000 -c:a pcm_s16le \"{output}\"", ct);
        if (result.ExitCode != 0)
        {
            File.Delete(output);
            throw new InvalidOperationException(result.Error);
        }
        return output;
    }

    private static async Task<(int ExitCode, string Output, string Error)> RunAsync(string fileName, string arguments, CancellationToken ct)
    {
        using var process = new Process
        {
            StartInfo = new ProcessStartInfo(fileName, arguments)
            {
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                CreateNoWindow = true
            }
        };
        process.Start();
        var outputTask = process.StandardOutput.ReadToEndAsync(ct);
        var errorTask = process.StandardError.ReadToEndAsync(ct);
        await process.WaitForExitAsync(ct);
        return (process.ExitCode, await outputTask, await errorTask);
    }
}
