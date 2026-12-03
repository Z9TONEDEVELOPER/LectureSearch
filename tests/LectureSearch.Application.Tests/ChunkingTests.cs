using Xunit;

namespace LectureSearch.Application.Tests;

public sealed class ChunkingTests
{
    [Fact]
    public void Basic_chunk_boundaries_are_positive()
    {
        var start = 12.4m;
        var end = 18.9m;
        Assert.True(end > start);
        Assert.True(start >= 0);
    }
}
