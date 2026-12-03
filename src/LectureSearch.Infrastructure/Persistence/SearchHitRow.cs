namespace LectureSearch.Infrastructure.Persistence;

public sealed class SearchHitRow
{
    public Guid VideoId { get; set; }
    public string VideoTitle { get; set; } = string.Empty;
    public Guid ChunkId { get; set; }
    public string Text { get; set; } = string.Empty;
    public decimal StartSeconds { get; set; }
    public decimal EndSeconds { get; set; }
    public double Score { get; set; }
}
