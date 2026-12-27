namespace Codex.Domain.Charts;

/// <summary>How much of a score's first page stands for how it opens: down to the gap between two lines of music nearest the middle.</summary>
public static class OpeningCrop
{
    private const double About = 0.62;
    private const double Margin = 0.02;

    /// <param name="ink">Whether each row of the page has anything on it, from the top.</param>
    public static (int Top, int Bottom) Of(IReadOnlyList<bool> ink)
    {
        var first = Enumerable.Range(0, ink.Count).FirstOrDefault(row => ink[row], -1);
        if (first < 0)
        {
            return (0, ink.Count);
        }

        var last = Enumerable.Range(0, ink.Count).Last(row => ink[row]);
        var margin = (int)(ink.Count * Margin);
        var (top, bottom) = (Math.Max(0, first - margin), Math.Min(ink.Count, last + 1 + margin));
        var wanted = ink.Count * About;
        var best = bottom;
        for (var row = first; row < last;)
        {
            if (ink[row])
            {
                row++;
                continue;
            }

            var end = row;
            while (!ink[end])
            {
                end++;
            }
            var middle = (row + end) / 2;
            if (end - row >= margin && Math.Abs(middle - wanted) < Math.Abs(best - wanted))
            {
                best = middle;
            }
            row = end;
        }
        return (top, best);
    }
}
