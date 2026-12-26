using System.Globalization;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Folio.Domain.Analysis;
using Folio.Domain.Cost;
using Folio.Domain.External;
using Folio.Domain.Imaging;
using Folio.Domain.Model;
using Folio.Domain.Outlines;
using Folio.Domain.Pipeline;
using Folio.Domain.Series;
using Folio.Domain.Time;
using Folio.Infrastructure.Configuration;
using Folio.Infrastructure.External;
using Folio.Infrastructure.Imaging;
using Folio.Infrastructure.Persistence;
using Storyworthtelling.Diagnostics;
using Storyworthtelling.Paper;
using Storyworthtelling.Pipeline;
using Storyworthtelling.Remarkable;
using Storyworthtelling.Voice.Health;

namespace Folio.Infrastructure.Pipeline;

/// <summary>
/// Reads outlines (the Folio card, boards 7 to 10), one unit of work a call and resumable from the database, as
/// <see cref="ReviewProcessor"/> reads books: the five parts one at a time, then the printed reading, then the
/// tablet and Drive.
///
/// <para>The failure rules are a book's. A provider's rate limit and an offline phone spend no try; any other
/// failure waits longer each time and, after the last try, parks the outline until Retry; a cut-off reply is
/// tried twice at most. A delivery that keeps failing is let go with the reason kept, never the reading.</para>
///
/// <para>Log lines carry the outline's id, parts, counts and dollars, never its title or a word of it.</para>
/// </summary>
public sealed class OutlineProcessor : IPipelineStep
{
    private readonly IDbContextFactory<FolioDbContext> dbContextFactory;
    private readonly IClaudeAnalysisClient claude;
    private readonly IImageStore store;
    private readonly IClock clock;
    private readonly ILogger<OutlineProcessor> logger;
    private readonly RateLimitOptions limits;
    private readonly IOptions<ArchiveOptions> archive;
    private readonly IPaperDelivery? delivery;
    private readonly SpendMeter? spend;
    private readonly RequestRateLimiter limiter;
    private readonly BackoffScheduler backoff;

    public OutlineProcessor(
        IDbContextFactory<FolioDbContext> dbContextFactory, IClaudeAnalysisClient claude, IImageStore store, IClock clock,
        IOptions<RateLimitOptions> rateLimits, IOptions<ArchiveOptions> archive, ILogger<OutlineProcessor> logger,
        IPaperDelivery? delivery = null, SpendMeter? spend = null)
    {
        this.dbContextFactory = dbContextFactory;
        this.claude = claude;
        this.store = store;
        this.clock = clock;
        this.logger = logger;
        this.archive = archive;
        this.delivery = delivery;
        this.spend = spend;
        limits = rateLimits.Value;
        limiter = new RequestRateLimiter(limits.ClaudeRequestsPerMinute, limits.ClaudeRequestsPerDay, clock);
        backoff = new BackoffScheduler(TimeSpan.FromSeconds(limits.BaseDelaySeconds), TimeSpan.FromSeconds(limits.MaxDelaySeconds));
    }

    /// <summary>Whether an outline has stopped trying and waits for the owner.</summary>
    public static bool Parked(Outline outline, int maxAttempts) =>
        outline.Stage == OutlineStage.Reading && outline.LastError is not null && outline.Attempts >= maxAttempts;

    public async Task<ProcessResult> ProcessNextAsync(CancellationToken cancellationToken)
    {
        await using var db = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        var outlines = await db.Outlines
            .Where(o => (o.Stage == OutlineStage.Reading || o.Stage == OutlineStage.Delivering) && o.DeletedAtUtc == null)
            .OrderBy(o => o.CreatedAtUtc).ToListAsync(cancellationToken);

        ProcessResult? soonest = null;
        foreach (var outline in outlines)
        {
            var result = await Advance(db, outline, cancellationToken);
            if (result.Outcome == ProcessOutcome.DidWork)
                return result;
            if (result.Outcome == ProcessOutcome.Waiting && (soonest is null || result.Wait < soonest.Value.Wait))
                soonest = result;
        }
        return soonest ?? ProcessResult.Idle;
    }

    private async Task<ProcessResult> Advance(FolioDbContext db, Outline outline, CancellationToken cancellationToken)
    {
        if (Parked(outline, limits.MaxAttempts))
            return ProcessResult.Idle;
        if (outline.RetryNotBeforeUtc is { } notBefore && notBefore > clock.UtcNow)
            return ProcessResult.Waiting(notBefore - clock.UtcNow, outline.Id);

        return outline.Stage == OutlineStage.Reading
            ? await Read(db, outline, cancellationToken)
            : await Deliver(db, outline, cancellationToken);
    }

