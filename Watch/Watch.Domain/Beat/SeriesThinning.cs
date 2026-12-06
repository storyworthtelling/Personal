namespace Watch.Domain.Beat;

/// <summary>
/// Thins a long series to at most a limit (P14 D3): evenly through it, the first and the last always kept, the order never
/// changed. A series already short enough is handed back as it was. Pure.
/// </summary>
public static class SeriesThinning
{
    public static IReadOnlyList<T> Thin<T>(IReadOnlyList<T> points, int most)
    {
        ArgumentNullException.ThrowIfNull(points);
        if (most < 2)
        {
            throw new ArgumentOutOfRangeException(nameof(most), most, "A thinned series keeps at least its first and last points.");
        }
        if (points.Count <= most)
        {
            return points;
        }

        // The point nearest each of most even steps from the first to the last: rising, so never the same one twice.
        var kept = new List<T>(most);
        var last = points.Count - 1;
        for (var step = 0; step < most; step++)
        {
            var index = (int)Math.Round((double)step * last / (most - 1), MidpointRounding.AwayFromZero);
            kept.Add(points[index]);
        }
        return kept;
    }
}
