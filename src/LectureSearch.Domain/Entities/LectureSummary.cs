namespace LectureSearch.Domain.Entities;

public sealed class LectureSummary
{
    public Guid Id { get; private set; } = Guid.NewGuid();
    public Guid VideoId { get; private set; }
    public string Content { get; private set; } = string.Empty;
    public string Provider { get; private set; } = string.Empty;
    public string Model { get; private set; } = string.Empty;
    public string PromptVersion { get; private set; } = string.Empty;
    public string Status { get; private set; } = "Processing";
    public DateTimeOffset CreatedAt { get; private set; } = DateTimeOffset.UtcNow;

    private LectureSummary() { }

    public LectureSummary(Guid videoId, string provider, string model, string promptVersion)
    {
        VideoId = videoId;
        Provider = provider;
        Model = model;
        PromptVersion = promptVersion;
    }

    public void Complete(string content)
    {
        if (string.IsNullOrWhiteSpace(content)) throw new ArgumentException("Summary content is required", nameof(content));
        Content = content.Trim();
        Status = "Ready";
    }

    public void MarkUnavailable()
    {
        Content = string.Empty;
        Status = "Unavailable";
    }
}
