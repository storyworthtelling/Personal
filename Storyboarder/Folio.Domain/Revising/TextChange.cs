namespace Folio.Domain.Revising;

/// <summary>One change to a text: the characters <c>[Start, End)</c> of the text before it, replaced by <see cref="Inserted"/>.</summary>
public sealed record TextEdit(int Start, int End, string Inserted)
{
    /// <summary>Whether it takes nothing out and only adds.</summary>
    public bool IsInsertion => End == Start;
}

/// <summary>What a stretch of the change does: stays, is taken out, or is added.</summary>
public enum SegmentKind
{
    Same,
    Gone,
    New,
}

/// <summary>One stretch of a change as the fix screen draws it (board 5): struck in rose if gone, underlined in green if new.</summary>
public sealed record ChangeSegment(SegmentKind Kind, string Text);

/// <summary>
/// The words a person changed, worked out by comparing the text before with the text after (the Folio card,
/// boards 5 and 6). Folio writes only these into the Google Doc, so anything else in the Doc, typed there
/// meanwhile or formatted there, is left as it is.
///
/// <para>The comparison is by word, not by letter: a word half rewritten is shown, and written, as the whole
/// word. Two changes only a few short words apart (at most <see cref="MergeWords"/>) read as one, which is how a
/// person thinks of rewriting a phrase: "whispered the word and the door unbarred" struck as a whole, rather than
/// a patchwork keeping "the" and "door" in place.</para>
///
/// <para>A whole book with one change in it costs no more than the change: what the two texts share at the start
/// and at the end is set aside before anything is compared, and only what is left between is compared word by
/// word. A middle too large to compare (<see cref="MostCompared"/>) is one change.</para>
/// </summary>
public static class TextChange
{
    /// <summary>The most words between two changes that still read as one change.</summary>
    public const int MergeWords = 3;

    /// <summary>The largest product of the two middles' word counts compared word by word.</summary>
    public const long MostCompared = 4_000_000;

    /// <summary>The edits that turn <paramref name="before"/> into <paramref name="after"/>, in order, none overlapping.</summary>
    public static IReadOnlyList<TextEdit> Edits(string before, string after) =>
        [.. Merged(Raw(before ?? string.Empty, after ?? string.Empty), before ?? string.Empty)];

    /// <summary>The change drawn as a run of kept, struck and added stretches.</summary>
    public static IReadOnlyList<ChangeSegment> Segments(string before, string after)
    {
        before ??= string.Empty;
        var segments = new List<ChangeSegment>();
        var at = 0;
        foreach (var edit in Edits(before, after))
        {
            if (edit.Start > at)
                segments.Add(new ChangeSegment(SegmentKind.Same, before[at..edit.Start]));
            if (edit.End > edit.Start)
                segments.Add(new ChangeSegment(SegmentKind.Gone, before[edit.Start..edit.End]));
            if (edit.Inserted.Length > 0)
                segments.Add(new ChangeSegment(SegmentKind.New, edit.Inserted));
            at = edit.End;
        }

        if (at < before.Length)
            segments.Add(new ChangeSegment(SegmentKind.Same, before[at..]));
        return segments;
    }

    /// <summary>The text with the edits made, the edits in the order <see cref="Edits"/> gives them.</summary>
    public static string Apply(string before, IReadOnlyList<TextEdit> edits)
    {
        var builder = new System.Text.StringBuilder(before.Length);
        var at = 0;
        foreach (var edit in edits.OrderBy(edit => edit.Start))
        {
            builder.Append(before, at, edit.Start - at).Append(edit.Inserted);
            at = edit.End;
        }

        return builder.Append(before, at, before.Length - at).ToString();
    }

    // The edits word by word, before any are joined.
    private static List<TextEdit> Raw(string before, string after)
    {
        // What the two share at the start and the end, cut back to the edge of a word so a word half changed
        // is compared whole.
        var shortest = Math.Min(before.Length, after.Length);
        var head = 0;
        while (head < shortest && before[head] == after[head])
            head++;
        if (head == before.Length && head == after.Length)
            return [];

        var tail = 0;
        while (tail < shortest - head && before[before.Length - 1 - tail] == after[after.Length - 1 - tail])
            tail++;

        while (head > 0 && Kind(before[head - 1]) == CharKind.Word
               && (Kind(At(before, head)) == CharKind.Word || Kind(At(after, head)) == CharKind.Word))
            head--;
        while (tail > 0 && Kind(before[before.Length - tail]) == CharKind.Word
               && (Kind(At(before, before.Length - tail - 1)) == CharKind.Word || Kind(At(after, after.Length - tail - 1)) == CharKind.Word))
            tail--;

        var beforeMiddle = Tokens(before, head, before.Length - tail);
        var afterMiddle = Tokens(after, head, after.Length - tail);

        if ((long)beforeMiddle.Count * afterMiddle.Count > MostCompared || beforeMiddle.Count == 0 || afterMiddle.Count == 0)
            return [new TextEdit(head, before.Length - tail, after[head..(after.Length - tail)])];

        return Compare(before, after, beforeMiddle, afterMiddle);
    }

