namespace Codex.Domain.Books;

/// <summary>
/// Lays a scanned page flat by its own print. A page held in the hand bends toward the spine, its lines with it, and a reader
/// takes the two halves of a bent line for two lines. The scanner has cut the paper out already, so there is no edge to go by:
/// how far each piece of a line stands above or below the piece beside it says how the paper lies.
/// </summary>
/// <param name="first">How the lines bend.</param>
/// <param name="second">What was still bent once the first was undone.</param>
public sealed class FlatPage
{
    // Shrunk to about this many dots across, a line of the smallest print is still a line.
    private const double Across = 1000;
    private const double EvenReach = 40;

    private readonly int shrink;
    private readonly PageBend? first;
    private readonly PageBend? second;
    private readonly PageSides sides;

    private FlatPage(int width, int height, int shrink, PageBend? first, PageBend? second, PageSides sides) =>
        (Width, Height, this.shrink, this.first, this.second, this.sides) = (width, height, shrink, first, second, sides);

    public int Width { get; }

    public int Height { get; }

    /// <summary>Whether anything was bent, leaning or beside the page, so that it has to be drawn again.</summary>
    public bool Changes => first is not null || sides.Changes;

    public static FlatPage Of(GreyPhoto photo)
    {
        var shrink = Math.Max(1, (int)Math.Round(photo.Width / Across));
        var small = photo.Shrunk(shrink).Even((int)Math.Ceiling(EvenReach / shrink));
        var first = PageBend.Of(small);
        var flat = first?.Undone(small) ?? small;
        var second = first is null ? null : PageBend.Of(flat);
        flat = second?.Undone(flat) ?? flat;
        return new FlatPage(photo.Width, photo.Height, shrink, first, second, PageSides.Of(flat));
    }

    /// <summary>Where in the scan a dot of the flat page comes from, or null for one that isn't on this page.</summary>
    public Spot? Source(double x, double y)
    {
        var (across, down) = ((x + 0.5) / shrink, (y + 0.5) / shrink);
        if (sides.Source(across, down) is not { } from)
        {
            return null;
        }
        down += second?.Lift(from, down) ?? 0;
        down += first?.Lift(from, down) ?? 0;
        return new Spot(from * shrink - 0.5, down * shrink - 0.5);
    }

    /// <summary>The page laid flat, white where the scan has nothing of it.</summary>
    public GreyPhoto Flat(GreyPhoto photo)
    {
        var dots = new byte[Width * Height];
        Parallel.For(0, Height, y =>
        {
            for (var x = 0; x < Width; x++)
            {
                dots[y * Width + x] = Source(x, y) is { } from && from.X >= 0 && from.Y >= 0 && from.X <= photo.Width - 1 && from.Y <= photo.Height - 1
                    ? (byte)photo.At(from.X, from.Y) : (byte)255;
            }
        });
        return new GreyPhoto(dots, Width, Height);
    }
}
