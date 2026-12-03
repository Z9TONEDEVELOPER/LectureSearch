namespace LectureSearch.Domain.Entities;

public sealed class SearchChunk
{
    public Guid Id { get; private set; } = Guid.NewGuid();
    public Guid VideoId { get; private set; }
    public Guid TranscriptId { get; private set; }
    public int Sequence { get; private set; }
    public decimal StartSeconds { get; private set; }
    public decimal EndSeconds { get; private set; }
    public string Text { get; private set; } = string.Empty;
    public string EmbeddingModel { get; private set; } = string.Empty;
    public string ChunkingVersion { get; private set; } = string.Empty;
    public DateTimeOffset CreatedAt { get; private set; } = DateTimeOffset.UtcNow;

    private SearchChunk() { }

    public SearchChunk(Guid videoId, Guid transcriptId, int sequence, decimal start, decimal end,
        string text, string embeddingModel, string chunkingVersion)
    {
        if (end <= start) throw new ArgumentException("End time must be greater than start time");
        if (string.IsNullOrWhiteSpace(text)) throw new ArgumentException("Text is required", nameof(text));

        VideoId = videoId;
        TranscriptId = transcriptId;
        Sequence = sequence;
        StartSeconds = start;
        EndSeconds = end;
        Text = text.Trim();
        EmbeddingModel = embeddingModel;
        ChunkingVersion = chunkingVersion;
    }
}
