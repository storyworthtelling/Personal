namespace Codex.Domain.Books;

/// <summary>Whether a page's print is big and sharp enough to read.</summary>
public static class Print
{
    // A tall letter shorter than this many dots is more often misread than read. Reasoned, not measured.
    private const double SmallestReadable = 18;
    private const int EnoughWords = 20;

    /// <summary>Whether the phone should come closer: the page has print, and its letters are too few dots tall.</summary>
    public static bool TooSmall(ReadPage page) =>
        page.Lines.Sum(line => line.Words.Count) >= EnoughWords && LineReader.Median(page.Lines.Select(line => line.Size)) < SmallestReadable;

    /// <summary>
    /// How steeply the print's edges go from paper to ink, from 0 to about 1. It is measured over a distance that goes with
    /// the letters' size and against the page's own black and white, so small print in poor light isn't called blurred.
    /// </summary>
    /// <returns>0 for a page with too little print to judge.</returns>
    public static double Crisp(GreyPhoto photo, ReadPage page)
    {
        if (page.Lines.Sum(line => line.Words.Count) < EnoughWords)
        {
            return 0;
        }

        var reach = Math.Max(1, (int)Math.Round(LineReader.Median(page.Lines.Select(line => line.Size)) / 14));
        var steps = new List<double>();
        foreach (var line in page.Lines)
        {
            var (left, right) = (Math.Max(0, (int)line.Box.Left), Math.Min(photo.Width - reach, (int)line.Box.Right));
            var (top, bottom) = (Math.Max(0, (int)line.Box.Top), Math.Min(photo.Height, (int)line.Box.Bottom));
            var counts = new int[256];
            var changes = new int[256];
            var dots = 0;
            for (var y = top; y < bottom; y++)
            {
                for (var x = left; x < right; x++)
                {
                    counts[photo[x, y]]++;
                    changes[Math.Abs(photo[x + reach, y] - photo[x, y])]++;
                    dots++;
                }
            }
            if (dots == 0)
            {
                continue;
            }
            var contrast = At(counts, dots, 0.9) - At(counts, dots, 0.03);
            if (contrast > 20)
            {
                steps.Add(At(changes, dots, 0.96) / (double)contrast);
            }
        }
        return LineReader.Median(steps);
    }

    private static int At(int[] counts, int total, double share)
    {
        var sum = 0;
        for (var i = 0; i < counts.Length; i++)
        {
            sum += counts[i];
            if (sum >= total * share)
            {
                return i;
            }
        }
        return counts.Length - 1;
    }
}
