namespace Codex.Domain.Books;

/// <summary>
/// Where a page lies in a photo, and how its paper curves. An open book's page rises from the spine, so its lines bend and
/// the two halves of a row stand at different heights, which a reader takes for different rows. The page's own top and foot
/// bend with them, so drawing each strip of the page to one height lays it flat.
/// </summary>
/// <param name="Sideways">Whether the page's lines run up or down the photo.</param>
/// <param name="From">Where the page starts along its lines, in the photo's dots.</param>
/// <param name="Near">The edge nearer the photo's top (or left, when sideways), at even steps from start to end.</param>
/// <param name="Far">The edge across from it.</param>
/// <param name="Fold">The spine beside it, or null for a page taken alone.</param>
public sealed record PageShape(bool Sideways, double From, double To, IReadOnlyList<double> Near, IReadOnlyList<double> Far, Fold? Fold)
{
    // Room above and below, because a page number can stand close to the edge.
    private const double Spare = 0.01;

    /// <summary>Its edge as a line round it, for drawing over the picture.</summary>
    public IReadOnlyList<Spot> Outline
    {
        get
        {
            var near = Near.Select((side, i) => At(i / (Near.Count - 1.0), side));
            var far = Far.Select((side, i) => At(i / (Far.Count - 1.0), side)).Reverse();
            return [.. near, .. far];
        }
    }

    public int Width => Math.Max(1, (int)(To - From));

    public int Height => Math.Max(1, (int)LineReader.Median(Far.Zip(Near, (far, near) => far - near)));

    /// <summary>Where in the photo a dot of the flat page comes from.</summary>
    /// <param name="over">Set when the page would come out upside down, its foot being the edge nearer the photo's top.</param>
    public Spot Source(double x, double y, bool over)
    {
        var along = (x + 0.5) / Width;
        var down = (y + 0.5) / Height * (1 + 2 * Spare) - Spare;
        // Sideways, reading along the photo's height, its right side is the page's top; turned over, all of it is the other way.
        along = over ? 1 - along : along;
        down = over != Sideways ? 1 - down : down;
        var near = Between(Near, along);
        return At(along, near + down * (Between(Far, along) - near));
    }

    // The outer edge is straight; the inner follows the spine, which may lean.
    private Spot At(double along, double side)
    {
        var (from, to) = (From, To);
        if (Fold is { } fold)
        {
            (from, to) = fold.PageIsPast ? (fold.Place(side), To) : (From, fold.Place(side));
        }
        var at = from + along * (to - from);
        return Sideways ? new Spot(side, at) : new Spot(at, side);
    }

    private static double Between(IReadOnlyList<double> edge, double along)
    {
        var at = Math.Clamp(along, 0, 1) * (edge.Count - 1);
        var before = Math.Min((int)at, edge.Count - 2);
        return edge[before] + (at - before) * (edge[before + 1] - edge[before]);
    }

    /// <summary>The page cut from its photo, laid flat and turned upright.</summary>
    public GreyPhoto Flat(GreyPhoto photo, bool over)
    {
        var (width, height) = (Width, Height);
        var dots = new byte[width * height];
        Parallel.For(0, height, y =>
        {
            for (var x = 0; x < width; x++)
            {
                var from = Source(x, y, over);
                dots[y * width + x] = photo.At(from.X, from.Y);
            }
        });
        return new GreyPhoto(dots, width, height);
    }
}

/// <summary>The line of the spine across a photo, and which side of it a page is on.</summary>
/// <param name="At">Where it is halfway along itself.</param>
public readonly record struct Fold(double At, double Lean, double Halfway, bool PageIsPast)
{
    public double Place(double along) => At + Lean * (along - Halfway);
}
