namespace Codex.Domain.Books;

/// <summary>A place on a page. Down is positive, as in the photo it was measured on.</summary>
public readonly record struct Box(double Left, double Top, double Right, double Bottom)
{
    public double Width => Right - Left;

    public double Height => Bottom - Top;

    public double Middle => (Left + Right) / 2;

    public Box With(Box other) =>
        new(Math.Min(Left, other.Left), Math.Min(Top, other.Top), Math.Max(Right, other.Right), Math.Max(Bottom, other.Bottom));
}

/// <summary>One letter as the phone read it, with how sure it was from 0 to 1.</summary>
public readonly record struct ReadSymbol(string Text, Box Box, double Sure = 1);

/// <summary>
/// One word. A raised mark standing at its front or back (a verse number, a note's number) is kept apart from its text,
/// because read flat "them.1" is a different word.
/// </summary>
public sealed record ReadWord(string Text, Box Box, string Lead = "", string Trail = "", double Sure = 1);

/// <summary>A line of print and the height of its type, measured on its tall letters.</summary>
/// <param name="Foot">Where its letters stand, which the tail of a y or a p hangs below.</param>
/// <param name="CapitalFoot">How far down a big first letter beside the line reaches, or 0 when there is none.</param>
/// <param name="SizeGuessed">Set when the line has no tall letter to measure, so its size comes from its low ones.</param>
public sealed record ReadLine(IReadOnlyList<ReadWord> Words, double Size, double Foot, double CapitalFoot = 0, bool SizeGuessed = false)
{
    // A line cut out of another has its own box, not the whole line's.
    public IReadOnlyList<ReadWord> Words
    {
        get;
        init
        {
            field = value;
            Box = Round(value);
        }
    } = Words;

    public Box Box { get; private init; } = Round(Words);

    public string Text => string.Join(' ', Words.Select(word => word.Text).Where(text => text.Length > 0));

    private static Box Round(IReadOnlyList<ReadWord> words) => words.Select(word => word.Box).Aggregate((all, next) => all.With(next));
}

/// <summary>A line ruled across a page. It leans with the page, so it is kept by its two ends.</summary>
public readonly record struct PageRule(double Left, double LeftAt, double Right, double RightAt)
{
    /// <summary>How far down the page it stands at a place across.</summary>
    public double At(double across) => Right <= Left ? LeftAt : LeftAt + (RightAt - LeftAt) * (across - Left) / (Right - Left);
}

/// <summary>One page of the book as the phone read it: its lines, and where a picture, map or table stands.</summary>
public sealed record ReadPage(double Width, double Height, IReadOnlyList<ReadLine> Lines, IReadOnlyList<Box> Pictures)
{
    /// <summary>The long lines ruled across it, as between a Bible's text and its notes, from the top.</summary>
    public IReadOnlyList<PageRule> Rules { get; init; } = [];

    /// <summary>Set once somebody has looked and found nothing printed on it.</summary>
    public bool KnownBlank { get; init; }

    public ReadPage(double width, double height, IReadOnlyList<ReadLine> lines) : this(width, height, lines, [])
    {
    }
}
