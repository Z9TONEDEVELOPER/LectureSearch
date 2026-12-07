using LectureSearch.Domain.Entities;
using LectureSearch.Domain;
using System.Text.Json;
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

    [Fact]
    public void Processing_job_can_be_queued_for_artifact_generation_without_full_reprocessing()
    {
        var job = new ProcessingJob(Guid.NewGuid(), "SummaryOnly");

        Assert.Equal("SummaryOnly", job.JobType);
        Assert.Equal("Queued", job.Status.ToString());
    }

    [Fact]
    public void Summary_can_record_that_ai_generation_is_unavailable()
    {
        var summary = new LectureSummary(Guid.NewGuid(), "Gemini", "gemini-4-hydrogen", "summary-v2");
        summary.MarkUnavailable();

        Assert.Equal("Unavailable", summary.Status);
        Assert.Empty(summary.Content);
    }

    [Theory]
    [InlineData("https://www.youtube.com/watch?v=abc", true)]
    [InlineData("https://youtu.be/abc", true)]
    [InlineData("https://player.vimeo.com/video/123", true)]
    [InlineData("http://youtube.com/watch?v=abc", false)]
    [InlineData("https://youtube.com.example.org/watch?v=abc", false)]
    [InlineData("https://127.0.0.1/video.mp4", false)]
    [InlineData("https://user:password@youtube.com/watch?v=abc", false)]
    public void Video_source_policy_only_accepts_supported_public_https_hosts(string value, bool expected)
    {
        Assert.Equal(expected, VideoSourceUrlPolicy.TryParse(value, out _));
    }

    [Fact]
    public void Video_url_import_stores_private_source_and_queues_metadata()
    {
        var video = new Video(Guid.NewGuid(), "https://youtu.be/abc", null, null);
        video.Queue();

        Assert.Equal("Url", video.SourceType);
        Assert.Equal("Queued", video.Status.ToString());
        Assert.Equal("Видео с youtu.be", video.Title);
        var serialized = JsonSerializer.Serialize(video);
        Assert.DoesNotContain("SourceUrl", serialized);
        Assert.DoesNotContain("https://youtu.be", serialized);
    }

    [Theory]
    [InlineData("https://www.youtube.com/watch?v=abc_123-xyZ", "https://www.youtube-nocookie.com/embed/abc_123-xyZ?enablejsapi=1")]
    [InlineData("https://youtu.be/abc_123-xyZ", "https://www.youtube-nocookie.com/embed/abc_123-xyZ?enablejsapi=1")]
    [InlineData("https://vimeo.com/123456", "https://player.vimeo.com/video/123456")]
    [InlineData("https://www.dailymotion.com/video/x7abc12_title", "https://www.dailymotion.com/embed/video/x7abc12")]
    [InlineData("https://rutube.ru/video/abc123/", "https://rutube.ru/play/embed/abc123")]
    public void Video_source_policy_builds_provider_embed_urls(string sourceUrl, string expectedEmbedUrl)
    {
        Assert.True(VideoSourceUrlPolicy.TryCreateEmbedUrl(sourceUrl, out var embedUrl));
        Assert.Equal(expectedEmbedUrl, embedUrl);
    }

    [Fact]
    public void Video_source_policy_does_not_create_embed_urls_for_unrecognized_paths()
    {
        Assert.False(VideoSourceUrlPolicy.TryCreateEmbedUrl("https://vk.com/video-1_2", out _));
        Assert.False(VideoSourceUrlPolicy.TryCreateEmbedUrl("https://youtube.com/embed/../../evil", out _));
    }

    [Fact]
    public void Video_retention_can_be_disabled_after_processing()
    {
        var video = new Video(Guid.NewGuid(), "Lecture", null, "video.mp4", "storage-key",
            "video/mp4", 100, "checksum");
        video.SetDeleteMediaAfterProcessing(true);
        video.MarkMediaDeleted();

        Assert.True(video.DeleteMediaAfterProcessing);
        Assert.False(video.MediaAvailable);
    }
}
