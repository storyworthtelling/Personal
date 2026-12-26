using Folio.Domain.Readiness;
using Folio.Domain.Text;
using Storyworthtelling.Time;

namespace Folio.Domain.Revising;

/// <summary>A chapter of the Doc as it is today, where it is in the Doc's text, and how many of its marks are open.</summary>
public sealed record ChapterRow(int Number, string Heading, int Start, int End, int OpenMarks);

/// <summary>
/// An open mark underlined in the chapter editor: where it is in the chapter's text, its severity, solid for a
/// must and dashed for a should or could, and the slip a tap on it shows ("Prof. Craft · arc · should").
/// </summary>
public sealed record MarkUnderline(string Key, int Start, int End, ReadinessTier Severity, bool Solid, string Slip)
{
    /// <summary>The note itself, under the slip's line.</summary>
    public string Note { get; init; } = string.Empty;
}

/// <summary>
/// Editing a chapter of the Google Doc on the phone (the Folio card, board 6, the owner's approved mock-up).
///
/// <para>The chapters are the Doc's own as it is today (<see cref="ChapterDetector"/> over its text), so a chapter
/// added or cut in the Doc since the read is there as it is. A mark is underlined only where its passage is found
/// in the Doc by its own words (<see cref="Anchor"/>); a passage rewritten since isn't guessed at. A note about a
/// whole chapter is counted by its chapter's number and has nothing to underline.</para>
///
/// <para>A save replaces the chapter's text in the Doc as last saved and hands both whole texts to
/// <see cref="IManuscriptDoc.WriteAsync"/>, which writes only the words that changed, so the Doc's formatting is
/// kept wherever the words were.</para>
/// </summary>
public static class ChapterEditing
{
    public static IReadOnlyList<ChapterRow> Chapters(
        string doc, string read, IReadOnlyList<PhoneMark> marks, IReadOnlySet<string> settled)
    {
        ArgumentNullException.ThrowIfNull(doc);
        var spans = new ChapterDetector().Detect(doc);
        var open = marks.Where(mark => !settled.Contains(mark.Key)).ToList();
        var counts = new int[spans.Count];

        foreach (var mark in open)
        {
            var index = -1;
            if (!mark.OnAPassage)
                index = spans.ToList().FindIndex(span => span.Number == mark.Chapter);
            else if (Place(doc, read, mark) is { } at)
                index = spans.ToList().FindIndex(span => at.Start >= span.StartOffset && at.Start < span.EndOffset);
            if (index >= 0)
                counts[index]++;
        }

        return [.. spans.Select((span, i) => new ChapterRow(span.Number, span.Label, span.StartOffset, span.EndOffset, counts[i]))];
    }

    /// <summary>The chapter's open marks found in the Doc, in the chapter text's own offsets, in reading order.</summary>
    public static IReadOnlyList<MarkUnderline> Underlines(
        string doc, ChapterRow chapter, string read, IReadOnlyList<PhoneMark> marks, IReadOnlySet<string> settled)
    {
        var lines = new List<MarkUnderline>();
        foreach (var mark in marks.Where(mark => mark.OnAPassage && !settled.Contains(mark.Key)))
        {
            if (Place(doc, read, mark) is not { } at || at.Start < chapter.Start || at.End > chapter.End)
                continue;
            lines.Add(new MarkUnderline(
                mark.Key, at.Start - chapter.Start, at.End - chapter.Start, mark.Severity,
                mark.Severity == ReadinessTier.Must, $"{mark.Who} · {MarkWords.TierWord(mark.Severity)}")
            {
                Note = mark.Note,
            });
        }

        return [.. lines.OrderBy(line => line.Start)];
    }

    /// <summary>The whole Doc as last saved, with the chapter's text in place of what it held.</summary>
    public static string WithChapter(string saved, ChapterRow chapter, string text) =>
        string.Concat(saved.AsSpan(0, chapter.Start), text, saved.AsSpan(chapter.End));

    /// <summary>The chapter once its text is <paramref name="text"/>: it starts where it did.</summary>
    public static ChapterRow Resized(ChapterRow chapter, string text) => chapter with { End = chapter.Start + text.Length };

