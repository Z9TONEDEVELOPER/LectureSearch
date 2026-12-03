using System.Diagnostics;
using System.Globalization;
using System.Text.Json;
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
        var result = await RunAsync(_ffprobe,
            $"-v error -show_entries format=duration:stream=codec_type,codec_name -of json \"{path}\"", ct);
        if (result.ExitCode != 0) throw new InvalidOperationException(result.Error);

        using var document = JsonDocument.Parse(result.Output);
        var root = document.RootElement;
        if (!root.TryGetProperty("format", out var format) ||
            !format.TryGetProperty("duration", out var durationElement) ||
            !decimal.TryParse(durationElement.GetString(), NumberStyles.Any, CultureInfo.InvariantCulture, out var duration))
            throw new InvalidOperationException("FFprobe could not determine media duration");

        string? audioCodec = null;
        string? videoCodec = null;
        if (root.TryGetProperty("streams", out var streams))
        {
            foreach (var stream in streams.EnumerateArray())
            {
                var codecType = stream.TryGetProperty("codec_type", out var typeElement)
                    ? typeElement.GetString()
                    : null;
                var codecName = stream.TryGetProperty("codec_name", out var nameElement)
                    ? nameElement.GetString()
                    : null;
                if (codecType == "audio") audioCodec ??= codecName;
                if (codecType == "video") videoCodec ??= codecName;
            }
        }

        return new MediaInfo(duration, audioCodec, videoCodec);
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