    private async Task<ProcessResult> Read(FolioDbContext db, Outline outline, CancellationToken cancellationToken)
    {
        var reads = OutlineReadingCodec.Read(outline.ReadingJson);
        var previous = outline.PreviousOutlineId is { } before
            ? OutlineReadingCodec.Read(await db.Outlines.Where(o => o.Id == before).Select(o => o.ReadingJson).FirstOrDefaultAsync(cancellationToken))
            : [];

        if (OutlineParts.Next(reads.Select(read => read.Part)) is not { } part)
            return await Print(db, outline, reads, previous, cancellationToken);

        if (!limiter.TryAcquire())
            return ProcessResult.Waiting(limiter.TimeUntilNext(), outline.Id);

        try
        {
            var bible = part == OutlinePart.Continuity ? await Bible(db, outline, cancellationToken) : string.Empty;
            OutlineRead read;
            using (spend?.For(outline.Id))
            {
                read = await claude.ReadOutline(
                    new OutlineToRead(outline.Title, outline.Text, outline.WordCount, outline.BookNumber, bible, previous),
                    part, cancellationToken);
            }

            outline.ReadingJson = OutlineReadingCodec.Write([.. reads, read]);
            Clear(outline);
            return ProcessResult.DidWork(outline.Id);
        }
        catch (Exception exception) when (exception is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
        {
            return Defer(outline, exception, $"Reading the outline for {part.ToString().ToLowerInvariant()}");
        }
        finally
        {
            var taken = spend?.Take(outline.Id) ?? DraftSpend.None;
            if (!taken.IsNone)
                outline.SpendJson = DraftSpendCodec.Write(DraftSpendCodec.Read(outline.SpendJson).Plus(taken));
            // Not the cycle's token: a call billed before a cancellation is still this outline's.
            await db.SaveChangesAsync(CancellationToken.None);
        }
    }

    // The series' bible without the book this outlines. One that won't read, or holds nothing yet, is no bible,
    // and the outline is then read against itself.
    private async Task<string> Bible(FolioDbContext db, Outline outline, CancellationToken cancellationToken)
    {
        if (outline.SeriesId is not { } series)
            return string.Empty;
        var book = outline.BookProjectId ?? outline.Id;
        var (readable, bible) = await ReviewProcessor.LoadSeriesBible(
            db, new Novel { SeriesId = series, ProjectId = book }, cancellationToken);
        if (!readable)
            logger.LogWarning("OUTLINE {Outline}: the series bible wouldn’t read, so continuity is read without it", outline.Id);
        return BibleText.For(bible.Without(book));
    }

    private async Task<ProcessResult> Print(
        FolioDbContext db, Outline outline, IReadOnlyList<OutlineRead> reads, IReadOnlyList<OutlineRead> previous,
        CancellationToken cancellationToken)
    {
        try
        {
            var home = new OutlineHome(outline.SeriesId, outline.BookProjectId, outline.BookNumber, outline.HomeLabel);
            var pdf = OutlineDocument.Render(new OutlinePages(outline.Title, home.ForLine, outline.Number, reads, previous));
            outline.PdfPath = store.Save($"outlines/{outline.Id}/reading.pdf", pdf);
            outline.Stage = OutlineStage.Delivering;
            outline.ReadAtUtc = clock.UtcNow;
            Clear(outline);
            await db.SaveChangesAsync(cancellationToken);
            return ProcessResult.DidWork(outline.Id);
        }
        catch (Exception exception) when (exception is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
        {
            var result = Defer(outline, exception, "Printing the outline’s reading");
            await db.SaveChangesAsync(cancellationToken);
            return result;
        }
    }

    private async Task<ProcessResult> Deliver(FolioDbContext db, Outline outline, CancellationToken cancellationToken)
    {
        var name = DeliveredDocument.OutlineName(outline.Title, outline.Number);
        ProcessResult result;
        if (!outline.RemarkableSettled)
        {
            var wanted = archive.Value.DeliverToRemarkable && delivery is { CanDeliverToRemarkable: true };
            result = await Send(outline, "reMarkable", wanted, async () =>
            {
                await delivery!.DeliverToRemarkableRoot(name, store.Read(outline.PdfPath!), cancellationToken);
                outline.OnRemarkable = true;
            }, () => outline.RemarkableSettled = true, cancellationToken);
        }
        else if (!outline.DriveSettled)
        {
            var wanted = archive.Value.Enabled && delivery is { CanArchiveToDrive: true };
            result = await Send(outline, "Google Drive", wanted, async () =>
            {
                // Beside the outline itself. One with no folder Folio can see has nowhere to go, which is no failure.
                if (await delivery!.FindDriveParentFolder(outline.GoogleDocId, cancellationToken) is { } folder)
                    outline.DriveFileId = await delivery.UploadDriveFile(
                        folder, name + ".pdf", "application/pdf", store.Read(outline.PdfPath!), cancellationToken);
            }, () => outline.DriveSettled = true, cancellationToken);
        }
        else
        {
            outline.Stage = OutlineStage.Read;
            var cost = DraftSpendCodec.Read(outline.SpendJson);
            logger.LogInformation("{Line}", string.Create(CultureInfo.InvariantCulture,
                $"OUTLINE read: ${cost.Dollars:F2} over {cost.Calls} calls (input {cost.Input}, cache write {cost.CacheWrite}, "
                + $"cache read {cost.CacheRead}, output {cost.Output}); reMarkable {(outline.OnRemarkable ? "yes" : "no")}, "
                + $"Drive {(outline.DriveFileId is null ? "no" : "yes")}"));
            result = ProcessResult.DidWork(outline.Id);
        }

        await db.SaveChangesAsync(cancellationToken);
        return result;
    }

    private async Task<ProcessResult> Send(
        Outline outline, string target, bool wanted, Func<Task> send, Action settle, CancellationToken cancellationToken)
    {
        if (!wanted)
        {
            settle();
            return ProcessResult.DidWork(outline.Id);
        }

        try
        {
            await send();
            settle();
            Clear(outline);
            return ProcessResult.DidWork(outline.Id);
        }
        catch (Exception exception) when (exception is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
        {
            // A refused file is refused again, so it is settled at once.
            var refused = exception is RemarkableRefusedException;
            var result = Defer(outline, exception, $"Sending the outline’s reading to {target}");
            if (!refused && outline.Attempts < limits.MaxAttempts)
                return result;

            var cause = (exception as RemarkableRefusedException)?.Sentence ?? PlainError.Describe(exception, target);
            var note = $"It didn’t reach {(target == "reMarkable" ? "the reMarkable" : target)}: {cause.TrimEnd('.')}.";
            outline.DeliveryNote = outline.DeliveryNote is null ? note : $"{outline.DeliveryNote} {note}";
            settle();
            Clear(outline);
            return ProcessResult.DidWork(outline.Id);
        }
    }

    private static void Clear(Outline outline)
    {
        outline.Attempts = 0;
        outline.LastError = null;
        outline.RetryNotBeforeUtc = null;
    }

    // Paces a failure as a book's is paced (ReviewProcessor.DeferAfterFailedCall). The caller saves.
    private ProcessResult Defer(Outline outline, Exception exception, string step)
    {
        outline.LastError = ErrorText.Describe(exception);
        TimeSpan wait;
        if (NetworkFailure.IsOffline(exception))
        {
            wait = TimeSpan.FromSeconds(limits.OfflineRetrySeconds);
        }
        else if (exception is RateLimitException limited)
        {
            wait = limited.Kind == RateLimitKind.QuotaExhausted
                ? TimeSpan.FromSeconds(limits.MaxDelaySeconds)
                : backoff.NextDelay(0, limited.RetryAfter);
        }
        else
        {
            outline.Attempts++;
            if (exception is ResponseTruncatedException && outline.Attempts >= limits.MaxTruncatedAttempts)
                outline.Attempts = limits.MaxAttempts;
            wait = backoff.NextDelay(outline.Attempts - 1);
        }

        var parked = outline.Attempts >= limits.MaxAttempts;
        outline.RetryNotBeforeUtc = parked ? null : clock.UtcNow + wait;
        logger.LogWarning(exception, "{Step} failed for outline {Outline} ({Attempts} of {Max} tries used{Parked})",
            step, outline.Id, outline.Attempts, limits.MaxAttempts, parked ? "; it won’t be tried again" : string.Empty);
        return parked ? ProcessResult.Idle : ProcessResult.Waiting(wait, outline.Id);
    }
}
