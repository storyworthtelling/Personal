namespace Codex.Domain.Books;

/// <summary>
/// How the lines of a page bend, as a smooth surface: how far each place on it has risen or sunk from where it would lie if
/// the paper were flat, measured from the middle of its own line.
/// </summary>
public sealed class PageBend
{
    // The surface is a row of curves across the page, each of which changes evenly from its head to its foot.
    private const int Curves = 9;
    private const int Ways = 3;
    private const int Terms = Curves * Ways;
    private const double Middle = 0.5;

    // The page is looked at in strips this wide, and each strip set against the next a window of several lines at a time.
    private const int Strip = 20;
    private const int HalfWindow = 70;
    private const int MostStep = 16;
    private const double Alike = 0.45;
    private const double LeastInk = 20;
    private const double Dark = 200;
    private const double MostInk = 110;
    private const int EnoughLooks = 60;

    // A look this far from what the rest say is the next line taken for this one, or no print at all.
    private const double Strays = 7;
    private const double Doubtful = 1.5;
    private const int Rounds = 6;
    private const double Stiff = 0.02;

    private readonly double[] heights;
    private readonly int width;
    private readonly int height;

    private PageBend(double[] heights, int width, int height) => (this.heights, this.width, this.height) = (heights, width, height);

    private readonly record struct Look(double From, double To, double At, double Step, double Sure);

    /// <returns>Null for a page with too little print to go by, such as a cover or a picture.</returns>
    /// <param name="page">A page with its light evened, about a thousand dots across.</param>
    public static PageBend? Of(GreyPhoto page)
    {
        var looks = Looks(page);
        if (looks.Count < EnoughLooks)
        {
            return null;
        }

        PageBend? bend = null;
        for (var round = 0; round < Rounds; round++)
        {
            bend = Fitted(looks, bend, page.Width, page.Height);
        }
        return bend;
    }

    /// <summary>How far below its flat place the print that belongs here stands.</summary>
    public double Lift(double x, double y)
    {
        var (across, down) = (Math.Clamp(x / width, 0, 1), 2 * Math.Clamp(y / height, 0, 1) - 1);
        var lift = 0.0;
        for (var i = 0; i < Curves; i++)
        {
            lift += (Curve(i, across) - Curve(i, Middle)) * (heights[i * Ways] + down * (heights[i * Ways + 1] + down * heights[i * Ways + 2]));
        }
        return lift;
    }

    public GreyPhoto Undone(GreyPhoto page)
    {
        var dots = new byte[page.Dots.Length];
        Parallel.For(0, page.Height, y =>
        {
            for (var x = 0; x < page.Width; x++)
            {
                var from = y + Lift(x + 0.5, y + 0.5);
                dots[y * page.Width + x] = from >= 0 && from <= page.Height - 1 ? (byte)page.At(x, from) : (byte)255;
            }
        });
        return new GreyPhoto(dots, page.Width, page.Height);
    }

    // How far the print steps up or down between each strip and the next, all over the page.
    private static List<Look> Looks(GreyPhoto page)
    {
        var strips = Enumerable.Range(0, page.Width / Strip).Select(strip => Enumerable.Range(0, page.Height)
            .Select(y => Math.Min(MostInk, Enumerable.Range(strip * Strip, Strip).Sum(x => Math.Max(0, Dark - page[x, y])) / Strip)).ToArray()).ToArray();
        var looks = new List<Look>();
        Span<double> alike = stackalloc double[2 * MostStep + 1];
        for (var strip = 0; strip + 1 < strips.Length; strip++)
        {
            for (var y = HalfWindow + MostStep; y < page.Height - HalfWindow - MostStep; y += HalfWindow / 2)
            {
                var best = 0;
                for (var i = 0; i < alike.Length; i++)
                {
                    alike[i] = Likeness(strips[strip], strips[strip + 1], y, i - MostStep);
                    best = alike[i] > alike[best] ? i : best;
                }
                if (alike[best] < Alike || best == 0 || best == alike.Length - 1)
                {
                    continue;
                }
                var (before, at, after) = (alike[best - 1], alike[best], alike[best + 1]);
                var between = (before - after) / (2 * (before - 2 * at + after));
                looks.Add(new Look((strip + 0.5) * Strip, (strip + 1.5) * Strip, y, best - MostStep + between, at * at));
            }
        }
        return looks;
    }

