namespace LectureSearch.Domain.Entities;

public sealed class TranscriptSegment
{
    public Guid Id { get; private set; } = Guid.NewGuid();
    public Guid TranscriptId { get; private set; }
    public int Sequence { get; private set; }
    public decimal StartSeconds { get; private set; }
    public decimal EndSeconds { get; private set; }
    public string Text { get; private set; } = string.Empty;
    public float? Confidence { get; private set; }

    private TranscriptSegment() { }

    public TranscriptSegment(Guid transcriptId, int sequence, decimal start, decimal end, string text, float? confidence)
    {
        if (sequence < 0) throw new ArgumentOutOfRangeException(nameof(sequence));
        if (start < 0) throw new ArgumentOutOfRangeException(nameof(start));
        if (end <= start) throw new ArgumentException("End time must be greater than start time");
        if (string.IsNullOrWhiteSpace(text)) throw new ArgumentException("Text is required", nameof(text));

        TranscriptId = transcriptId;
        Sequence = sequence;
        StartSeconds = start;
        EndSeconds = end;
        Text = text.Trim();
        Confidence = confidence;
    }
}
