using LectureSearch.Domain.Entities;
using Xunit;

namespace LectureSearch.Domain.Tests;

public sealed class DomainRulesTests
{
    [Fact]
    public void Video_requires_owner_and_title()
    {
        Assert.Throws<ArgumentException>(() => new Video(Guid.Empty, "", null, "video.mp4", "key", "video/mp4", 100, "checksum"));
    }

    [Fact]
    public void Transcript_segment_requires_positive_range()
    {
        Assert.Throws<ArgumentException>(() => new TranscriptSegment(Guid.NewGuid(), 0, 10m, 10m, "text", null));
    }

    [Fact]
    public void Processing_job_starts_and_succeeds()
    {
        var job = new ProcessingJob(Guid.NewGuid(), 3);
        job.Start();
        job.UpdateProgress(50, "Chunking");
        job.Succeed();

        Assert.Equal(100, job.Progress);
        Assert.Equal("Succeeded", job.Status.ToString());
    }
}
