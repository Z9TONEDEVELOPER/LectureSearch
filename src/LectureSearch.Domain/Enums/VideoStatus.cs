namespace LectureSearch.Domain.Enums;

public enum VideoStatus
{
    Uploaded,
    Queued,
    Downloading,
    ExtractingAudio,
    Transcribing,
    Chunking,
    Embedding,
    GeneratingSummary,
    Ready,
    Failed,
    Cancelled
}
