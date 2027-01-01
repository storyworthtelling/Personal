namespace Codex.Domain.Books;

/// <summary>A page's photo in greys, one byte a dot, 0 for black.</summary>
public sealed record GreyPhoto(byte[] Dots, int Width, int Height)
{
    public byte this[int x, int y] => Dots[y * Width + x];

    /// <summary>A camera's frame of light and dark, whose rows may be padded, shrunk and turned as the screen shows it.</summary>
    /// <param name="turn">How far to turn it clockwise: 0, 90, 180 or 270.</param>
    public static GreyPhoto FromFrame(byte[] light, int width, int height, int rowLength, int shrink, int turn)
    {
        var dots = new byte[width * height];
        for (var y = 0; y < height; y++)
        {
            Array.Copy(light, y * rowLength, dots, y * width, width);
        }
        return new GreyPhoto(dots, width, height).Shrunk(shrink).Turned(turn);
    }

    /// <summary>The same photo turned clockwise by 0, 90, 180 or 270.</summary>
    public GreyPhoto Turned(int degrees)
    {
        if (degrees % 360 == 0)
        {
            return this;
        }
        var across = degrees % 180 != 0;
        var (width, height) = across ? (Height, Width) : (Width, Height);
        var dots = new byte[Dots.Length];
        for (var y = 0; y < height; y++)
        {
            for (var x = 0; x < width; x++)
            {
                dots[y * width + x] = degrees switch
                {
                    90 => this[y, Height - 1 - x],
                    180 => this[Width - 1 - x, Height - 1 - y],
                    _ => this[Width - 1 - y, x],
                };
            }
        }
        return new GreyPhoto(dots, width, height);
    }

    /// <summary>The shade at a place between dots; past an edge, the edge's own.</summary>
    public byte At(double x, double y)
    {
        var (left, top) = (Math.Clamp(x, 0, Width - 1.001), Math.Clamp(y, 0, Height - 1.001));
        var (column, row) = ((int)left, (int)top);
        var (over, down) = (left - column, top - row);
        var at = row * Width + column;
        return (byte)((Dots[at] * (1 - over) + Dots[at + 1] * over) * (1 - down) + (Dots[at + Width] * (1 - over) + Dots[at + Width + 1] * over) * down + 0.5);
    }

    /// <summary>
    /// The same page as if evenly lit on white paper: each dot against the paper round it, so the shadow by the spine and a
    /// tinted panel are gone, and print showing faintly through from the other side fades out.
    /// </summary>
    /// <param name="reach">How far round a dot to look for paper: more than a letter's height.</param>
    public GreyPhoto Even(int reach)
    {
        var shrink = Math.Max(1, reach / 6);
        var small = Shrunk(shrink);
        var paper = small.Reach(Math.Max(1, reach / shrink), lightest: true).Reach(Math.Max(1, reach / shrink), lightest: false);
        var dots = new byte[Dots.Length];
        Parallel.For(0, Height, y =>
        {
            for (var x = 0; x < Width; x++)
            {
                var share = this[x, y] / Math.Max(1.0, paper.At((x + 0.5) / shrink - 0.5, (y + 0.5) / shrink - 0.5));
                dots[y * Width + x] = (byte)(255 * Math.Clamp((share - Black) / (White - Black), 0, 1));
            }
        });
        return new GreyPhoto(dots, Width, Height);
    }

    // Ink is under a third as light as its paper; the back of the page, showing through, is hardly darker than it.
    private const double Black = 0.25;
    private const double White = 0.88;

    /// <summary>The same photo with each square of dots this wide made one, at their average.</summary>
    public GreyPhoto Shrunk(int by)
    {
        if (by <= 1)
        {
            return this;
        }
        var (width, height) = (Width / by, Height / by);
        var dots = new byte[width * height];
        for (var y = 0; y < height; y++)
        {
            for (var x = 0; x < width; x++)
            {
                var sum = 0;
                for (var down = 0; down < by; down++)
                {
                    for (var over = 0; over < by; over++)
                    {
                        sum += this[x * by + over, y * by + down];
                    }
                }
                dots[y * width + x] = (byte)(sum / (by * by));
            }
        }
        return new GreyPhoto(dots, width, height);
    }

    /// <summary>
    /// Each dot as the lightest (or darkest) of those within reach. The lightest paints print out of a page; the darkest,
    /// done after, puts the page's edge back where it was.
    /// </summary>
    public GreyPhoto Reach(int reach, bool lightest)
    {
        byte Best(byte a, byte b) => lightest ? Math.Max(a, b) : Math.Min(a, b);
        var across = new byte[Dots.Length];
        for (var y = 0; y < Height; y++)
        {
            for (var x = 0; x < Width; x++)
            {
                var best = this[x, y];
                for (var at = Math.Max(0, x - reach); at <= Math.Min(Width - 1, x + reach); at++)
                {
                    best = Best(best, this[at, y]);
                }
                across[y * Width + x] = best;
            }
        }
        var both = new byte[Dots.Length];
        for (var y = 0; y < Height; y++)
        {
            for (var x = 0; x < Width; x++)
            {
                var best = across[y * Width + x];
                for (var at = Math.Max(0, y - reach); at <= Math.Min(Height - 1, y + reach); at++)
                {
                    best = Best(best, across[at * Width + x]);
                }
                both[y * Width + x] = best;
            }
        }
        return new GreyPhoto(both, Width, Height);
    }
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
    private const double Crack = 0.12;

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
        var hanging = Mended(blots.Where(box => box.Bottom < foot - size * Clear), size * Crack).Where(box => box.Width > size * 0.05).ToList();
        bool IsMark(Box box) => box.Height >= size * ShortestMark && box.Height <= size * TallestMark && box.Width >= size * NarrowestMark
            && (box.Bottom > foot - size * QuoteEnds || box.Height > size * TallerThanAnyQuote);
        var tall = hanging.Where(IsMark).ToList();
        return new BesideWord(
            Together(tall.Where(box => !OverADot(box)).OrderBy(box => box.Left), size * 0.3),
            hanging.Any(box => box.Height >= size * ShortestQuote && !IsMark(box)),
            blots.Any(box => box.Height > size * ShortestMark && OverADot(box)));
    }

    // A tiny figure's thinnest strokes can be lost, which leaves it in pieces one over the other.
    private static List<Box> Mended(IEnumerable<Box> blots, double gap)
    {
        var whole = new List<Box>();
        foreach (var blot in blots.OrderBy(box => box.Top))
        {
            var piece = blot;
            while (whole.FindIndex(box => box.Left < piece.Right && box.Right > piece.Left && piece.Top - box.Bottom < gap && box.Top - piece.Bottom < gap) is >= 0 and var over)
            {
                piece = piece.With(whole[over]);
                whole.RemoveAt(over);
            }
            whole.Add(piece);
        }
        return whole;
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
