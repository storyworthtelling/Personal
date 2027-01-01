namespace Codex.Domain.Books;

/// <summary>
/// Where a page's print starts and ends at each height, once its lines are straight: the facing page is cut off where it
/// shows beside this one, and margins that lean are stood upright.
/// </summary>
public sealed class PageSides
{
    private static readonly PageSides Whole = new(null, null, null, null);

    private readonly Side? cutLeft;
    private readonly Side? cutRight;
    private readonly Side? left;
    private readonly Side? right;

    private PageSides(Side? cutLeft, Side? cutRight, Side? left, Side? right) =>
        (this.cutLeft, this.cutRight, this.left, this.right) = (cutLeft, cutRight, left, right);

    /// <summary>A line down the page, which may lean and bow.</summary>
    private readonly record struct Side(double Start, double Lean, double Bow, double Middle)
    {
        public double At(double y) => Start + (y - Middle) * (Lean + (y - Middle) * Bow);
    }

    public bool Changes => cutLeft is not null || cutRight is not null || left is not null || right is not null;

    /// <summary>Where on the leaning page a place on the upright one comes from; null for the facing page's side.</summary>
    public double? Source(double x, double y)
    {
        var from = (left, right) switch
        {
            ({ } start, { } end) => x + (start.At(y) - start.Start) + (x - start.Start) / (end.Start - start.Start) * (end.At(y) - end.Start - start.At(y) + start.Start),
            ({ } start, null) => x + start.At(y) - start.Start,
            (null, { } end) => x + end.At(y) - end.Start,
            _ => x,
        };
        return from < cutLeft?.At(y) || from > cutRight?.At(y) ? null : from;
    }

    private const double Ink = 150;

    public static PageSides Of(GreyPhoto page)
    {
        var inked = new bool[page.Width, page.Height];
        for (var y = 0; y < page.Height; y++)
        {
            for (var x = 0; x < page.Width; x++)
            {
                inked[x, y] = page[x, y] < Ink;
            }
        }
        var cutLeft = Cut(inked, page.Width, page.Height, after: false);
        var cutRight = Cut(inked, page.Width, page.Height, after: true);
        var rows = Rows(inked, page.Width, page.Height, cutLeft, cutRight);
        var left = Edge(rows.Select(row => (row.At, row.From)).ToList(), page, outward: -1);
        var right = Edge(rows.Select(row => (row.At, row.To)).ToList(), page, outward: 1);
        return cutLeft is null && cutRight is null && left is null && right is null ? Whole : new PageSides(cutLeft, cutRight, left, right);
    }

    // The facing page runs off the scan's own edge, which this page's print never does, and white or the fold stands
    // between the two. A Bible's column of references has white outside it.
    private const double FarthestIn = 0.22;
    private const double RunsOff = 0.12;
    private const double Clear = 0.02;
    private const double LeastOutside = 0.06;
    private const int EdgeBand = 6;
    private const int LeastBand = 8;
    private const double MostFacing = 0.3;

    private static Side? Cut(bool[,] inked, int width, int height, bool after)
    {
        var (top, foot) = (height / 12, height - height / 8);
        var middle = (top + foot) / 2.0;
        var rows = Enumerable.Range(top, foot - top).Where(y => y % 3 == 0).ToList();
        int Place(int into) => after ? width - 1 - into : into;
        if (rows.Count(y => Enumerable.Range(0, EdgeBand).Any(into => inked[Place(into), y])) < rows.Count * RunsOff)
        {
            return null;
        }

        var best = (Width: 0, Into: 0, Lean: 0.0);
        for (var lean = -MostFacing; lean <= MostFacing + 0.001; lean += 0.01)
        {
            var band = 0;
            var outside = 0.0;
            for (var into = 0; into < width * FarthestIn; into++)
            {
                var crossed = rows.Count(y => (int)(Place(into) + lean * (y - middle)) is var x && x >= 0 && x < width && inked[x, y]) / (double)rows.Count;
                if (crossed < Clear && outside > LeastOutside * EdgeBand)
                {
                    band++;
                    if (band > best.Width)
                    {
                        best = (band, into, lean);
                    }
                }
                else
                {
                    band = 0;
                }
                outside += crossed;
            }
        }
        return best.Width < LeastBand ? null : new Side(Place(best.Into - best.Width / 4), best.Lean, 0, middle);
    }

    private readonly record struct Row(double At, double From, double To);

    private const int RowInk = 6;

