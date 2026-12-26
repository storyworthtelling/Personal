namespace Folio.Domain.Revising;

/// <summary>
/// Finds a stretch of one text in another that has moved on since (the Folio card, boards 5 and 6): a marked
/// passage of the read draft in the Google Doc as it is today, or a change made on the phone in the Doc as it
/// is when it is written.
///
/// <para><b>Only an exact, single match counts.</b> The stretch is looked for with the words around it, a few
/// more each time, until exactly one place in the other text matches; none, or still more than one once the
/// whole of the first text is used, and it is not found. A change written on approximately the right sentence
/// would be worse than one not written, since nothing would show the author it landed wrong: it waits on the
/// dog-ear instead, with the author's words to copy.</para>
/// </summary>
public static class Anchor
{
    // How many characters of the words around the stretch are tried, a step at a time.
    private static readonly int[] Context = [0, 16, 48, 120, 300, 800, 2_000];

    /// <summary>
    /// Where <c>source[start..end]</c> is in <paramref name="text"/>, or null when it isn't there once, as
    /// tied down by the words around it in <paramref name="source"/>.
    /// </summary>
    public static int? Find(string text, string source, int start, int end)
    {
        ArgumentNullException.ThrowIfNull(text);
        ArgumentNullException.ThrowIfNull(source);
        if (start < 0 || end < start || end > source.Length)
            return null;

        foreach (var around in Context)
        {
            // A point has nothing of its own to match, so it needs the words beside it from the first try.
            if (around == 0 && end == start)
                continue;

            var from = Math.Max(0, start - around);
            var to = Math.Min(source.Length, end + around);
            var found = Matches(text, source, from, to);
            if (found.Count == 1)
                return found[0] + (start - from);
            if (found.Count == 0 || (from == 0 && to == source.Length))
                return null;
        }

        return null;
    }

    /// <summary>
    /// Each of <paramref name="edits"/> (made to <paramref name="before"/>) placed in <paramref name="text"/>,
    /// in the same order, or null where its passage can't be found there once. An edit that would overlap one
    /// already placed is left unplaced too.
    /// </summary>
    public static IReadOnlyList<TextEdit?> Place(string text, string before, IReadOnlyList<TextEdit> edits)
    {
        var placed = new List<TextEdit?>(edits.Count);
        var taken = new List<(int Start, int End)>();
        foreach (var edit in edits)
        {
            var at = Find(text, before, edit.Start, edit.End);
            if (at is not { } start)
            {
                placed.Add(null);
                continue;
            }

            var end = start + (edit.End - edit.Start);
            if (taken.Any(span => start < span.End && span.Start < end || start == span.Start && end == span.End))
            {
                placed.Add(null);
                continue;
            }

            taken.Add((start, end));
            placed.Add(new TextEdit(start, end, edit.Inserted));
        }

        return placed;
    }

    // Where source[from..to] occurs in text, the first two at most: one is the answer, two is not yet.
    private static List<int> Matches(string text, string source, int from, int to)
    {
        var needle = source.AsSpan(from, to - from);
        var found = new List<int>(2);
        var at = 0;
        while (found.Count < 2 && at <= text.Length - needle.Length)
        {
            var next = text.AsSpan(at).IndexOf(needle, StringComparison.Ordinal);
            if (next < 0)
                break;
            found.Add(at + next);
            at += next + 1;
        }

        return found;
    }
}
