namespace Codex.Domain.Books;

/// <summary>
/// Finds the long thin lines ruled across a page. In a study Bible the one between the text and the notes is the surest sign
/// of where each ends, since both can be set in type of nearly one size.
/// </summary>
public static class RuleFinder
{
    private const double LeastWidth = 0.55;
    private const double MostGap = 0.05;
    private const double Thickest = 0.0035;
    private const byte Ink = 200;
    private const byte Paper = 220;
    private const int Step = 3;

    /// <param name="even">The page laid flat with its light evened.</param>
    public static ReadPage With(ReadPage page, GreyPhoto even) => page with { Rules = Find(even) };

    public static IReadOnlyList<PageRule> Find(GreyPhoto even)
    {
        var thick = Math.Max(3, (int)(even.Height * Thickest));
        var clear = thick + 2;
        // Where each upright strip of the page is crossed by something thin with paper over and under it.
        var strips = new List<int>[even.Width / Step];
        Parallel.For(0, strips.Length, strip =>
        {
            var x = strip * Step;
            var found = new List<int>();
            for (var y = clear; y < even.Height - clear - thick; y++)
            {
                if (even[x, y] > Ink || even[x, y - 1] <= Ink)
                {
                    continue;
                }
                var foot = y;
                while (foot < y + thick + 1 && even[x, foot] <= Ink)
                {
                    foot++;
                }
                if (foot - y <= thick && even[x, y - clear + 1] >= Paper && even[x, foot + clear - 1] >= Paper)
                {
                    found.Add((y + foot) / 2);
                }
            }
            strips[strip] = found;
        });

        var rules = new List<PageRule>();
        var most = (int)(strips.Length * MostGap);
        for (var middle = strips.Length / 4; middle < strips.Length; middle += strips.Length / 4)
        {
            foreach (var start in strips[middle])
            {
                var left = Follow(strips, middle, start, -1, most, thick);
                var right = Follow(strips, middle, start, 1, most, thick);
                if (left.Met + right.Met < (right.Strip - left.Strip) * 0.7 || (right.Strip - left.Strip) * Step < even.Width * LeastWidth)
                {
                    continue;
                }
                var rule = new PageRule(left.Strip * Step, left.Height, right.Strip * Step, right.Height);
                if (!rules.Any(held => Math.Abs(held.At(even.Width / 2.0) - rule.At(even.Width / 2.0)) < thick * 4))
                {
                    rules.Add(rule);
                }
            }
        }
        return rules.OrderBy(rule => rule.At(even.Width / 2.0)).ToList();
    }

    // Goes along a line from strip to strip, over a short gap, as far as it lasts.
    private static (int Strip, int Height, int Met) Follow(List<int>[] strips, int from, int height, int way, int most, int thick)
    {
        var (last, at, met) = (from, (double)height, 0);
        var lean = 0.0;
        for (var strip = from + way; strip >= 0 && strip < strips.Length && Math.Abs(strip - last) <= most; strip += way)
        {
            var expected = at + lean * Math.Abs(strip - last);
            var room = 1.5 + thick * 0.5;
            var next = strips[strip].Where(y => Math.Abs(y - expected) <= room).OrderBy(y => Math.Abs(y - expected)).Cast<int?>().FirstOrDefault();
            if (next is { } here)
            {
                lean = lean * 0.95 + (here - at) / Math.Abs(strip - last) * 0.05;
                (last, at, met) = (strip, here, met + 1);
            }
        }
        return (last, (int)at, met);
    }
}
