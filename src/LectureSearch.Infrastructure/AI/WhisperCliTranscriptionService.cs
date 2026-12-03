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
        try
        {
            using var process = new Process
            {
                StartInfo = new ProcessStartInfo(_command)
                {
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    UseShellExecute = false,
                    CreateNoWindow = true
                }
            };
            process.StartInfo.ArgumentList.Add(audioPath);
            process.StartInfo.ArgumentList.Add("--model");
            process.StartInfo.ArgumentList.Add(_model);
            process.StartInfo.ArgumentList.Add("--language");
            process.StartInfo.ArgumentList.Add("ru");
            process.StartInfo.ArgumentList.Add("--output_format");
            process.StartInfo.ArgumentList.Add("json");
            process.StartInfo.ArgumentList.Add("--output_dir");
            process.StartInfo.ArgumentList.Add(outputDir);

            process.Start();
            var outputTask = process.StandardOutput.ReadToEndAsync(ct);
            var errorTask = process.StandardError.ReadToEndAsync(ct);
            try
            {
                await process.WaitForExitAsync(ct);
            }
            catch (OperationCanceledException)
            {
                process.Kill(entireProcessTree: true);
                throw;
            }

            await outputTask;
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
            return new TranscriptionResult(language ?? "ru", rawText, segments);
        }
        finally
        {
            if (Directory.Exists(outputDir)) Directory.Delete(outputDir, recursive: true);
        }
    }
}