    // The longest run of words the two middles share, kept; everything else is an edit.
    private static List<TextEdit> Compare(string before, string after, List<(int Start, int End)> a, List<(int Start, int End)> b)
    {
        var n = a.Count;
        var m = b.Count;
        var lengths = new int[(n + 1) * (m + 1)];
        for (var i = n - 1; i >= 0; i--)
        {
            for (var j = m - 1; j >= 0; j--)
            {
                lengths[i * (m + 1) + j] = Same(before, a[i], after, b[j])
                    ? lengths[(i + 1) * (m + 1) + j + 1] + 1
                    : Math.Max(lengths[(i + 1) * (m + 1) + j], lengths[i * (m + 1) + j + 1]);
            }
        }

        var edits = new List<TextEdit>();
        int x = 0, y = 0;
        int? goneFrom = null;
        int? newFrom = null;
        int newTo = 0;

        void Flush(int beforeAt)
        {
            if (goneFrom is null && newFrom is null)
                return;
            var start = goneFrom ?? beforeAt;
            var inserted = newFrom is { } from ? after[from..newTo] : string.Empty;
            edits.Add(new TextEdit(start, beforeAt, inserted));
            goneFrom = null;
            newFrom = null;
        }

        while (x < n || y < m)
        {
            if (x < n && y < m && Same(before, a[x], after, b[y]))
            {
                Flush(a[x].Start);
                x++;
                y++;
            }
            else if (y < m && (x == n || lengths[x * (m + 1) + y + 1] >= lengths[(x + 1) * (m + 1) + y]))
            {
                newFrom ??= b[y].Start;
                newTo = b[y].End;
                goneFrom ??= x < n ? a[x].Start : null;
                y++;
            }
            else
            {
                goneFrom ??= a[x].Start;
                x++;
            }
        }

        Flush(n > 0 ? a[^1].End : 0);
        return edits;
    }

    // Two edits a few short words apart become one, covering the words between.
    private static IEnumerable<TextEdit> Merged(List<TextEdit> edits, string before)
    {
        TextEdit? open = null;
        string? openAfter = null;
        foreach (var edit in edits)
        {
            if (open is not null)
            {
                var between = before[open.End..edit.Start];
                if (Words(between) <= MergeWords)
                {
                    openAfter = openAfter + between + edit.Inserted;
                    open = new TextEdit(open.Start, edit.End, openAfter);
                    continue;
                }

                yield return open;
            }

            open = edit;
            openAfter = edit.Inserted;
        }

        if (open is not null)
            yield return open;
    }

    private static int Words(string text)
    {
        var count = 0;
        var inWord = false;
        foreach (var character in text)
        {
            var word = Kind(character) == CharKind.Word;
            if (word && !inWord)
                count++;
            inWord = word;
        }

        return count;
    }

    private static bool Same(string left, (int Start, int End) a, string right, (int Start, int End) b) =>
        a.End - a.Start == b.End - b.Start && string.CompareOrdinal(left, a.Start, right, b.Start, a.End - a.Start) == 0;

    // A word, a run of spaces, or one other character.
    private static List<(int Start, int End)> Tokens(string text, int from, int to)
    {
        var tokens = new List<(int, int)>();
        var at = from;
        while (at < to)
        {
            var kind = Kind(text[at]);
            var end = at + 1;
            if (kind != CharKind.Other)
            {
                while (end < to && Kind(text[end]) == kind)
                    end++;
            }

            tokens.Add((at, end));
            at = end;
        }

        return tokens;
    }

    private enum CharKind
    {
        Word,
        Space,
        Other,
    }

    private static char At(string text, int index) => index >= 0 && index < text.Length ? text[index] : '\0';

    private static CharKind Kind(char character) =>
        char.IsLetterOrDigit(character) || character is '\'' or '’' ? CharKind.Word
        : char.IsWhiteSpace(character) ? CharKind.Space
        : CharKind.Other;
}
