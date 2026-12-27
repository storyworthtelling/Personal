namespace Codex.Domain.Books;

/// <summary>A page's photo in greys, one byte a dot, 0 for black.</summary>
public sealed record GreyPhoto(byte[] Dots, int Width, int Height)
{
    public byte this[int x, int y] => Dots[y * Width + x];
}

/// <summary>What the ink beside a word shows, whatever the reader made of it.</summary>
/// <param name="Marks">Where raised marks stand.</param>
/// <param name="Quoted">Whether a quotation mark hangs there.</param>
/// <param name="Stopped">Whether a stem stands over a dot, as in ! and ?.</param>
internal sealed record BesideWord(IReadOnlyList<Box> Marks, bool Quoted, bool Stopped)
{
    /// <summary>
    /// The same, given what the reader read there: where it saw a double quotation mark, whatever hangs as high as one is
    /// its strokes, since some faces cut them as big as a raised figure.
    /// </summary>
    /// <param name="hangs">How low a quotation mark can hang; 11 is often read as one, but figures stand lower.</param>
    public BesideWord Reading(IEnumerable<ReadSymbol> symbols, double hangs) =>
        Marks.Any(mark => mark.Bottom < hangs) && symbols.Any(symbol => symbol.Text[0] is '“' or '”' or '"')
            ? this with { Marks = Marks.Where(mark => mark.Bottom >= hangs).ToList(), Quoted = true }
            : this;
}

/// <summary>
/// Looks at the photo itself for raised marks. A note's number is the smallest print on the page: about a third come back
/// from the reader as nothing at all, and most of the rest as a star or a quotation mark. But the ink is there, a small
/// blot hanging clear of the line. What it says matters little, because the notes themselves are numbered.
/// </summary>
internal static class RaisedInk
{
    private const double Highest = 1.3;
    private const double Clear = 0.18;
    private const double ShortestMark = 0.36;
    private const double TallestMark = 0.85;
    private const double ShortestQuote = 0.15;
    private const double NarrowestMark = 0.12;

    // Some faces cut a quotation mark nearly as tall as a raised figure, but it hangs from the top of the line and ends higher.
    private const double QuoteEnds = 0.52;
    private const double TallerThanAnyQuote = 0.5;

    // This share of the dots, lightest last, tells the paper; the thin strokes of a tiny figure are grey, not black.
    private const double PaperShare = 0.75;
    private const double InkShare = 0.33;

    public static BesideWord Look(GreyPhoto photo, double left, double right, double foot, double size)
    {
        var (x0, x1) = ((int)Math.Max(0, Math.Ceiling(left)), (int)Math.Min(photo.Width - 1, Math.Floor(right)));
        var (y0, y1) = ((int)Math.Max(0, foot - size * Highest), (int)Math.Min(photo.Height - 1, foot + size * 0.1));
        if (x1 - x0 < size * NarrowestMark || y1 <= y0)
        {
            return new BesideWord([], false, false);
        }

        // The ink is measured a letter further each way, so white paper alone isn't searched for the darkest of its grain.
        var (from, to) = ((int)Math.Max(0, x0 - size), (int)Math.Min(photo.Width - 1, x1 + size));
        var shades = new List<byte>((to - from + 1) * (y1 - y0 + 1));
        for (var y = y0; y <= y1; y++)
        {
            for (var x = from; x <= to; x++)
            {
                shades.Add(photo[x, y]);
            }
        }
        shades.Sort();
        var white = shades[(int)(shades.Count * PaperShare)];
        var black = shades[shades.Count / 100];
        var ink = white - (white - black) * InkShare;

        var blots = Blots(photo, x0, x1, y0, y1, ink).Where(box => box.Left > x0 && box.Right < x1).ToList();
        bool OverADot(Box box) => blots.Any(dot => dot.Top > box.Bottom && dot.Height < size * 0.3 && dot.Left < box.Right && dot.Right > box.Left);
        var hanging = blots.Where(box => box.Bottom < foot - size * Clear && box.Width > size * 0.05).ToList();
        bool IsMark(Box box) => box.Height >= size * ShortestMark && box.Height <= size * TallestMark && box.Width >= size * NarrowestMark
            && (box.Bottom > foot - size * QuoteEnds || box.Height > size * TallerThanAnyQuote);
        var tall = hanging.Where(IsMark).ToList();
        return new BesideWord(
            Together(tall.Where(box => !OverADot(box)).OrderBy(box => box.Left), size * 0.3),
            hanging.Any(box => box.Height >= size * ShortestQuote && !IsMark(box)),
            blots.Any(box => box.Height > size * ShortestMark && OverADot(box)));
    }

    // 11 is one mark of two figures, not a mark for the word before and another for the word after.
    private static List<Box> Together(IEnumerable<Box> marks, double gap)
    {
        var joined = new List<Box>();
        foreach (var mark in marks)
        {
            if (joined.Count > 0 && mark.Left - joined[^1].Right < gap)
            {
                joined[^1] = joined[^1].With(mark);
            }
            else
            {
                joined.Add(mark);
            }
        }
        return joined;
    }

    private static List<Box> Blots(GreyPhoto photo, int x0, int x1, int y0, int y1, double ink)
    {
        var found = new List<Box>();
        var width = x1 - x0 + 1;
        var seen = new bool[width * (y1 - y0 + 1)];
        var open = new Stack<(int X, int Y)>();
        for (var y = y0; y <= y1; y++)
        {
            for (var x = x0; x <= x1; x++)
            {
                if (seen[(y - y0) * width + x - x0] || photo[x, y] > ink)
                {
                    continue;
                }
                var (left, top, right, bottom) = (x, y, x, y);
                open.Push((x, y));
                seen[(y - y0) * width + x - x0] = true;
                while (open.TryPop(out var at))
                {
                    (left, top, right, bottom) = (Math.Min(left, at.X), Math.Min(top, at.Y), Math.Max(right, at.X), Math.Max(bottom, at.Y));
                    for (var ny = Math.Max(y0, at.Y - 1); ny <= Math.Min(y1, at.Y + 1); ny++)
                    {
                        for (var nx = Math.Max(x0, at.X - 1); nx <= Math.Min(x1, at.X + 1); nx++)
                        {
                            var place = (ny - y0) * width + nx - x0;
                            if (!seen[place] && photo[nx, ny] <= ink)
                            {
                                seen[place] = true;
                                open.Push((nx, ny));
                            }
                        }
                    }
                }
                found.Add(new Box(left, top, right + 1, bottom + 1));
            }
        }
        return found;
    }
}
