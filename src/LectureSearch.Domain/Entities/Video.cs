using LectureSearch.Domain.Enums;

namespace LectureSearch.Domain.Entities;

public sealed class Video
{
    public Guid Id { get; private set; } = Guid.NewGuid();
    public Guid OwnerId { get; private set; }
    public string Title { get; private set; } = string.Empty;
    public string? Description { get; private set; }
    public string OriginalFileName { get; private set; } = string.Empty;
    public string StorageKey { get; private set; } = string.Empty;
    public string MimeType { get; private set; } = string.Empty;
    public long FileSizeBytes { get; private set; }
    public decimal? DurationSeconds { get; private set; }
    public string SourceType { get; private set; } = "Upload";
    public string? SourceUrl { get; private set; }
    public VideoStatus Status { get; private set; } = VideoStatus.Uploaded;
    public string? ErrorMessage { get; private set; }
    public string? Checksum { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset UpdatedAt { get; private set; } = DateTimeOffset.UtcNow;

    public ICollection<Transcript> Transcripts { get; private init; } = new List<Transcript>();
    public ICollection<SearchChunk> SearchChunks { get; private init; } = new List<SearchChunk>();
    public ICollection<LectureSummary> Summaries { get; private init; } = new List<LectureSummary>();
    public ICollection<LectureSection> Sections { get; private init; } = new List<LectureSection>();
    public ICollection<ProcessingJob> ProcessingJobs { get; private init; } = new List<ProcessingJob>();

    private Video() { }

    public Video(Guid ownerId, string title, string? description, string originalFileName,
        string storageKey, string mimeType, long fileSizeBytes, string checksum)
    {
        if (ownerId == Guid.Empty) throw new ArgumentException("Owner is required", nameof(ownerId));
        if (string.IsNullOrWhiteSpace(title)) throw new ArgumentException("Title is required", nameof(title));
        if (title.Length > 300) throw new ArgumentException("Title is too long", nameof(title));
        if (fileSizeBytes <= 0) throw new ArgumentOutOfRangeException(nameof(fileSizeBytes));

        OwnerId = ownerId;
        Title = title.Trim();
        Description = string.IsNullOrWhiteSpace(description) ? null : description.Trim();
        OriginalFileName = originalFileName;
        StorageKey = storageKey;
        MimeType = mimeType;
        FileSizeBytes = fileSizeBytes;
        Checksum = checksum;
    }

    public void Queue() { Status = VideoStatus.Queued; ErrorMessage = null; Touch(); }
    public void UpdateStatus(VideoStatus status, string? error = null) { Status = status; ErrorMessage = error; Touch(); }
    public void SetDuration(decimal seconds) { DurationSeconds = seconds >= 0 ? seconds : throw new ArgumentOutOfRangeException(nameof(seconds)); Touch(); }
    public void Touch() => UpdatedAt = DateTimeOffset.UtcNow;
}
