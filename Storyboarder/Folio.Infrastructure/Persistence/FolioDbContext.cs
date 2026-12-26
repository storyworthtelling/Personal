using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using Folio.Domain.Model;

namespace Folio.Infrastructure.Persistence;

// The data-access layer (per the repo's architecture: EF Core DbContext directly, no repository
// wrapper). All pipeline state lives here so the background worker resumes purely from the database.
public sealed class FolioDbContext(DbContextOptions<FolioDbContext> options)
    : DbContext(options)
{
    public DbSet<Novel> Novels => Set<Novel>();
    public DbSet<SourceText> SourceTexts => Set<SourceText>();
    public DbSet<Chunk> Chunks => Set<Chunk>();
    public DbSet<Chapter> Chapters => Set<Chapter>();
    public DbSet<DesignRef> DesignRefs => Set<DesignRef>();
    public DbSet<Scene> Scenes => Set<Scene>();
    public DbSet<ModelBatch> ModelBatches => Set<ModelBatch>();
    public DbSet<ChunkAnalysis> ChunkAnalyses => Set<ChunkAnalysis>();
    public DbSet<BookAnalysis> BookAnalyses => Set<BookAnalysis>();
    public DbSet<Finding> Findings => Set<Finding>();
    public DbSet<PassRead> PassReads => Set<PassRead>();
    public DbSet<ReaderExchange> ReaderExchanges => Set<ReaderExchange>();
    public DbSet<SettledMark> SettledMarks => Set<SettledMark>();
    public DbSet<Outline> Outlines => Set<Outline>();
    public DbSet<OutlineExchange> OutlineExchanges => Set<OutlineExchange>();
    public DbSet<SeriesBibleRecord> SeriesBibles => Set<SeriesBibleRecord>();

    // Every save moves FolioSaves, so the desk can tell whether anything changed without asking (efficiency §6).
    public override int SaveChanges(bool acceptAllChangesOnSuccess)
    {
        var saved = base.SaveChanges(acceptAllChangesOnSuccess);
        FolioSaves.Moved();
        return saved;
    }

    public override async Task<int> SaveChangesAsync(bool acceptAllChangesOnSuccess, CancellationToken cancellationToken = default)
    {
        var saved = await base.SaveChangesAsync(acceptAllChangesOnSuccess, cancellationToken);
        FolioSaves.Moved();
        return saved;
    }

    // SQLite has no native DateTimeOffset, and the provider cannot translate comparisons on the
    // default TEXT mapping. Storing UTC ticks as integers makes the worker's "due units" time
    // comparisons translate to plain integer comparisons.
    private static readonly ValueConverter<DateTimeOffset, long> TicksConverter =
        new(value => value.UtcTicks, value => new DateTimeOffset(value, TimeSpan.Zero));

    private static readonly ValueConverter<DateTimeOffset?, long?> NullableTicksConverter =
        new(value => value.HasValue ? value.Value.UtcTicks : null,
            value => value.HasValue ? new DateTimeOffset(value.Value, TimeSpan.Zero) : null);

    protected override void OnModelCreating(ModelBuilder model)
    {
        model.Entity<Novel>(entity =>
        {
            entity.HasKey(novel => novel.Id);
            entity.Property(novel => novel.Stage).HasConversion<int>();
            entity.Property(novel => novel.RateLimitedUntilUtc).HasConversion(NullableTicksConverter);
            entity.Property(novel => novel.RegeneratedAtUtc).HasConversion(NullableTicksConverter);
            entity.Property(novel => novel.RetryNotBeforeUtc).HasConversion(NullableTicksConverter);
            entity.Property(novel => novel.ArchivedAtUtc).HasConversion(NullableTicksConverter);
            entity.Property(novel => novel.ShelvedAtUtc).HasConversion(NullableTicksConverter);
            entity.Property(novel => novel.DeletedAtUtc).HasConversion(NullableTicksConverter);
            entity.Property(novel => novel.CreatedAtUtc).HasConversion(TicksConverter);
            entity.Property(novel => novel.UpdatedAtUtc).HasConversion(TicksConverter);
            entity.HasOne(novel => novel.Source)
                .WithOne()
                .HasForeignKey<SourceText>(source => source.NovelId)
                .OnDelete(DeleteBehavior.Cascade);
            entity.HasMany(novel => novel.Chunks)
                .WithOne()
                .HasForeignKey(chunk => chunk.NovelId)
                .OnDelete(DeleteBehavior.Cascade);
            entity.HasMany(novel => novel.Chapters)
                .WithOne()
                .HasForeignKey(chapter => chapter.NovelId)
                .OnDelete(DeleteBehavior.Cascade);
            entity.HasMany(novel => novel.DesignRefs)
                .WithOne()
                .HasForeignKey(reference => reference.NovelId)
                .OnDelete(DeleteBehavior.Cascade);
            entity.HasMany(novel => novel.Scenes)
                .WithOne()
                .HasForeignKey(scene => scene.NovelId)
                .OnDelete(DeleteBehavior.Cascade);
            entity.HasMany(novel => novel.Findings)
                .WithOne()
                .HasForeignKey(finding => finding.NovelId)
                .OnDelete(DeleteBehavior.Cascade);
            entity.HasMany(novel => novel.ModelBatches)
                .WithOne()
                .HasForeignKey(batch => batch.NovelId)
                .OnDelete(DeleteBehavior.Cascade);
            entity.HasMany(novel => novel.PassReads)
                .WithOne()
                .HasForeignKey(pass => pass.NovelId)
                .OnDelete(DeleteBehavior.Cascade);
            entity.HasMany(novel => novel.ReaderExchanges)
                .WithOne()
                .HasForeignKey(exchange => exchange.NovelId)
                .OnDelete(DeleteBehavior.Cascade);
            entity.HasMany(novel => novel.SettledMarks)
                .WithOne()
                .HasForeignKey(settled => settled.NovelId)
                .OnDelete(DeleteBehavior.Cascade);
            entity.HasMany(novel => novel.ChunkAnalyses)
                .WithOne()
                .HasForeignKey(analysis => analysis.NovelId)
                .OnDelete(DeleteBehavior.Cascade);
            entity.HasOne(novel => novel.Analysis)
                .WithOne()
                .HasForeignKey<BookAnalysis>(analysis => analysis.NovelId)
                .OnDelete(DeleteBehavior.Cascade);
            entity.HasIndex(novel => novel.Stage);
            // Drafts of one book are listed together and newest-draft-first, so index the grouping key.
            entity.HasIndex(novel => new { novel.ProjectId, novel.DraftNumber });
            // Books of one series are listed together and in order, so index the series grouping key.
            entity.HasIndex(novel => new { novel.SeriesId, novel.SeriesSequence });
        });

        model.Entity<PassRead>(entity =>
        {
            entity.HasKey(pass => pass.Id);
            entity.Property(pass => pass.CompletedAtUtc).HasConversion(NullableTicksConverter);
            // The pipeline asks one question of this table — which of this draft's passes are still
            // unread — so that is the index. Unique on the pair, because a second row for the same
            // pass is a double billing waiting to happen.
            entity.HasIndex(pass => new { pass.NovelId, pass.PassId }).IsUnique();
        });

        model.Entity<ReaderExchange>(entity =>
        {
            entity.HasKey(exchange => exchange.Id);
            entity.Property(exchange => exchange.AskedAtUtc).HasConversion(TicksConverter);
            // One reader's conversation about one draft is read in order, and the book's open window
            // from every reader's latest question on the draft.
            entity.HasIndex(exchange => new { exchange.NovelId, exchange.PersonaId, exchange.AskedAtUtc });
        });

        model.Entity<SettledMark>(entity =>
        {
            entity.HasKey(settled => settled.Id);
            entity.Property(settled => settled.SettledAtUtc).HasConversion(TicksConverter);
            // A mark is settled once per draft.
            entity.HasIndex(settled => new { settled.NovelId, settled.FindingKey }).IsUnique();
        });

        model.Entity<Outline>(entity =>
        {
            entity.HasKey(outline => outline.Id);
            entity.Property(outline => outline.Stage).HasConversion<int>();
            entity.Property(outline => outline.CreatedAtUtc).HasConversion(TicksConverter);
            entity.Property(outline => outline.RetryNotBeforeUtc).HasConversion(NullableTicksConverter);
            entity.Property(outline => outline.ReadAtUtc).HasConversion(NullableTicksConverter);
            entity.Property(outline => outline.PutAwayAtUtc).HasConversion(NullableTicksConverter);
            entity.Property(outline => outline.DeletedAtUtc).HasConversion(NullableTicksConverter);
            entity.HasMany(outline => outline.Exchanges)
                .WithOne()
                .HasForeignKey(exchange => exchange.OutlineId)
                .OnDelete(DeleteBehavior.Cascade);
            entity.HasIndex(outline => outline.Stage);
        });

        model.Entity<OutlineExchange>(entity =>
        {
            entity.HasKey(exchange => exchange.Id);
            entity.Property(exchange => exchange.AskedAtUtc).HasConversion(TicksConverter);
            entity.HasIndex(exchange => new { exchange.OutlineId, exchange.PersonaId, exchange.AskedAtUtc });
        });

        model.Entity<SourceText>(entity => entity.HasKey(source => source.Id));

        model.Entity<Chunk>(entity =>
        {
            entity.HasKey(chunk => chunk.Id);
            entity.Property(chunk => chunk.AnalysisStatus).HasConversion<int>();
            entity.Property(chunk => chunk.NextAttemptAtUtc).HasConversion(NullableTicksConverter);
            entity.HasIndex(chunk => new { chunk.NovelId, chunk.Ordinal });
            entity.HasIndex(chunk => new { chunk.AnalysisStatus, chunk.NextAttemptAtUtc });
        });

        model.Entity<Chapter>(entity =>
        {
            entity.HasKey(chapter => chapter.Id);
            entity.HasIndex(chapter => new { chapter.NovelId, chapter.Number });
        });

        model.Entity<DesignRef>(entity =>
        {
            entity.HasKey(reference => reference.Id);
            entity.Property(reference => reference.Kind).HasConversion<int>();
            entity.Property(reference => reference.ReferenceSheetStatus).HasConversion<int>();
            entity.Property(reference => reference.NextAttemptAtUtc).HasConversion(NullableTicksConverter);
            entity.HasIndex(reference => new { reference.ReferenceSheetStatus, reference.NextAttemptAtUtc });
        });

        model.Entity<Scene>(entity =>
        {
            entity.HasKey(scene => scene.Id);
            entity.Property(scene => scene.ImageStatus).HasConversion<int>();
            entity.Property(scene => scene.NextAttemptAtUtc).HasConversion(NullableTicksConverter);
            entity.HasIndex(scene => new { scene.NovelId, scene.Number });
            entity.HasIndex(scene => new { scene.ImageStatus, scene.NextAttemptAtUtc });
        });

        model.Entity<SeriesBibleRecord>(entity =>
        {
            entity.HasKey(bible => bible.SeriesId);
            entity.Property(bible => bible.UpdatedAtUtc).HasConversion(TicksConverter);
            entity.Property(bible => bible.BackedUpAtUtc).HasConversion(NullableTicksConverter);
        });

        model.Entity<ModelBatch>(entity =>
        {
            entity.HasKey(batch => batch.Id);
            entity.Property(batch => batch.SubmittedAtUtc).HasConversion(TicksConverter);
            entity.Property(batch => batch.LastPolledAtUtc).HasConversion(NullableTicksConverter);
            entity.Property(batch => batch.CompletedAtUtc).HasConversion(NullableTicksConverter);
            entity.HasIndex(batch => new { batch.NovelId, batch.Kind }).IsUnique();
        });

        model.Entity<ChunkAnalysis>(entity =>
        {
            entity.HasKey(analysis => analysis.Id);
            entity.Property(analysis => analysis.Status).HasConversion<int>();
            entity.Property(analysis => analysis.NextAttemptAtUtc).HasConversion(NullableTicksConverter);
            entity.HasIndex(analysis => new { analysis.NovelId, analysis.Ordinal });
            entity.HasIndex(analysis => new { analysis.Status, analysis.NextAttemptAtUtc });
        });

        model.Entity<BookAnalysis>(entity =>
        {
            entity.HasKey(analysis => analysis.Id);
            entity.Property(analysis => analysis.PdfStatus).HasConversion<int>();
            entity.HasIndex(analysis => analysis.NovelId).IsUnique();
        });

        model.Entity<Finding>(entity =>
        {
            entity.HasKey(finding => finding.Id);
            entity.Property(finding => finding.Category).HasConversion<int>();
            entity.Property(finding => finding.Status).HasConversion<int>();
            entity.Property(finding => finding.CreatedAtUtc).HasConversion(TicksConverter);
            // Loading a draft's findings for its report, and walking a thread's whole life across the project.
            entity.HasIndex(finding => finding.NovelId);
            entity.HasIndex(finding => new { finding.ProjectId, finding.ThreadId });
        });
    }
}
