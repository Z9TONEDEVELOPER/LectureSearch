using LectureSearch.Application.Abstractions.AI;
using LectureSearch.Application.Abstractions.Media;
using LectureSearch.Application.Abstractions.Persistence;
using LectureSearch.Application.Abstractions.Storage;
using LectureSearch.Domain.Entities;
using LectureSearch.Domain.Enums;
using LectureSearch.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Pgvector;

namespace LectureSearch.Worker;

public sealed class Worker : BackgroundService
{
    private readonly ILogger<Worker> _logger;
    private readonly IServiceScopeFactory _scopes;

    public Worker(ILogger<Worker> logger, IServiceScopeFactory scopes)
    {
        _logger = logger;
        _scopes = scopes;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            await using var scope = _scopes.CreateAsyncScope();
            var jobs = scope.ServiceProvider.GetRequiredService<IProcessingJobRepository>();
            var job = await jobs.ClaimNextAsync(stoppingToken);
            if (job is null)
            {
                await Task.Delay(TimeSpan.FromSeconds(2), stoppingToken);
                continue;
            }

            try
            {
                await ProcessAsync(scope.ServiceProvider, job, stoppingToken);
                job.Succeed();
                await jobs.SaveAsync(stoppingToken);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Processing job {JobId} failed", job.Id);
                job.Fail(ex.Message);
                await using var failedScope = _scopes.CreateAsyncScope();
                var db = failedScope.ServiceProvider.GetRequiredService<LectureSearchDbContext>();
                var failedVideo = await db.Videos.FirstOrDefaultAsync(x => x.Id == job.VideoId, stoppingToken);
                failedVideo?.UpdateStatus(VideoStatus.Failed, ex.Message);
                await db.SaveChangesAsync(stoppingToken);
                await jobs.SaveAsync(stoppingToken);
            }
        }
    }

    private async Task ProcessAsync(IServiceProvider services, ProcessingJob job, CancellationToken ct)
    {
        var db = services.GetRequiredService<LectureSearchDbContext>();
        var video = await db.Videos.FirstAsync(x => x.Id == job.VideoId, ct);

        job.UpdateProgress(5, "ExtractingAudio");
        video.UpdateStatus(VideoStatus.ExtractingAudio);
        await db.SaveChangesAsync(ct);

        var storage = services.GetRequiredService<IVideoStorage>();
        await using var source = await storage.OpenReadAsync(video.StorageKey, ct);
        var sourcePath = Path.Combine(Path.GetTempPath(), $"lecturesearch-{Guid.NewGuid():N}{Path.GetExtension(video.OriginalFileName)}");
        await using (var file = File.Create(sourcePath)) await source.CopyToAsync(file, ct);

        var media = services.GetRequiredService<IMediaProcessor>();
        var info = await media.GetInfoAsync(sourcePath, ct);
        video.SetDuration(info.DurationSeconds);

        job.UpdateProgress(15, "ExtractingAudio");
        var audioPath = await media.ExtractAudioAsync(sourcePath, ct);

        job.UpdateProgress(30, "Transcribing");
        video.UpdateStatus(VideoStatus.Transcribing);
        await db.SaveChangesAsync(ct);

        var transcription = services.GetRequiredService<ITranscriptionService>();
        var result = await transcription.TranscribeAsync(audioPath, ct);

        var transcript = await db.Transcripts.FirstOrDefaultAsync(x => x.VideoId == video.Id, ct);
        if (transcript is null) transcript = new Transcript(video.Id, "Whisper", "configured-model");
        else
        {
            db.TranscriptSegments.RemoveRange(db.TranscriptSegments.Where(x => x.TranscriptId == transcript.Id));
            db.SearchChunks.RemoveRange(db.SearchChunks.Where(x => x.TranscriptId == transcript.Id));
        }
        db.Transcripts.Add(transcript);
        await db.SaveChangesAsync(ct);

        for (var i = 0; i < result.Segments.Count; i++)
        {
            var segment = result.Segments[i];
            db.TranscriptSegments.Add(new TranscriptSegment(transcript.Id, i, segment.StartSeconds,
                segment.EndSeconds, segment.Text, segment.Confidence));
        }
        transcript.Complete(result.RawText, result.Language);
        await db.SaveChangesAsync(ct);

        job.UpdateProgress(55, "Chunking");
        video.UpdateStatus(VideoStatus.Chunking);

        var chunks = BuildChunks(result.Segments, transcript.Id, video.Id);
        foreach (var chunk in chunks) db.SearchChunks.Add(chunk);
        await db.SaveChangesAsync(ct);

        job.UpdateProgress(70, "Embedding");
        video.UpdateStatus(VideoStatus.Embedding);
        var embeddingService = services.GetRequiredService<IEmbeddingService>();
        var vectors = await embeddingService.GenerateAsync(chunks.Select(x => x.Text).ToList(), ct);
        for (var i = 0; i < chunks.Count; i++)
        {
            if (vectors[i].Length != embeddingService.Dimensions)
                throw new InvalidOperationException("Embedding dimension mismatch");
            db.Entry(chunks[i]).Property("Embedding").CurrentValue = new Vector(vectors[i]);
        }

        job.UpdateProgress(85, "GeneratingSummary");
        video.UpdateStatus(VideoStatus.GeneratingSummary);
        await db.SaveChangesAsync(ct);

        var languageModel = services.GetService<ILanguageModelService>();
        if (languageModel is not null)
        {
            var summaryText = await languageModel.GenerateAsync(
                $"Составь краткий конспект этой лекции на русском языке по фрагментам транскрипта. Не добавляй факты вне текста:\n{result.RawText[..Math.Min(result.RawText.Length, 12000)]}", ct);
            var summary = new LectureSummary(video.Id, "OpenAICompatible", "configured-model", "summary-v1");
            summary.Complete(summaryText);
            db.Summaries.Add(summary);

            var outlineText = await languageModel.GenerateAsync(
                $"Разбей эту лекцию на хронологические разделы и дай названия. Каждый раздел: название | описание | начало секунд | конец секунд:\n{result.RawText[..Math.Min(result.RawText.Length, 12000)]}", ct);
            var duration = info.DurationSeconds;
            db.Sections.Add(new LectureSection(video.Id, null, "Основные разделы лекции", outlineText, 0, duration, 0));
        }

        video.UpdateStatus(VideoStatus.Ready);
        await db.SaveChangesAsync(ct);

        try { File.Delete(sourcePath); } catch { }
        try { File.Delete(audioPath); } catch { }
    }

    private static List<SearchChunk> BuildChunks(IReadOnlyList<TranscriptionSegment> segments, Guid transcriptId, Guid videoId)
    {
        var chunks = new List<SearchChunk>();
        var current = new List<TranscriptionSegment>();
        foreach (var segment in segments)
        {
            current.Add(segment);
            var words = current.Sum(x => x.Text.Split(' ', StringSplitOptions.RemoveEmptyEntries).Length);
            if (words >= 250)
            {
                chunks.Add(new SearchChunk(videoId, transcriptId, chunks.Count,
                    current.First().StartSeconds, current.Last().EndSeconds,
                    string.Join(" ", current.Select(x => x.Text)), "configured-model", "chunk-v1"));
                current = current.Skip(Math.Max(0, current.Count / 5)).ToList();
            }
        }
        if (current.Count > 0)
        {
            chunks.Add(new SearchChunk(videoId, transcriptId, chunks.Count,
                current.First().StartSeconds, current.Last().EndSeconds,
                string.Join(" ", current.Select(x => x.Text)), "configured-model", "chunk-v1"));
        }
        return chunks;
    }
}
