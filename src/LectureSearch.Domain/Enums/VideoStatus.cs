namespace LectureSearch.Domain.Enums;

public enum VideoStatus
{
    Uploaded,
    Queued,
    ExtractingAudio,
    Transcribing,
    Chunking,
    Embedding,
    GeneratingSummary,
    Ready,
    Failed,
    Cancelled
}
