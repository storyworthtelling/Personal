using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Folio.Domain.External;
using Folio.Domain.Imaging;
using Folio.Domain.Model;
using Folio.Domain.Outlines;
using Folio.Domain.Series;
using Folio.Domain.Time;
using Folio.Infrastructure.Configuration;
using Folio.Infrastructure.Persistence;
using Folio.Infrastructure.Pipeline;
using Storyworthtelling.Diagnostics;

namespace Folio.Infrastructure.Services;

/// <summary>An outline fetched and not yet added: its title, its words, and the home Folio guessed for it.</summary>
public sealed record FetchedOutline(
    string FileId, string FileName, string Title, string Text, OutlineHome Home, IReadOnlyList<OutlineHome> Homes);

/// <summary>One outline as the desk, its own page and its book's page show it.</summary>
public sealed record OutlineView(
    Guid Id, string Title, OutlineHome Home, int Number, int WordCount, OutlineStage Stage,
    IReadOnlyList<OutlineRead> Reading, IReadOnlyList<OutlineRead> Previous,
    DateTimeOffset? ReadAt, bool OnRemarkable, bool InDrive, string? PdfPath, bool NeedsYou, string? Problem, bool CanPutAway)
{
    public bool Active => Stage is OutlineStage.Reading or OutlineStage.Delivering;

    /// <summary>"Reading for pace, 3 of 5", or where it has got to.</summary>
    public string Status => Stage switch
    {
        OutlineStage.Read => "Outline read",
        OutlineStage.Stopped => "Stopped by you",
        OutlineStage.Delivering => "Delivering the reading",
        _ when NeedsYou => $"Stopped · {OutlineProgress.Step(Parts)}",
        _ => OutlineProgress.Step(Parts),
    };

    public IReadOnlyCollection<OutlinePart> Parts => [.. Reading.Select(read => read.Part)];

    /// <summary>"Outline for book 3 · read Dec 22 · printed to the reMarkable and Drive".</summary>
    public string Quiet(TimeZoneInfo zone)
    {
        var read = ReadAt is { } at
            ? $" · read {TimeZoneInfo.ConvertTime(at, zone).ToString("MMM d", System.Globalization.CultureInfo.InvariantCulture)}" : string.Empty;
        var went = (OnRemarkable, InDrive) switch
        {
            (true, true) => " · printed to the reMarkable and Drive",
            (true, false) => " · printed to the reMarkable",
            (false, true) => " · printed to Drive",
            _ => string.Empty,
        };
        return Home.ForLine + (Number > 1 ? $" · outline {Number}" : string.Empty) + read + went;
    }

    /// <summary>"Up from Sags", or null on a first outline.</summary>
    public string? Moved(OutlineRead read) =>
        Previous.FirstOrDefault(before => before.Part == read.Part) is { } last
            ? OutlineWords.Moved(read.Part, last.Standing, read.Standing) : null;
}