    /// <summary>
    /// The part of the chapter the editor opens: all but the blank end before the next chapter, so deleting to the
    /// end can't run this chapter into the next one's heading.
    /// </summary>
    public static ChapterRow Editable(string doc, ChapterRow chapter)
    {
        var end = chapter.End;
        while (end > chapter.Start && char.IsWhiteSpace(doc[end - 1]))
            end--;
        return chapter with { End = end };
    }

    /// <summary>The first mark starting after the cursor, else the first in the chapter; null when there are none.</summary>
    public static MarkUnderline? NextMark(IReadOnlyList<MarkUnderline> lines, int cursor) =>
        lines.FirstOrDefault(line => line.Start > cursor) ?? lines.FirstOrDefault();

    /// <summary>The mark the cursor is in (either end counts), whose slip shows.</summary>
    public static MarkUnderline? MarkAt(IReadOnlyList<MarkUnderline> lines, int cursor) =>
        lines.FirstOrDefault(line => cursor >= line.Start && cursor <= line.End);

    // Where a mark's passage is in the Doc today; a point mark takes the word after it, so there is something to underline.
    private static (int Start, int End)? Place(string doc, string read, PhoneMark mark)
    {
        if (Anchor.Find(doc, read, mark.Start, mark.End) is not { } start)
            return null;
        if (mark.End > mark.Start)
            return (start, start + (mark.End - mark.Start));

        var from = start;
        while (from < doc.Length && char.IsWhiteSpace(doc[from]))
            from++;
        var to = from;
        while (to < doc.Length && (char.IsLetterOrDigit(doc[to]) || doc[to] is '\'' or '’' or '-'))
            to++;
        return to > from ? (from, to) : null;
    }
}

/// <summary>
/// When the chapter editor saves (board 6): a few seconds after the typing stops, one save at a time, and a failed
/// save tried again after the same wait. Time is handed in, so the rule is tested without a clock.
/// </summary>
public sealed class Autosave(DateTimeOffset opened)
{
    /// <summary>How long the typing has to have stopped before the chapter is saved.</summary>
    public static readonly TimeSpan Wait = TimeSpan.FromSeconds(3);

    private DateTimeOffset lastSaved = opened;
    private DateTimeOffset quietFrom = opened;
    private bool dirty;
    private bool saving;

    /// <summary>Whether there is typing not yet in the Doc.</summary>
    public bool Unsaved => dirty || saving;

    public void Typed(DateTimeOffset now)
    {
        dirty = true;
        quietFrom = now;
    }

    public bool Due(DateTimeOffset now) => dirty && !saving && now - quietFrom >= Wait;

    /// <summary>A save has started with the text as it is now; typing from here is saved next.</summary>
    public void Begin()
    {
        saving = true;
        dirty = false;
    }

    public void Saved(DateTimeOffset now)
    {
        saving = false;
        lastSaved = now;
    }

    public void Failed(DateTimeOffset now)
    {
        saving = false;
        dirty = true;
        quietFrom = now;
    }

    /// <summary>The quiet line under the chapter's title.</summary>
    public string Line(DateTimeOffset now, TimeZoneInfo zone) =>
        saving ? "Saving to the Google Doc"
        : dirty ? "Not saved yet"
        : now - lastSaved < TimeSpan.FromMinutes(1) ? "Saved to the Google Doc a moment ago"
        : "Saved to the Google Doc " + RelativeTime.Format(lastSaved, now, zone);
}

/// <summary>Every sentence the chapter list and the chapter editor say (board 6).</summary>
public static class ChapterWords
{
    /// <summary>"3 open marks", or "No open marks".</summary>
    public static string OpenMarks(int open) =>
        open == 0 ? "No open marks" : Quantities.Count(open, "open mark");

    /// <summary>"7 · The cold kiln" for a heading that numbers and names the chapter; any other heading as it is.</summary>
    public static string Title(string heading)
    {
        var named = System.Text.RegularExpressions.Regex.Match(
            heading ?? string.Empty, @"^\s*chapter\s+(\S+?)\s*[:.—–-]+\s*(\S.*?)\s*$",
            System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.CultureInvariant);
        return named.Success ? $"{named.Groups[1].Value} · {named.Groups[2].Value}" : (heading ?? string.Empty).Trim();
    }
}
