namespace Folio.Domain.Revising;

/// <summary>
/// The marked paragraph and a few lines either side of it (the Folio card, board 5): only the paragraph is
/// open for typing, and the lines around it are there to read it by.
///
/// <para>A paragraph is a line of the text. <see cref="Start"/> and <see cref="End"/> are the marked lines' own
/// span, ending before their last line break, so putting edited words back (<see cref="With"/>) leaves every
/// other line as it was.</para>
/// </summary>
public sealed record PassageWindow(int Start, int End, string Passage, IReadOnlyList<string> Before, IReadOnlyList<string> After)
{
    /// <summary>How many lines with words in them are shown on each side.</summary>
    public const int ContextLines = 2;

    public static PassageWindow Around(string text, int start, int end)
    {
        ArgumentNullException.ThrowIfNull(text);
        start = Math.Clamp(start, 0, text.Length);
        end = Math.Clamp(end, start, text.Length);

        var from = start == 0 ? 0 : text.LastIndexOf('\n', start - 1) + 1;
        var last = Math.Max(start, end - 1);
        var to = last >= text.Length ? text.Length : text.IndexOf('\n', last) is var newline and >= 0 ? newline : text.Length;
        if (to < from)
            to = from;

        var before = Lines(text[..from]).Reverse().Take(ContextLines).Reverse().ToList();
        var after = Lines(to < text.Length ? text[(to + 1)..] : string.Empty).Take(ContextLines).ToList();
        return new PassageWindow(from, to, text[from..to], before, after);
    }

    /// <summary>The whole text with the marked paragraph replaced by <paramref name="passage"/>.</summary>
    public string With(string text, string passage) => string.Concat(text.AsSpan(0, Start), passage, text.AsSpan(End));

    private static IEnumerable<string> Lines(string text) =>
        text.Split('\n').Select(line => line.TrimEnd('\r')).Where(line => !string.IsNullOrWhiteSpace(line));
}