/// <summary>Adding, listing and handling outlines, for the screens (the Folio card, boards 7 to 9).</summary>
public sealed class OutlineService(
    IDbContextFactory<FolioDbContext> dbContextFactory, IGoogleDocsClient docs, IImageStore store, IClock clock,
    IOptions<RateLimitOptions> rateLimits)
{
    /// <summary>Reads the picked document and guesses what it is for. Nothing is stored or billed yet.</summary>
    public async Task<FetchedOutline> FetchAsync(
        string fileId, string fileName, string accessToken, Guid? previousOutlineId, CancellationToken cancellationToken)
    {
        var text = await docs.FetchText(fileId, accessToken, cancellationToken);
        if (string.IsNullOrWhiteSpace(text))
            throw new InvalidOperationException("That document has no words in it.");

        var title = OutlineTitle.From(fileName);
        await using var db = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        var homes = await Homes(db, cancellationToken);
        // A new outline of the same book is for what the last one was for.
        var previous = previousOutlineId is { } id ? await db.Outlines.FirstOrDefaultAsync(o => o.Id == id, cancellationToken) : null;
        var home = previous is null ? OutlineHomes.Guess(title, text, homes) : Home(previous);
        return new FetchedOutline(fileId, fileName, title, text, home, OutlineHomes.Choices(homes));
    }

    public async Task<Guid> AddAsync(
        FetchedOutline fetched, OutlineHome home, Guid? previousOutlineId, CancellationToken cancellationToken)
    {
        await using var db = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        var previous = previousOutlineId is { } id ? await db.Outlines.FirstOrDefaultAsync(o => o.Id == id, cancellationToken) : null;
        var outline = new Outline
        {
            Title = fetched.Title,
            GoogleDocId = fetched.FileId,
            GoogleDocName = fetched.FileName,
            Text = fetched.Text,
            WordCount = fetched.Text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).Length,
            SeriesId = home.SeriesId,
            BookProjectId = home.BookProjectId,
            BookNumber = home.BookNumber,
            HomeLabel = home.Label,
            Number = (previous?.Number ?? 0) + 1,
            PreviousOutlineId = previous?.Id,
            CreatedAtUtc = clock.UtcNow,
        };
        db.Outlines.Add(outline);
        await db.SaveChangesAsync(cancellationToken);
        return outline.Id;
    }

    /// <summary>
    /// The outlines lying on the desk, newest first. One put away comes back if nothing on the shelf lists it any
    /// more (its book was deleted), so an outline can never be somewhere no tap reaches.
    /// </summary>
    public async Task<IReadOnlyList<OutlineView>> ListDeskAsync(CancellationToken cancellationToken)
    {
        await using var db = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        var views = new List<OutlineView>();
        foreach (var outline in await Live(db).ToListAsync(cancellationToken))
        {
            var view = await View(db, outline, cancellationToken);
            if (outline.PutAwayAtUtc is null || !view.CanPutAway)
                views.Add(view);
        }
        return views;
    }

    /// <summary>The outlines that belong on one book's page: its own, and its series' planned books.</summary>
    public async Task<IReadOnlyList<OutlineView>> ForBookAsync(Guid projectId, CancellationToken cancellationToken)
    {
        await using var db = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        var series = await db.Novels.Where(n => n.ProjectId == projectId && n.SeriesId != null)
            .Select(n => n.SeriesId).FirstOrDefaultAsync(cancellationToken) ?? projectId;
        var outlines = await Live(db)
            .Where(o => o.BookProjectId == projectId || (o.BookProjectId == null && o.SeriesId == series))
            .ToListAsync(cancellationToken);
        var views = new List<OutlineView>();
        foreach (var outline in outlines)
            views.Add(await View(db, outline, cancellationToken));
        return views;
    }

    /// <summary><see cref="ForBookAsync"/>, for the book one of whose drafts this is.</summary>
    public async Task<IReadOnlyList<OutlineView>> ForDraftAsync(Guid draftId, CancellationToken cancellationToken)
    {
        await using var db = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        var project = await db.Novels.Where(n => n.Id == draftId).Select(n => (Guid?)n.ProjectId).FirstOrDefaultAsync(cancellationToken);
        return project is { } id ? await ForBookAsync(id, cancellationToken) : [];
    }

    public async Task<OutlineView?> GetAsync(Guid id, CancellationToken cancellationToken)
    {
        await using var db = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        var outline = await db.Outlines.FirstOrDefaultAsync(o => o.Id == id, cancellationToken);
        return outline is null ? null : await View(db, outline, cancellationToken);
    }

    public Task StopAsync(Guid id, CancellationToken cancellationToken) => Change(id, outline =>
    {
        if (outline.Stage is OutlineStage.Reading or OutlineStage.Delivering)
            outline.Stage = OutlineStage.Stopped;
    }, cancellationToken);

    /// <summary>Tries again now, from the part it stopped at; also sets a stopped one going again.</summary>
    public Task RetryAsync(Guid id, CancellationToken cancellationToken) => Change(id, outline =>
    {
        outline.Attempts = 0;
        outline.LastError = null;
        outline.RetryNotBeforeUtc = null;
        if (outline.Stage == OutlineStage.Stopped)
            outline.Stage = outline.PdfPath is null ? OutlineStage.Reading : OutlineStage.Delivering;
    }, cancellationToken);

    public Task PutAwayAsync(Guid id, bool away, CancellationToken cancellationToken) =>
        Change(id, outline => outline.PutAwayAtUtc = away ? clock.UtcNow : null, cancellationToken);

    /// <summary>Hides it, or puts it back, inside the undo window; <see cref="DeleteAsync"/> removes it for good.</summary>
    public Task HideAsync(Guid id, bool hidden, CancellationToken cancellationToken) =>
        Change(id, outline => outline.DeletedAtUtc = hidden ? clock.UtcNow : null, cancellationToken);

    public async Task DeleteAsync(Guid id, CancellationToken cancellationToken)
    {
        await using var db = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        if (await db.Outlines.FirstOrDefaultAsync(o => o.Id == id, cancellationToken) is not { } outline)
            return;
        db.Outlines.Remove(outline);
        await db.SaveChangesAsync(cancellationToken);
        store.Delete($"outlines/{id}");
    }

    private async Task Change(Guid id, Action<Outline> change, CancellationToken cancellationToken)
    {
        await using var db = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        if (await db.Outlines.FirstOrDefaultAsync(o => o.Id == id, cancellationToken) is not { } outline)
            return;
        change(outline);
        await db.SaveChangesAsync(cancellationToken);
    }

    private static IQueryable<Outline> Live(FolioDbContext db) =>
        db.Outlines.Where(o => o.DeletedAtUtc == null).OrderByDescending(o => o.CreatedAtUtc);

    private static OutlineHome Home(Outline outline) =>
        new(outline.SeriesId, outline.BookProjectId, outline.BookNumber, outline.HomeLabel);

    private async Task<OutlineView> View(FolioDbContext db, Outline outline, CancellationToken cancellationToken)
    {
        var previous = outline.PreviousOutlineId is { } before
            ? await db.Outlines.Where(o => o.Id == before).Select(o => o.ReadingJson).FirstOrDefaultAsync(cancellationToken) : null;
        var parked = OutlineProcessor.Parked(outline, rateLimits.Value.MaxAttempts);
        var listed = outline.Stage == OutlineStage.Read && await db.Novels.AnyAsync(n => n.DeletedAtUtc == null
            && (outline.BookProjectId != null ? n.ProjectId == outline.BookProjectId
                : outline.SeriesId != null && (n.SeriesId == outline.SeriesId || n.ProjectId == outline.SeriesId)), cancellationToken);
        return new OutlineView(
            outline.Id, outline.Title, Home(outline), outline.Number, outline.WordCount, outline.Stage,
            OutlineReadingCodec.Read(outline.ReadingJson), OutlineReadingCodec.Read(previous), outline.ReadAtUtc,
            outline.OnRemarkable, outline.DriveFileId is not null, outline.PdfPath, parked, Problem(outline, parked), listed);
    }

    private string? Problem(Outline outline, bool parked)
    {
        if (outline.Stage == OutlineStage.Read)
            return outline.DeliveryNote;
        var plain = PlainError.Describe(outline.LastError, "Claude").TrimEnd('.');
        if (plain.Length == 0 || outline.Stage == OutlineStage.Stopped)
            return null;
        var said = char.ToUpperInvariant(plain[0]) + plain[1..];
        return parked ? $"{said}. Folio has stopped trying. Tap the folder, then Retry now."
            : outline.Attempts > 0 ? $"{said}. {outline.Attempts} of {rateLimits.Value.MaxAttempts} tries used; trying again."
            : $"{said}. Waiting to try again.";
    }

    // Every place an outline can go: the next book of each series, each book Folio holds, and a second book
    // after each that has no series. A place's names are its bible's, else its books' own cast and settings.
    private static async Task<IReadOnlyList<OutlineHomeNames>> Homes(FolioDbContext db, CancellationToken cancellationToken)
    {
        var drafts = await db.Novels.Where(n => n.DeletedAtUtc == null)
            .Select(n => new { n.Id, n.ProjectId, n.Title, n.DraftNumber, n.SeriesId, n.SeriesName, n.SeriesSequence })
            .ToListAsync(cancellationToken);
        var books = drafts.GroupBy(n => n.ProjectId).Select(g => g.OrderByDescending(n => n.DraftNumber).First())
            .OrderBy(n => n.SeriesSequence).ThenBy(n => n.Title, StringComparer.Ordinal).ToList();
        var next = new List<OutlineHomeNames>();
        foreach (var group in books.GroupBy(book => book.SeriesId ?? book.ProjectId))
        {
            var first = group.First();
            var ids = group.Select(book => book.Id).ToList();
            var json = await db.SeriesBibles.Where(b => b.SeriesId == group.Key).Select(b => b.Json).FirstOrDefaultAsync(cancellationToken);
            var names = SeriesBibleCodec.Read(json).Entries
                .Where(entry => entry.Kind is BibleKind.Character or BibleKind.Setting)
                .SelectMany(entry => entry.Aliases.Prepend(entry.Name))
                .Concat(await db.DesignRefs.Where(r => ids.Contains(r.NovelId)).Select(r => r.Name).ToListAsync(cancellationToken))
                .Distinct(StringComparer.Ordinal).ToList();
            next.Add(new OutlineHomeNames(
                first.SeriesId is { } series
                    ? OutlineHome.NextInSeries(
                        series, group.Select(book => book.SeriesName).FirstOrDefault(name => !string.IsNullOrWhiteSpace(name)) ?? first.Title,
                        group.Max(book => book.SeriesSequence) + 1)
                    : OutlineHome.AfterBook(first.ProjectId, first.Title),
                names));
        }
        return
        [
            .. next,
            .. books.Select(book => new OutlineHomeNames(
                OutlineHome.ForBook(book.ProjectId, book.SeriesId, book.Title, book.SeriesId is null ? 1 : book.SeriesSequence), [])),
        ];
    }
}
