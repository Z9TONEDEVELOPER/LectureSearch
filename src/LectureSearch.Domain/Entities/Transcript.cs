namespace LectureSearch.Domain.Entities;

public sealed class Transcript
{
    public Guid Id { get; private set; } = Guid.NewGuid();
    public Guid VideoId { get; private set; }
    public string? Language { get; private set; }
    public string Provider { get; private set; } = string.Empty;
    public string Model { get; private set; } = string.Empty;
    public string RawText { get; private set; } = string.Empty;
    public string Status { get; private set; } = "Processing";
    public DateTimeOffset CreatedAt { get; private set; } = DateTimeOffset.UtcNow;
    public ICollection<TranscriptSegment> Segments { get; private init; } = new List<TranscriptSegment>();

    private Transcript() { }

    public Transcript(Guid videoId, string provider, string model)
    {
        VideoId = videoId;
        Provider = provider;
        Model = model;
    }

    public void Complete(string rawText, string? language)
    {
        RawText = rawText;
        Language = language;
        Status = "Ready";
    }
}
