namespace Codex.Domain.Books;

/// <summary>Words of a page set out to be put right by hand, each still tied to where it stands.</summary>
public sealed record Passage(IReadOnlyList<ReadWord> Words)
{
    /// <summary>The words as they are shown.</summary>
    public string Text { get; } = string.Join(' ', Words.Select(word => word.Text));

    /// <summary>The line a word stands on, with the lines either side of it.</summary>
    public static Passage Around(ReadPage page, Box word)
    {
        var lines = PageLayout.Of(page).Lines;
        var at = lines.ToList().FindIndex(line => line.Line.Words.Any(held => PageFixes.Same(held.Box, word)));
        return at < 0 ? new Passage([]) : new Passage(lines.Where((line, i) => Math.Abs(i - at) <= 1 && line.Column == lines[at].Column).SelectMany(line => line.Line.Words).ToList());
    }

    /// <summary>Everything the phone read on the page.</summary>
    public static Passage Of(ReadPage page) => new(PageLayout.Of(page).Lines.SelectMany(line => line.Line.Words).ToList());

    /// <summary>Where a word stands in <see cref="Text"/>, or null when it isn't here.</summary>
    public (int Start, int Length)? SpanOf(Box word)
    {
        var start = 0;
        foreach (var held in Words)
        {
            if (PageFixes.Same(held.Box, word))
            {
                return (start, held.Text.Length);
            }
            start += held.Text.Length + 1;
        }
        return null;
    }

    /// <summary>The word at a letter of <see cref="Text"/>, or null past its end.</summary>
    public ReadWord? At(int letter)
    {
        var start = 0;
        foreach (var held in Words)
        {
            if (letter >= start && letter <= start + held.Text.Length)
            {
                return held;
            }
            start += held.Text.Length + 1;
        }
        return null;
    }

    /// <summary>What the owner's version of the words puts right. The word in question is settled even when it was left alone.</summary>
    public IReadOnlyList<PageFix> Corrected(string page, Box doubted, string text)
    {
        var said = text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        var now = Words.Select(word => word.Text).ToArray();
        if (Words.Count == 0)
        {
            return [];
        }

        // The longest run of words both have in common; whatever stands between two of them was changed.
        var shared = new int[Words.Count + 1, said.Length + 1];
        for (var i = Words.Count - 1; i >= 0; i--)
        {
            for (var j = said.Length - 1; j >= 0; j--)
            {
                shared[i, j] = Words[i].Text == said[j] ? shared[i + 1, j + 1] + 1 : Math.Max(shared[i + 1, j], shared[i, j + 1]);
            }
        }
        for (int i = 0, j = 0; i < Words.Count || j < said.Length;)
        {
            if (i < Words.Count && j < said.Length && Words[i].Text == said[j])
            {
                (i, j) = (i + 1, j + 1);
                continue;
            }
            var (from, first) = (i, j);
            while ((i < Words.Count || j < said.Length) && !(i < Words.Count && j < said.Length && Words[i].Text == said[j]))
            {
                if (j >= said.Length || (i < Words.Count && shared[i + 1, j] >= shared[i, j + 1]))
                {
                    i++;
                }
                else
                {
                    j++;
                }
            }
            var typed = said[first..j];
            if (from == i)
            {
                // Words put in where there were none go with the one before, or the one after at the very start.
                var beside = from > 0 ? from - 1 : 0;
                now[beside] = from > 0 ? $"{now[beside]} {string.Join(' ', typed)}" : $"{string.Join(' ', typed)} {now[beside]}";
                continue;
            }
            for (var k = from; k < i; k++)
            {
                // One word for one word where they pair off, and what is over with the last.
                var part = k - from >= typed.Length ? [] : k == i - 1 ? typed[(k - from)..] : typed[(k - from)..(k - from + 1)];
                now[k] = string.Join(' ', part);
            }
        }
        return Words.Select((word, i) => (Word: word, Now: now[i])).Where(word => word.Now != word.Word.Text || PageFixes.Same(word.Word.Box, doubted))
            .Select(word => new PageFix(page, FixKind.Word, word.Word.Box, word.Now)).ToList();
    }
}
