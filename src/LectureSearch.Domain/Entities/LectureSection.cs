namespace LectureSearch.Domain.Entities;

public sealed class LectureSection
{
    public Guid Id { get; private set; } = Guid.NewGuid();
    public Guid VideoId { get; private set; }
    public Guid? ParentSectionId { get; private set; }
    public string Title { get; private set; } = string.Empty;
    public string? Description { get; private set; }
    public decimal StartSeconds { get; private set; }
    public decimal EndSeconds { get; private set; }
    public int Sequence { get; private set; }

    private LectureSection() { }

    public LectureSection(Guid videoId, Guid? parentSectionId, string title, string? description,
        decimal start, decimal end, int sequence)
    {
        if (string.IsNullOrWhiteSpace(title)) throw new ArgumentException("Title is required", nameof(title));
        if (end <= start) throw new ArgumentException("End time must be greater than start time");

        VideoId = videoId;
        ParentSectionId = parentSectionId;
        Title = title.Trim();
        Description = description?.Trim();
        StartSeconds = start;
        EndSeconds = end;
        Sequence = sequence;
    }
}
