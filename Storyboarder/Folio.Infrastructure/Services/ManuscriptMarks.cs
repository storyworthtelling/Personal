using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Folio.Domain.Analysis;
using Folio.Domain.Markup;
using Folio.Domain.Model;
using Folio.Domain.Revising;
using Folio.Domain.Time;
using Folio.Infrastructure.External;
using Folio.Infrastructure.Persistence;
using Folio.Infrastructure.Pipeline;
using TextChapter = Folio.Domain.Text.ChapterSpan;

namespace Folio.Infrastructure.Services;

/// <summary>One read draft's marks as the phone lists them, and what the phone knows of them.</summary>
public sealed record DraftMarks(
    Guid DraftId,
    int DraftNumber,
    string Title,
    string DocId,
    string Manuscript,
    IReadOnlyList<TextChapter> Chapters,
    IReadOnlyList<PhoneMark> Marks,
    IReadOnlyDictionary<string, DateTimeOffset> Settled)
{
    public IReadOnlySet<string> SettledKeys => Settled.Keys.ToHashSet(StringComparer.Ordinal);
}

/// <summary>The Doc as it is today and its chapters, with their open marks (board 6).</summary>
public sealed record OpenedChapters(DocText Doc, IReadOnlyList<ChapterRow> Rows);

/// <summary>A marked passage as it is in the Doc now, ready to fix (board 5).</summary>
public sealed record OpenedPassage(DocText Doc, PassageWindow Window);