    // Each line of print, and where it starts and ends.
    private static List<Row> Rows(bool[,] inked, int width, int height, Side? cutLeft, Side? cutRight)
    {
        var rows = new List<Row>();
        var (from, to, head) = (int.MaxValue, -1, -1);
        for (var y = 0; y < height; y++)
        {
            var (first, last, count) = (-1, -1, 0);
            var start = Math.Max(EdgeBand, (int)(cutLeft?.At(y) ?? 0));
            var end = Math.Min(width - EdgeBand, (int)(cutRight?.At(y) ?? width));
            for (var x = start; x < end; x++)
            {
                if (inked[x, y])
                {
                    (first, last, count) = (first < 0 ? x : first, x, count + 1);
                }
            }
            if (count >= RowInk)
            {
                (from, to, head) = (Math.Min(from, first), Math.Max(to, last), head < 0 ? y : head);
            }
            else if (head >= 0)
            {
                // A thumb or a picture is far taller than a line of print.
                if (y - head is >= 5 and <= 45 && to - from > width * 0.1)
                {
                    rows.Add(new Row((y + head) / 2.0, from, to));
                }
                (from, to, head) = (int.MaxValue, -1, -1);
            }
        }
        return rows;
    }

    private const int EnoughRows = 9;
    private const double Near = 7;
    private const double ShareOfRows = 0.4;
    private const double MostLean = 0.16;
    private const double LeastShift = 3;

    // The margin most lines keep to: the line down the page that the most of them touch and hardly any go past.
    private static Side? Edge(List<(double At, double Side)> points, GreyPhoto page, int outward)
    {
        if (points.Count < EnoughRows)
        {
            return null;
        }
        var middle = (points.Min(point => point.At) + points.Max(point => point.At)) / 2;
        var best = (Score: 0, Side: default(Side));
        for (var i = 0; i < points.Count; i++)
        {
            for (var j = i + 1; j < points.Count; j++)
            {
                if (points[j].At - points[i].At < page.Height * 0.15)
                {
                    continue;
                }
                var lean = (points[j].Side - points[i].Side) / (points[j].At - points[i].At);
                if (Math.Abs(lean) > MostLean)
                {
                    continue;
                }
                var side = new Side(points[i].Side + lean * (middle - points[i].At), lean, 0, middle);
                var score = points.Sum(point => (point.Side - side.At(point.At)) * outward is var past && past > Near ? -2 : past > -Near ? 2 : 0);
                if (score > best.Score)
                {
                    best = (score, side);
                }
            }
        }

        var found = best.Side;
        for (var round = 0; best.Score > 0 && round < 4; round++)
        {
            var kept = points.Where(point => Math.Abs(point.Side - found.At(point.At)) <= Near).ToList();
            if (kept.Count < EnoughRows)
            {
                return null;
            }
            found = Fitted(kept, middle, bows: kept.Count >= EnoughRows * 2);
        }
        var touching = points.Count(point => Math.Abs(point.Side - found.At(point.At)) <= Near);
        var moves = points.Max(point => Math.Abs(found.At(point.At) - found.Start));
        return best.Score <= 0 || touching < Math.Max(EnoughRows, points.Count * ShareOfRows) || moves < LeastShift ? null : found;
    }

    private static Side Fitted(List<(double At, double Side)> points, double middle, bool bows)
    {
        // By least squares: sums of the powers of the height, and of each times the side.
        var s = new double[5];
        var t = new double[3];
        foreach (var (at, side) in points)
        {
            var h = at - middle;
            (s[0], s[1], s[2], s[3], s[4]) = (s[0] + 1, s[1] + h, s[2] + h * h, s[3] + h * h * h, s[4] + h * h * h * h);
            (t[0], t[1], t[2]) = (t[0] + side, t[1] + h * side, t[2] + h * h * side);
        }
        double Of(double a, double b, double c, double d, double e, double f, double g, double h, double i) => a * (e * i - f * h) - b * (d * i - f * g) + c * (d * h - e * g);
        var whole = bows ? Of(s[0], s[1], s[2], s[1], s[2], s[3], s[2], s[3], s[4]) : 0;
        if (Math.Abs(whole) < 1)
        {
            var spread = s[0] * s[2] - s[1] * s[1];
            var lean = (s[0] * t[1] - s[1] * t[0]) / spread;
            return new Side((t[0] - lean * s[1]) / s[0], lean, 0, middle);
        }
        return new Side(Of(t[0], s[1], s[2], t[1], s[2], s[3], t[2], s[3], s[4]) / whole,
            Of(s[0], t[0], s[2], s[1], t[1], s[3], s[2], t[2], s[4]) / whole,
            Of(s[0], s[1], t[0], s[1], s[2], t[1], s[2], s[3], t[2]) / whole, middle);
    }
}
