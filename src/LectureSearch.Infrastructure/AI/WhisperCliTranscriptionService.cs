using System.Diagnostics;
using System.Text.Json;
using LectureSearch.Application.Abstractions.AI;

namespace LectureSearch.Infrastructure.AI;

public sealed class WhisperCliTranscriptionService : ITranscriptionService
{
    private readonly string _command;
    private readonly string _model;

    public WhisperCliTranscriptionService(string command = "whisper", string model = "base")
    {
        _command = command;
        _model = model;
    }

    public async Task<TranscriptionResult> TranscribeAsync(string audioPath, CancellationToken ct = default)
    {
        var outputDir = Path.Combine(Path.GetTempPath(), $"lecturesearch-{Guid.NewGuid():N}");
        Directory.CreateDirectory(outputDir);
        var arguments = $"\"{audioPath}\" --model {_model} --language ru --output_format json --output_dir \"{outputDir}\"";

        using var process = new Process
        {
            StartInfo = new ProcessStartInfo(_command, arguments)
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
        var error = await errorTask;
        if (process.ExitCode != 0) throw new InvalidOperationException($"Whisper failed: {error}");

        var jsonFile = Directory.EnumerateFiles(outputDir, "*.json").FirstOrDefault()
            ?? throw new InvalidOperationException("Whisper did not produce JSON output");
        using var document = JsonDocument.Parse(await File.ReadAllTextAsync(jsonFile, ct));
        var root = document.RootElement;
        var language = root.TryGetProperty("language", out var languageElement) ? languageElement.GetString() : "ru";
        var segments = new List<TranscriptionSegment>();
        if (root.TryGetProperty("segments", out var segmentElements))
        {
            foreach (var segment in segmentElements.EnumerateArray())
            {
                var start = (decimal)segment.GetProperty("start").GetDouble();
                var end = (decimal)segment.GetProperty("end").GetDouble();
                var text = segment.GetProperty("text").GetString()?.Trim() ?? string.Empty;
                if (!string.IsNullOrWhiteSpace(text)) segments.Add(new TranscriptionSegment(start, end, text, null));
            }
        }

        var rawText = string.Join("\n", segments.Select(x => x.Text));
        try { Directory.Delete(outputDir, true); } catch { }
        return new TranscriptionResult(language ?? "ru", rawText, segments);
    }
}
