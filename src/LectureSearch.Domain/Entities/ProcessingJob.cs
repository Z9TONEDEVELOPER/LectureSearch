using LectureSearch.Domain.Enums;

namespace LectureSearch.Domain.Entities;

public sealed class ProcessingJob
{
    public Guid Id { get; private set; } = Guid.NewGuid();
    public Guid VideoId { get; private set; }
    public string JobType { get; private set; } = "FullPipeline";
    public ProcessingJobStatus Status { get; private set; } = ProcessingJobStatus.Queued;
    public int Attempt { get; private set; }
    public int MaxAttempts { get; private set; } = 3;
    public int Progress { get; private set; }
    public string? CurrentStep { get; private set; }
    public string? ErrorDetails { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset? StartedAt { get; private set; }
    public DateTimeOffset? FinishedAt { get; private set; }

    private ProcessingJob() { }

    public ProcessingJob(Guid videoId, int maxAttempts = 3)
        : this(videoId, "FullPipeline", maxAttempts)
    {
    }

    public ProcessingJob(Guid videoId, string jobType, int maxAttempts = 3)
    {
        if (videoId == Guid.Empty) throw new ArgumentException("Video is required", nameof(videoId));
        if (string.IsNullOrWhiteSpace(jobType)) throw new ArgumentException("Job type is required", nameof(jobType));
        VideoId = videoId;
        JobType = jobType.Trim();
        MaxAttempts = Math.Clamp(maxAttempts, 1, 10);
    }

    public void Start() { Status = ProcessingJobStatus.Running; Attempt++; StartedAt ??= DateTimeOffset.UtcNow; Progress = 0; }
    public void UpdateProgress(int progress, string step) { Progress = Math.Clamp(progress, 0, 100); CurrentStep = step; }
    public void Succeed() { Status = ProcessingJobStatus.Succeeded; Progress = 100; FinishedAt = DateTimeOffset.UtcNow; }
    public void Fail(string error)
    {
        ErrorDetails = error;
        Status = Attempt >= MaxAttempts ? ProcessingJobStatus.Failed : ProcessingJobStatus.Queued;
        FinishedAt = Status == ProcessingJobStatus.Failed ? DateTimeOffset.UtcNow : null;
    }
}
