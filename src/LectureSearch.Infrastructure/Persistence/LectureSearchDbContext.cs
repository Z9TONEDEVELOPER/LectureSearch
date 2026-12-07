using LectureSearch.Domain.Entities;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using Pgvector;

namespace LectureSearch.Infrastructure.Persistence;

public sealed class ApplicationUser : IdentityUser<Guid>
{
}

public sealed class LectureSearchDbContext : IdentityDbContext<ApplicationUser, IdentityRole<Guid>, Guid>
{
    public LectureSearchDbContext(DbContextOptions<LectureSearchDbContext> options) : base(options) { }

    public DbSet<Video> Videos => Set<Video>();
    public DbSet<Transcript> Transcripts => Set<Transcript>();
    public DbSet<TranscriptSegment> TranscriptSegments => Set<TranscriptSegment>();
    public DbSet<SearchChunk> SearchChunks => Set<SearchChunk>();
    public DbSet<LectureSummary> Summaries => Set<LectureSummary>();
    public DbSet<LectureSection> Sections => Set<LectureSection>();
    public DbSet<ProcessingJob> ProcessingJobs => Set<ProcessingJob>();
    public DbSet<RefreshToken> RefreshTokens => Set<RefreshToken>();
    public DbSet<UserLanguageModelSettings> UserLanguageModelSettings => Set<UserLanguageModelSettings>();

    protected override void OnModelCreating(ModelBuilder b)
    {
        base.OnModelCreating(b);

        b.Entity<Video>(e =>
        {
            e.ToTable("Videos");
            e.HasKey(x => x.Id);
            e.Property(x => x.Title).HasMaxLength(300).IsRequired();
            e.Property(x => x.OriginalFileName).HasMaxLength(500).IsRequired();
            e.Property(x => x.StorageKey).HasMaxLength(1000).IsRequired();
            e.Property(x => x.MimeType).HasMaxLength(100).IsRequired();
            e.Property(x => x.Status).HasConversion<string>().HasMaxLength(40);
            e.Property(x => x.MediaAvailable).HasDefaultValue(true);
            e.HasIndex(x => new { x.OwnerId, x.CreatedAt });
        });

        b.Entity<UserLanguageModelSettings>(e =>
        {
            e.ToTable("UserLanguageModelSettings");
            e.HasKey(x => x.OwnerId);
            e.Property(x => x.Provider).HasMaxLength(40).IsRequired();
            e.Property(x => x.Model).HasMaxLength(200).IsRequired();
            e.Property(x => x.ProtectedApiKey).HasMaxLength(6000).IsRequired();
            e.HasOne<ApplicationUser>().WithOne()
                .HasForeignKey<UserLanguageModelSettings>(x => x.OwnerId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        b.Entity<Transcript>(e =>
        {
            e.ToTable("Transcripts");
            e.HasKey(x => x.Id);
            e.Property(x => x.Status).HasMaxLength(30);
            e.HasOne<Video>().WithMany(x => x.Transcripts).HasForeignKey(x => x.VideoId).OnDelete(DeleteBehavior.Cascade);
        });

        b.Entity<TranscriptSegment>(e =>
        {
            e.ToTable("TranscriptSegments");
            e.HasKey(x => x.Id);
            e.Property(x => x.Text).IsRequired();
            e.Property(x => x.StartSeconds).HasPrecision(12, 3);
            e.Property(x => x.EndSeconds).HasPrecision(12, 3);
            e.HasIndex(x => new { x.TranscriptId, x.Sequence }).IsUnique();
            e.HasOne<Transcript>().WithMany(x => x.Segments).HasForeignKey(x => x.TranscriptId).OnDelete(DeleteBehavior.Cascade);
        });

        b.Entity<SearchChunk>(e =>
        {
            e.ToTable("SearchChunks");
            e.HasKey(x => x.Id);
            e.Property(x => x.Text).IsRequired();
            e.Property(x => x.StartSeconds).HasPrecision(12, 3);
            e.Property(x => x.EndSeconds).HasPrecision(12, 3);
            e.Property(x => x.EmbeddingModel).HasMaxLength(150);
            e.Property(x => x.ChunkingVersion).HasMaxLength(50);
            e.Property<Pgvector.Vector>("Embedding").HasColumnName("Embedding").HasColumnType("vector(768)");
            e.HasIndex(x => new { x.VideoId, x.Sequence }).IsUnique();
            e.HasOne<Video>().WithMany(x => x.SearchChunks).HasForeignKey(x => x.VideoId).OnDelete(DeleteBehavior.Cascade);
        });

        b.Entity<LectureSummary>(e =>
        {
            e.ToTable("LectureSummaries");
            e.HasKey(x => x.Id);
            e.HasOne<Video>().WithMany(x => x.Summaries).HasForeignKey(x => x.VideoId).OnDelete(DeleteBehavior.Cascade);
        });

        b.Entity<LectureSection>(e =>
        {
            e.ToTable("LectureSections");
            e.HasKey(x => x.Id);
            e.Property(x => x.Title).HasMaxLength(300).IsRequired();
            e.Property(x => x.StartSeconds).HasPrecision(12, 3);
            e.Property(x => x.EndSeconds).HasPrecision(12, 3);
            e.HasIndex(x => new { x.VideoId, x.Sequence }).IsUnique();
            e.HasOne<Video>().WithMany(x => x.Sections).HasForeignKey(x => x.VideoId).OnDelete(DeleteBehavior.Cascade);
        });

        b.Entity<ProcessingJob>(e =>
        {
            e.ToTable("ProcessingJobs");
            e.HasKey(x => x.Id);
            e.Property(x => x.Status).HasConversion<string>().HasMaxLength(30);
            e.HasIndex(x => new { x.Status, x.CreatedAt });
            e.HasOne<Video>().WithMany(x => x.ProcessingJobs).HasForeignKey(x => x.VideoId).OnDelete(DeleteBehavior.Cascade);
        });

        b.Entity<RefreshToken>(e =>
        {
            e.ToTable("RefreshTokens");
            e.HasKey(x => x.Id);
            e.Property(x => x.TokenHash).HasMaxLength(128).IsRequired();
            e.HasIndex(x => x.TokenHash).IsUnique();
        });
    }
}