    private static double Likeness(double[] one, double[] next, int y, int step)
    {
        var (up, down) = (step >> 1, step - (step >> 1));
        double a = 0, b = 0, ab = 0, aa = 0, bb = 0;
        for (var i = -HalfWindow; i <= HalfWindow; i++)
        {
            var (p, q) = (one[y + i - up], next[y + i + down]);
            a += p;
            b += q;
            ab += p * q;
            aa += p * p;
            bb += q * q;
        }
        const int count = 2 * HalfWindow + 1;
        var spread = (aa - a * a / count) * (bb - b * b / count);
        return spread <= LeastInk * count * LeastInk * count ? 0 : (ab - a * b / count) / Math.Sqrt(spread);
    }

    private static PageBend Fitted(List<Look> looks, PageBend? before, int width, int height)
    {
        var sums = new double[Terms, Terms];
        var wanted = new double[Terms];
        var terms = new double[Terms];
        foreach (var look in looks)
        {
            // The surface is laid out over the flat page, and the look was taken on the bent one.
            var flat = look.At;
            for (var i = 0; before is not null && i < 4; i++)
            {
                flat = look.At - before.Lift((look.From + look.To) / 2, flat);
            }
            var down = 2 * Math.Clamp(flat / height, 0, 1) - 1;
            for (var i = 0; i < Curves; i++)
            {
                var step = Curve(i, look.To / width) - Curve(i, look.From / width);
                (terms[i * Ways], terms[i * Ways + 1], terms[i * Ways + 2]) = (step, step * down, step * down * down);
            }

            var sure = look.Sure;
            if (before is not null)
            {
                var off = look.Step;
                for (var i = 0; i < Terms; i++)
                {
                    off -= terms[i] * before.heights[i];
                }
                sure = Math.Abs(off) > Strays ? 0 : sure / (1 + off * off / (Doubtful * Doubtful));
            }
            for (var i = 0; i < Terms; i++)
            {
                if (terms[i] == 0)
                {
                    continue;
                }
                wanted[i] += sure * terms[i] * look.Step;
                for (var j = 0; j < Terms; j++)
                {
                    sums[i, j] += sure * terms[i] * terms[j];
                }
            }
        }

        // Where nothing was seen it carries on as it was going, rather than flying off.
        for (var i = 0; i < Terms; i++)
        {
            sums[i, i] += 0.001;
        }
        for (var i = 0; i + 2 * Ways < Terms; i++)
        {
            var stiff = Stiff * (i % Ways + 1);
            (int At, double By)[] bend = [(i, 1), (i + Ways, -2), (i + 2 * Ways, 1)];
            foreach (var one in bend)
            {
                foreach (var other in bend)
                {
                    sums[one.At, other.At] += stiff * one.By * other.By;
                }
            }
        }
        return new PageBend(Solved(sums, wanted), width, height);
    }

    // One of a row of overlapping humps (cubic B-splines) whose sum can take any smooth shape across the page.
    private static double Curve(int i, double across)
    {
        var at = across * (Curves - 3) - i + 3;
        return at switch
        {
            <= 0 or >= 4 => 0,
            < 1 => at * at * at / 6,
            < 2 => (((-3 * at + 12) * at - 12) * at + 4) / 6,
            < 3 => (((3 * at - 24) * at + 60) * at - 44) / 6,
            _ => (4 - at) * (4 - at) * (4 - at) / 6,
        };
    }

    private static double[] Solved(double[,] sums, double[] wanted)
    {
        var count = wanted.Length;
        for (var i = 0; i < count; i++)
        {
            var pivot = Enumerable.Range(i, count - i).MaxBy(row => Math.Abs(sums[row, i]));
            for (var k = 0; pivot != i && k < count; k++)
            {
                (sums[i, k], sums[pivot, k]) = (sums[pivot, k], sums[i, k]);
            }
            (wanted[i], wanted[pivot]) = (wanted[pivot], wanted[i]);
            for (var row = i + 1; row < count; row++)
            {
                var share = sums[row, i] / sums[i, i];
                for (var k = i; k < count; k++)
                {
                    sums[row, k] -= share * sums[i, k];
                }
                wanted[row] -= share * wanted[i];
            }
        }
        for (var i = count - 1; i >= 0; i--)
        {
            for (var k = i + 1; k < count; k++)
            {
                wanted[i] -= sums[i, k] * wanted[k];
            }
            wanted[i] /= sums[i, i];
        }
        return wanted;
    }
}
