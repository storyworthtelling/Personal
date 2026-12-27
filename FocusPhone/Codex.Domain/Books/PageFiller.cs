namespace Codex.Domain.Books;

/// <summary>Where a note too long for the margin goes on.</summary>
public enum NoteGoesOn
{
    /// <summary>It is all in the margin.</summary>
    Nowhere,

    /// <summary>Across the foot of the same page.</summary>
    Below,

    /// <summary>After the chapter's last line.</summary>
    AtTheEnd,
}

/// <summary>A note measured for the margin.</summary>
/// <param name="Lines">How many lines it takes there.</param>
/// <param name="After">How many lines, set across the whole page, what follows this many of its margin lines takes.</param>
public record MarginNote(string Id, int Lines, Func<int, int> After)
{
    /// <summary>Whether it is never parted, whatever its length: something drawn, which has no lines to go on at.</summary>
    public bool Whole { get; init; }
}

/// <summary>Something set whole: a line of the text, a heading, a picture.</summary>
/// <param name="Before">The space over it, which it doesn't need at the top of a page.</param>
/// <param name="Notes">The notes cited in it, in order.</param>
/// <param name="Keep">Whether it may not be the last on its page while something follows it.</param>
/// <param name="Across">Whether it takes the margin too, so the notes above must be finished first.</param>
public record SetRow(double Height, double Before = 0, bool Keep = false, bool Across = false)
{
    public IReadOnlyList<MarginNote> Notes { get; init; } = [];
}

/// <param name="Row">The line it belongs to, counted from the page's first.</param>
/// <param name="Shown">How many of its lines stand in the margin. None at all when there was no room even to begin it.</param>
public sealed record NotePlaced(MarginNote Note, int Row, double Top, int Shown, NoteGoesOn GoesOn);

/// <param name="Tops">Where each row on the page starts.</param>
/// <param name="FootTop">Where what goes on across the foot starts.</param>
public sealed record FilledPage(IReadOnlyList<double> Tops, IReadOnlyList<NotePlaced> Notes, double FootTop);

/// <summary>The measures a page is filled by, in points.</summary>
/// <param name="Column">How tall the page's room is.</param>
/// <param name="NoteLine">A line of a note in the margin.</param>
/// <param name="FootLine">A line of a note across the foot.</param>
public sealed record PageMeasures(double Column, double NoteLine, double FootLine);

/// <summary>
/// Fills the reMarkable's pages with a book and its notes, each note beside the line that cites it (the owner's approved boards
/// 10 and 11). Where the notes run past the foot the page ends early, so a note is never on another page than its line. A long
/// one begins in the margin and goes on across the foot; one longer than half a page finishes at the chapter's end.
/// </summary>
public static class PageFiller
{
    /// <summary>The most lines one note takes in the margin, so it leaves room for the next.</summary>
    public const int MostLines = 14;

    /// <summary>The space between two notes, and over the first one across the foot.</summary>
    public const double NoteGap = 6;

    private sealed record Going(double Cursor, double Foot);

    /// <summary>The page that begins with a row.</summary>
    public static FilledPage Fill(IReadOnlyList<SetRow> rows, int from, PageMeasures page)
    {
        var filled = Fill(rows, from, rows.Count, page);
        var count = filled.Tops.Count;
        if (from + count >= rows.Count)
        {
            return filled;
        }
        // A heading goes over the page with what it heads, unless the whole page is kept together.
        while (count > 0 && rows[from + count - 1].Keep)
        {
            count--;
        }
        return count == 0 || count == filled.Tops.Count ? filled : Fill(rows, from, from + count, page);
    }

    private static FilledPage Fill(IReadOnlyList<SetRow> rows, int from, int to, PageMeasures page)
    {
        var tops = new List<double>();
        var placed = new List<NotePlaced>();
        var going = new Going(0, 0);
        var y = 0.0;
        for (var i = from; i < to; i++)
        {
            var row = rows[i];
            var top = i == from ? 0 : y + row.Before;
            if (row.Across)
            {
                top = Math.Max(top, going.Cursor);
            }
            var bottom = top + row.Height;
            var next = row.Across ? going with { Cursor = bottom + NoteGap } : going;
            var notes = new List<NotePlaced>();
            var fits = true;
            foreach (var note in row.Notes)
            {
                var (one, after) = Usual(note, i - from, top, next, page);
                if (!Fits(bottom, after, page))
                {
                    fits = false;
                    if (i > from)
                    {
                        break;
                    }
                    (one, after) = Forced(note, bottom, top, next, page);
                }
                notes.Add(one);
                next = after;
            }
            if (i > from && !(fits && Fits(bottom, next, page)))
            {
                break;
            }
            tops.Add(top);
            placed.AddRange(notes);
            (going, y) = (next, bottom);
        }
        return new FilledPage(tops, placed, page.Column - going.Foot);
    }

    private static bool Fits(double bottom, Going after, PageMeasures page) =>
        bottom <= page.Column - after.Foot + 0.01 && after.Cursor - NoteGap <= page.Column - after.Foot + 0.01;

    private static (NotePlaced, Going) Usual(MarginNote note, int row, double anchor, Going going, PageMeasures page)
    {
        var top = Math.Max(anchor, going.Cursor);
        if (note.Whole || note.Lines <= MostLines)
        {
            return (new NotePlaced(note, row, top, note.Lines, NoteGoesOn.Nowhere), going with { Cursor = top + note.Lines * page.NoteLine + NoteGap });
        }
        // Its last line in the margin says where it goes on.
        const int shown = MostLines - 1;
        var rest = note.After(shown) * page.FootLine;
        var ends = note.After(0) * page.FootLine > page.Column / 2;
        return (new NotePlaced(note, row, top, shown, ends ? NoteGoesOn.AtTheEnd : NoteGoesOn.Below),
            new Going(top + MostLines * page.NoteLine + NoteGap, ends ? going.Foot : going.Foot + rest + NoteGap));
    }

    // The first line of a page has nowhere better to go, so a note there is no room for is begun and finished at the end.
    private static (NotePlaced, Going) Forced(MarginNote note, double bottom, double anchor, Going going, PageMeasures page)
    {
        var top = Math.Max(anchor, going.Cursor);
        var room = (int)((page.Column - going.Foot - top) / page.NoteLine);
        var shown = Math.Min(Math.Min(room, MostLines) - 1, note.Lines - 1);
        return shown < 1 || bottom > page.Column - going.Foot
            ? (new NotePlaced(note, 0, top, 0, NoteGoesOn.AtTheEnd), going)
            : (new NotePlaced(note, 0, top, shown, NoteGoesOn.AtTheEnd), going with { Cursor = top + (shown + 1) * page.NoteLine + NoteGap });
    }
}
