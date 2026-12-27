namespace Codex.Domain.Books;

/// <summary>A word on its way into the text, once it is known which marks beside it are notes.</summary>
internal sealed class FlowWord(ReadWord read)
{
    public ReadWord Read { get; } = read;

    public string Text { get; set; } = read.Text;

    public string Lead { get; set; } = read.Lead;

    public string Trail { get; set; } = read.Trail;

    /// <summary>The note cited after this word.</summary>
    public string? NoteId { get; set; }

    /// <summary>Set when nobody could read it, so the page's own picture of it stands in its place.</summary>
    public bool Cut { get; set; }

    /// <summary>The verse this word begins.</summary>
    public int? Verse { get; set; }

    /// <summary>More white after it than between the line's other words, as where a tiny figure stands that nobody read.</summary>
    public bool Loose { get; init; }
}

/// <param name="Starts">Whether a new paragraph or stanza starts here.</param>
/// <param name="GoesOn">Whether it is the end of the poem's line above, which didn't fit the column.</param>
internal sealed record LineShape(BlockKind Kind, bool Starts, bool GoesOn = false);

/// <summary>A line of the main text on its way into paragraphs.</summary>
internal sealed class FlowLine(PlacedLine placed, int page, double leading)
{
    public PlacedLine Placed { get; } = placed;

    public int Page { get; } = page;

    public double Leading { get; } = leading;

    public List<FlowWord> Words { get; } = WordsOf(placed.Line);

    /// <summary>What the line is in its paragraph, where that is known already and isn't to be worked out again.</summary>
    public LineShape? Shape { get; set; }

    public string Text => string.Join(' ', Words.Select(word => word.Text));

    public double Size => Placed.Line.Size;

    private static List<FlowWord> WordsOf(ReadLine line)
    {
        double After(int at) => at + 1 < line.Words.Count ? line.Words[at + 1].Box.Left - line.Words[at].Box.Right : 0;
        var usual = LineReader.Median(Enumerable.Range(0, line.Words.Count - 1).Select(After));
        return line.Words.Select((word, i) => new FlowWord(word) { Loose = After(i) > usual + line.Size * 0.25 && After(i) < usual + line.Size * 1.5 }).ToList();
    }

    /// <summary>Whether the next line's first word would have fitted at the end of this one, so the line was ended on purpose.</summary>
    public bool EndsEarlyBefore(FlowLine next) =>
        Placed.Slack > next.Placed.Line.Words[0].Box.Width + Size * (next.Placed.Line.Words[0].Lead.Length > 0 ? 1.4 : 0.6);
}