/// <summary>
/// The report's marks on the phone, and fixing them in the Google Doc (the Folio card, boards 1, 4 and 5).
///
/// <para>The marks are the report's own (<see cref="MarkSource"/>, over the same fold the report is drawn from,
/// <see cref="ReviewProcessor.FoldReport"/>), so the phone and the page never list different marks. Settling a mark
/// is a note on this phone only (<see cref="SettledMark"/>).</para>
///
/// <para>A fix is written into the Doc as it is when the fix is made: the passage is found there by its own words
/// (<see cref="Anchor"/>), so the paragraph opened is the Doc's today rather than the read draft's, and the write
/// places only the changed words. Undo writes the old words back the same way.</para>
///
/// <para>One log line an act, counts only (<c>MARKS fix written: 2 changes</c>); never the words.</para>
/// </summary>
public sealed class ManuscriptMarks(
    IDbContextFactory<FolioDbContext> dbContextFactory, IManuscriptDoc doc, IClock clock,
    ILogger<ManuscriptMarks>? logger = null)
{
    public async Task<DraftMarks> LoadAsync(Guid draftId, CancellationToken cancellationToken)
    {
        await using var db = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        var novel = await db.Novels.AsNoTracking().FirstOrDefaultAsync(n => n.Id == draftId, cancellationToken)
            ?? throw new InvalidOperationException("This draft isn’t on this phone any more.");
        var analysis = await db.BookAnalyses.AsNoTracking().FirstOrDefaultAsync(a => a.NovelId == draftId, cancellationToken);
        var manuscript = await ReviewProcessor.Manuscript(db, draftId, cancellationToken);
        var chapters = await db.Chapters.AsNoTracking()
            .Where(chapter => chapter.NovelId == draftId)
            .OrderBy(chapter => chapter.Number)
            .Select(chapter => new TextChapter(chapter.Number, chapter.Label, chapter.StartOffset, chapter.EndOffset))
            .ToListAsync(cancellationToken);
        var settled = await db.SettledMarks.AsNoTracking()
            .Where(mark => mark.NovelId == draftId)
            .ToDictionaryAsync(mark => mark.FindingKey, mark => mark.SettledAtUtc, StringComparer.Ordinal, cancellationToken);

        IReadOnlyList<PhoneMark> marks = [];
        if (analysis?.ConsolidatedJson is not null)
        {
            var folded = await ReviewProcessor.FoldReport(
                db, novel, analysis, novel.WordCount,
                await ReviewProcessor.SceneJudgements(db, draftId, cancellationToken),
                await ReviewProcessor.ReadSynthesis(db, draftId, cancellationToken), cancellationToken);
            var marked = MarkSource.Build(
                ManuscriptText.ForPrint(manuscript), folded,
                [.. chapters.Select(chapter => new ChapterSpan(chapter.Number, chapter.StartOffset, chapter.EndOffset))]);
            marks = MarkList.From(marked, manuscript, chapters);
        }

        logger?.LogInformation("MARKS opened: {Count} marks, {Settled} settled", marks.Count, settled.Count);
        return new DraftMarks(novel.Id, novel.DraftNumber, novel.Title, novel.GoogleDocId, manuscript, chapters, marks, settled);
    }

    /// <summary>Whether the book's manuscript is a Google Doc Folio can write into.</summary>
    public Task<DocKind> KindAsync(string docId, string accessToken, CancellationToken cancellationToken) =>
        doc.KindAsync(docId, accessToken, cancellationToken);

    /// <summary>
    /// Makes a Google Doc copy of the draft's manuscript file beside it, and has the draft read and write that Doc
    /// from now on.
    /// </summary>
    public async Task ConvertAsync(Guid draftId, string docId, string accessToken, CancellationToken cancellationToken)
    {
        var (id, name) = await doc.ConvertAsync(docId, accessToken, cancellationToken);
        await using var db = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        var novel = await db.Novels.FirstAsync(n => n.Id == draftId, cancellationToken);
        novel.GoogleDocId = id;
        novel.GoogleDocName = name;
        novel.UpdatedAtUtc = clock.UtcNow;
        await db.SaveChangesAsync(cancellationToken);
        logger?.LogInformation("MARKS manuscript converted to a Google Doc");
    }

    /// <summary>The marked passage as it is in the Doc today, or null when the Doc's words there have changed.</summary>
    public async Task<OpenedPassage?> OpenAsync(DraftMarks draft, PhoneMark mark, string accessToken, CancellationToken cancellationToken)
    {
        var text = await doc.ReadAsync(draft.DocId, accessToken, cancellationToken);
        if (Anchor.Find(text.Text, draft.Manuscript, mark.Start, mark.End) is not { } at)
        {
            logger?.LogInformation("MARKS passage not found in the Doc");
            return null;
        }

        return new OpenedPassage(text, PassageWindow.Around(text.Text, at, at + (mark.End - mark.Start)));
    }

    /// <summary>The Doc's chapters as it is today, each with how many of its marks are open (board 6).</summary>
    public async Task<OpenedChapters> ChaptersAsync(DraftMarks draft, string accessToken, CancellationToken cancellationToken)
    {
        var text = await doc.ReadAsync(draft.DocId, accessToken, cancellationToken);
        var rows = ChapterEditing.Chapters(text.Text, draft.Manuscript, draft.Marks, draft.SettledKeys);
        logger?.LogInformation("CHAPTERS opened: {Count} chapters", rows.Count);
        return new OpenedChapters(text, rows);
    }

    /// <summary>
    /// Saves a chapter edited on the phone (<paramref name="before"/> to <paramref name="after"/>, both the whole
    /// Doc): only the changed words are written. Editing a chapter settles no mark; a mark is settled from its own
    /// fix screen.
    /// </summary>
    public async Task<DocWrite> SaveChapterAsync(
        DraftMarks draft, string before, string after, string accessToken, CancellationToken cancellationToken)
    {
        var write = await doc.WriteAsync(draft.DocId, accessToken, before, after, cancellationToken);
        Log("chapter save", write);
        return write;
    }

    /// <summary>Writes the fix (<paramref name="before"/> to <paramref name="after"/>, both the whole Doc) and settles the mark once it lands.</summary>
    public async Task<DocWrite> FixAsync(
        DraftMarks draft, PhoneMark mark, string before, string after, string accessToken, CancellationToken cancellationToken)
    {
        var write = await doc.WriteAsync(draft.DocId, accessToken, before, after, cancellationToken);
        Log("fix", write);
        if (write.Outcome == DocWriteOutcome.Written)
            await SettleAsync(draft.DraftId, mark.Key, cancellationToken);
        return write;
    }

    /// <summary>Puts the old words back (the dog-ear's Undo), and opens the mark again once they land.</summary>
    public async Task<DocWrite> UndoAsync(
        DraftMarks draft, PhoneMark mark, string fixedText, string originalText, string accessToken, CancellationToken cancellationToken)
    {
        var write = await doc.WriteAsync(draft.DocId, accessToken, fixedText, originalText, cancellationToken);
        Log("undo", write);
        if (write.Outcome != DocWriteOutcome.NotPlaced)
            await UnsettleAsync(draft.DraftId, mark.Key, cancellationToken);
        return write;
    }

    public async Task SettleAsync(Guid draftId, string key, CancellationToken cancellationToken)
    {
        await using var db = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        if (await db.SettledMarks.AnyAsync(mark => mark.NovelId == draftId && mark.FindingKey == key, cancellationToken))
            return;
        db.SettledMarks.Add(new SettledMark { NovelId = draftId, FindingKey = key, SettledAtUtc = clock.UtcNow });
        await db.SaveChangesAsync(cancellationToken);
    }

    public async Task UnsettleAsync(Guid draftId, string key, CancellationToken cancellationToken)
    {
        await using var db = await dbContextFactory.CreateDbContextAsync(cancellationToken);
        db.SettledMarks.RemoveRange(db.SettledMarks.Where(mark => mark.NovelId == draftId && mark.FindingKey == key));
        await db.SaveChangesAsync(cancellationToken);
    }

    private void Log(string act, DocWrite write)
    {
        if (write.Outcome == DocWriteOutcome.NotPlaced)
            logger?.LogWarning("MARKS {Act} not placed: the passage changed in the Doc", act);
        else
            logger?.LogInformation("MARKS {Act} {Outcome}: {Changes} changes", act, write.Outcome == DocWriteOutcome.Written ? "written" : "unchanged", write.Changes);
    }
}
