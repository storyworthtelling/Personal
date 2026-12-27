namespace Codex.Domain.Books;

/// <summary>The dots of a photo that are one piece of paper.</summary>
internal sealed class PaperPatch
{
    private readonly bool[] held;

    private PaperPatch(bool[] held, int width, int height)
    {
        this.held = held;
        Width = width;
        Height = height;
        (Left, Top) = (width, height);
        for (var at = 0; at < held.Length; at++)
        {
            if (held[at])
            {
                var (x, y) = (at % width, at / width);
                (Left, Right, Top, Bottom) = (Math.Min(Left, x), Math.Max(Right, x), Math.Min(Top, y), Math.Max(Bottom, y));
                Count++;
            }
        }
        if (Count == 0)
        {
            (Left, Top) = (0, 0);
        }
    }

    public int Width { get; }
    public int Height { get; }
    public int Count { get; }
    public int Left { get; }
    public int Right { get; }
    public int Top { get; }
    public int Bottom { get; }

    public PaperPatch Where(Func<int, int, bool> keep) =>
        new(held.Select((on, at) => on && keep(at % Width, at / Width)).ToArray(), Width, Height);

    /// <summary>The biggest bright piece of a photo whose print has been painted out, or null when it is all one shade.</summary>
    public static PaperPatch? Largest(GreyPhoto plain)
    {
        var threshold = Threshold(plain);
        var seen = new bool[plain.Dots.Length];
        List<int> best = [];
        for (var start = 0; start < seen.Length; start++)
        {
            if (seen[start] || plain.Dots[start] <= threshold)
            {
                continue;
            }
            var piece = new List<int> { start };
            seen[start] = true;
            for (var i = 0; i < piece.Count; i++)
            {
                var (x, y) = (piece[i] % plain.Width, piece[i] / plain.Width);
                Reach(x - 1, y);
                Reach(x + 1, y);
                Reach(x, y - 1);
                Reach(x, y + 1);
            }
            if (piece.Count > best.Count)
            {
                best = piece;
            }

            void Reach(int x, int y)
            {
                if (x >= 0 && y >= 0 && x < plain.Width && y < plain.Height && y * plain.Width + x is var at && !seen[at] && plain.Dots[at] > threshold)
                {
                    seen[at] = true;
                    piece.Add(at);
                }
            }
        }

        if (best.Count == 0)
        {
            return null;
        }
        var held = new bool[seen.Length];
        foreach (var at in best)
        {
            held[at] = true;
        }
        return new PaperPatch(held, plain.Width, plain.Height);
    }

    /// <summary>Its two long edges, which bend with the paper, at even steps along the page's lines.</summary>
    /// <param name="sideways">Whether those lines run up and down the photo.</param>
    public (IReadOnlyList<double> Near, IReadOnlyList<double> Far) Edges(bool sideways)
    {
        var (from, to) = sideways ? (Top, Bottom) : (Left, Right);
        var ends = Enumerable.Range(from, to - from + 1).Select(place => Ends(place, sideways)).ToList();
        // A corner is rounded and a ribbon or a thumb crosses an edge, so the last few steps carry on from the ones before.
        var trim = Math.Max(1, ends.Count / 60);
        IReadOnlyList<double> Smooth(Func<(int First, int Last), int> side)
        {
            var raw = ends.Select(end => end is { } held ? side(held) : (double?)null).ToList();
            var steps = new List<double>();
            for (var i = 0; i <= EdgeSteps; i++)
            {
                var at = Math.Clamp((ends.Count - 1) * i / EdgeSteps, trim, Math.Max(trim, ends.Count - 1 - trim));
                var reach = Math.Max(1, ends.Count / EdgeSteps);
                steps.Add(LineReader.Median(Enumerable.Range(at - reach, reach * 2 + 1).Where(place => place >= 0 && place < raw.Count)
                    .Select(place => raw[place]).OfType<double>()));
            }
            return steps.Select((_, i) => steps.Skip(Math.Max(0, i - 1)).Take(i == 0 ? 2 : 3).Average()).ToList();
        }
        return (Smooth(end => end.First), Smooth(end => end.Last));
    }

    private const int EdgeSteps = 40;

    private (int First, int Last)? Ends(int at, bool across)
    {
        if (at < 0 || at >= (across ? Height : Width))
        {
            return null;
        }
        bool On(int side) => held[across ? at * Width + side : side * Width + at];
        var length = across ? Width : Height;
        var first = 0;
        while (first < length && !On(first))
        {
            first++;
        }
        if (first == length)
        {
            return null;
        }
        var last = length - 1;
        while (!On(last))
        {
            last--;
        }
        return (first, last);
    }

    // The shade that best parts the light dots from the dark (Otsu's).
    private static int Threshold(GreyPhoto photo)
    {
        var counts = new long[256];
        foreach (var dot in photo.Dots)
        {
            counts[dot]++;
        }
        double all = photo.Dots.Length, sum = 0, darkSum = 0, dark = 0;
        for (var shade = 0; shade < 256; shade++)
        {
            sum += shade * (double)counts[shade];
        }
        var best = (Shade: 255, Apart: 0.0);
        for (var shade = 0; shade < 255; shade++)
        {
            dark += counts[shade];
            darkSum += shade * (double)counts[shade];
            if (dark == 0 || dark == all)
            {
                continue;
            }
            var between = darkSum / dark - (sum - darkSum) / (all - dark);
            var apart = dark * (all - dark) * between * between;
            if (apart > best.Apart)
            {
                best = (shade, apart);
            }
        }
        return best.Shade;
    }
}
