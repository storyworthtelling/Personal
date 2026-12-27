namespace Codex.Domain.Books;

public enum FixKind
{
    /// <summary>What a word really says.</summary>
    Word,

    /// <summary>A note's mark stands after this word; the value is the mark.</summary>
    Cites,

    /// <summary>A note opens with this word; the value is its mark.</summary>
    OpensNote,

    /// <summary>What looked like a note's mark by this word isn't one.</summary>
    NoMark,

    /// <summary>The page is blank.</summary>
    Blank,

    /// <summary>The page is right as it is about this doubt, so it isn't asked again; the value is the doubt's kind.</summary>
    LetBe,

    /// <summary>A verse of the Bible opens with this word; the value is its number.</summary>
    OpensVerse,
}

/// <summary>
/// One thing put right on a page, by Claude or the owner. The page's own reading is never written over: a page taken again
/// has a new id, and what was put right on the old one goes with it.
/// </summary>
/// <param name="Page">The page's id in the book.</param>
/// <param name="Where">The word it is about, by its box.</param>
/// <param name="ToCheck">Whether the owner still has to say it is right, as for a Greek word Claude read.</param>
public sealed record PageFix(string Page, FixKind Kind, Box Where, string Value, bool ToCheck = false);

public static class PageFixes
{
    /// <summary>The page with everything put right that has been.</summary>
    public static ReadPage Apply(ReadPage page, IEnumerable<PageFix> fixes)
    {
        foreach (var fix in fixes)
        {
            page = fix.Kind switch
            {
                FixKind.Blank => page with { KnownBlank = true },
                FixKind.LetBe => page,
                _ => page with { Lines = page.Lines.Select(line => Apply(line, fix)).OfType<ReadLine>().ToList() },
            };
        }
        return page;
    }

    private static ReadLine? Apply(ReadLine line, PageFix fix)
    {
        var at = line.Words.ToList().FindIndex(word => Same(word.Box, fix.Where));
        if (at < 0)
        {
            return line;
        }

        var words = line.Words.ToList();
        var word = words[at];
        words[at] = fix.Kind switch
        {
            FixKind.Word => word with { Text = fix.Value, Sure = 1 },
            FixKind.Cites => word with { Trail = fix.Value },
            FixKind.OpensNote or FixKind.OpensVerse => word with { Lead = fix.Value },
            _ => word with { Lead = "", Trail = "" },
        };
        if (fix.Kind == FixKind.OpensNote)
        {
            // Whatever the figure in front of it was read as goes.
            words.RemoveRange(0, at);
        }
        else if (fix.Kind == FixKind.OpensVerse && at > 0 && Math.Abs(words[at - 1].Text.Length - fix.Value.Length) <= 1 && words[at - 1].Text.All(char.IsAsciiDigit))
        {
            words.RemoveAt(at - 1);
        }
        words = words.Where(held => held.Text.Length > 0 || held.Lead.Length + held.Trail.Length > 0).ToList();
        return words.Count == 0 ? null : line with { Words = words };
    }

    // A word that begins with a big capital is made wider once the capital is joined to it, so its left side can't be trusted.
    public static bool Same(Box one, Box other) => one.Right == other.Right && one.Top == other.Top && one.Bottom == other.Bottom;

    /// <summary>
    /// What to write over the word on the page when the text it was shown as had more in front: its big first letter, or a
    /// quotation mark put back.
    /// </summary>
    public static string Under(ReadPage page, PageDoubt doubt, string right)
    {
        var read = page.Lines.SelectMany(line => line.Words).FirstOrDefault(word => Same(word.Box, doubt.Where))?.Text ?? doubt.Subject;
        var extra = doubt.Subject.Length > read.Length && doubt.Subject.EndsWith(read, StringComparison.Ordinal) ? doubt.Subject[..^read.Length] : "";
        return extra.Length > 0 && right.StartsWith(extra, StringComparison.Ordinal) ? right[extra.Length..] : right;
    }
}

/// <summary>Finds words on a page as somebody else has written them out, whatever their stops and capitals.</summary>
public static class Phrase
{
    private const int FewestLetters = 8;

    /// <returns>The first and last word of the only place that says it, or null when there is none or more than one.</returns>
    public static (ReadWord First, ReadWord Last)? Find(ReadPage page, string phrase, bool endsMatter)
    {
        var words = PageLayout.Of(page).Lines.SelectMany(line => line.Line.Words).Where(word => Folded(word.Text).Length > 0).ToList();
        var text = string.Concat(words.Select(word => Folded(word.Text)));
        var starts = new List<int>();
        var at = 0;
        foreach (var word in words)
        {
            starts.Add(at);
            at += Folded(word.Text).Length;
        }

        // One word misread by the phone needn't lose the place: the words nearest it are what count.
        var wanted = phrase.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).Select(Folded).Where(word => word.Length > 0).ToList();
        for (var fewer = wanted.Count; fewer > 0; fewer--)
        {
            var part = string.Concat(endsMatter ? wanted.TakeLast(fewer) : wanted.Take(fewer));
            if (part.Length < FewestLetters)
            {
                break;
            }
            var found = text.IndexOf(part, StringComparison.Ordinal);
            if (found < 0)
            {
                continue;
            }
            if (text.IndexOf(part, found + 1, StringComparison.Ordinal) >= 0)
            {
                break;
            }
            int WordAt(int letter) => starts.FindLastIndex(start => start <= letter);
            return (words[WordAt(found)], words[WordAt(found + part.Length - 1)]);
        }
        return null;
    }

    internal static string Folded(string text) => string.Concat(text.Where(char.IsLetterOrDigit)).ToLowerInvariant();
}
