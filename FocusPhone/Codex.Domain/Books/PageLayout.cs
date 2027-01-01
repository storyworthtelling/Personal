namespace Codex.Domain.Books;

/// <summary>A line in its place: its column's edges at that height, and the white above it.</summary>
/// <param name="Margin">Where its column's text starts at this height.</param>
/// <param name="Edge">Where its column's text ends at this height.</param>
/// <param name="Above">The step down from the line before it in the column, or 0 at the column's head.</param>
/// <param name="Column">0 for the only column or the left, 1 for the right, -1 for a line across both.</param>
public sealed record PlacedLine(ReadLine Line, double Margin, double Edge, double Above, int Column)
{
    public double Indent => Line.Box.Left - Margin;

    public double Slack => Edge - Line.Box.Right;

    public bool Centered => Indent > Line.Size && Slack > Line.Size && Math.Abs(Indent - Slack) < (Edge - Margin) * 0.1;
}

/// <summary>A page's lines in the order they are read.</summary>
/// <param name="Leading">The usual step from one line to the next.</param>
public sealed record PageLayout(IReadOnlyList<PlacedLine> Lines, double Leading)
{
    private const double WideGap = 2.2;
    private const int ColumnsBeside = 4;

    public static PageLayout Of(ReadPage page)
    {
        return InOrder(page.Lines.SelectMany(line => SplitAtGaps(line, page)), page.Width);
    }

    /// <summary>Lines already cut where their columns part, put in the order they are read.</summary>
    /// <param name="beside">How many lines must stand beside others for the page to be set in two columns.</param>
    internal static PageLayout InOrder(IEnumerable<ReadLine> cut, double width, int beside = ColumnsBeside)
    {
        var lines = cut.OrderBy(line => line.Box.Top).ToList();
        if (lines.Count == 0)
        {
            return new PageLayout([], 0);
        }

        var gutter = Gutter(lines, width, beside);
        var ordered = new List<(ReadLine Line, int Column)>();
        var band = new List<ReadLine>();
        void Close()
        {
            ordered.AddRange(band.Where(line => line.Box.Middle < gutter).Select(line => (line, 0)));
            ordered.AddRange(band.Where(line => line.Box.Middle >= gutter).Select(line => (line, 1)));
            band.Clear();
        }

        foreach (var line in lines)
        {
            if (gutter is not { } at)
            {
                ordered.Add((line, 0));
            }
            else if (Crosses(line, at))
            {
                Close();
                ordered.Add((line, -1));
            }
            else
            {
                band.Add(line);
            }
        }
        if (gutter is not null)
        {
            Close();
        }

        return Place(ordered);
    }

    /// <summary>
    /// The same page with some lines taken out and its edges measured on the rest: a running head or a note can be set
    /// wider than the text, and would make every line of the text look indented.
    /// </summary>
    public PageLayout Without(ISet<PlacedLine> gone) =>
        Place(Lines.Where(line => !gone.Contains(line)).Select(line => (line.Line, line.Column)).ToList());

    private static PageLayout Place(List<(ReadLine Line, int Column)> ordered)
    {
        var tolerance = Tolerance(ordered.Select(item => item.Line));
        var edges = ordered.GroupBy(item => item.Column).ToDictionary(
            column => column.Key,
            column => (Left: PageEdge.Fit(column.Select(item => (item.Line.Foot, item.Line.Box.Left)), tolerance, true),
                Right: PageEdge.Fit(column.Select(item => (item.Line.Foot, item.Line.Box.Right)), tolerance, false)));

        var placed = new List<PlacedLine>();
        foreach (var (line, column) in ordered)
        {
            var beside = placed.Count > 0 && placed[^1].Column == column ? placed[^1].Line : null;
            var (left, right) = edges[column];
            // A line with nothing tall in it is as big as its neighbor.
            var sized = line.SizeGuessed && beside is not null && Math.Abs(beside.Size - line.Size) < line.Size * 0.4 ? line with { Size = beside.Size } : line;
            placed.Add(new PlacedLine(sized, left.At(line.Foot), right.At(line.Foot), Math.Max(0, beside is null ? 0 : line.Foot - beside.Foot), column));
        }
        return new PageLayout(placed, LineReader.Median(placed.Where(line => line.Above > 0).Select(line => line.Above)));
    }

    private static double Tolerance(IEnumerable<ReadLine> lines) => LineReader.Median(lines.Select(line => line.Size)) * 0.2;

    // Two columns' lines at one height are sometimes read as one line with a hole in it.
    private static IEnumerable<ReadLine> SplitAtGaps(ReadLine line, ReadPage page)
    {
        var from = 0;
        for (var i = 1; i < line.Words.Count; i++)
        {
            var hole = new Box(line.Words[i - 1].Box.Right, 0, line.Words[i].Box.Left, 0);
            if (hole.Width > line.Size * WideGap && hole.Middle > page.Width * 0.35 && hole.Middle < page.Width * 0.65)
            {
                yield return line with { Words = line.Words.Skip(from).Take(i - from).ToList() };
                from = i;
            }
        }
        yield return from == 0 ? line : line with { Words = line.Words.Skip(from).ToList() };
    }

    private static bool Crosses(ReadLine line, double at) => line.Box.Left < at - line.Size && line.Box.Right > at + line.Size;

    // The white down the middle of a page set in two columns, or null when it is set in one.
    public static double? Gutter(List<ReadLine> lines, double width, int least = ColumnsBeside) =>
        GutterBetweenLines(lines, width, least) ?? GutterBetweenWords(lines, width, least);

    private const double WordsMayCross = 0.08;
    private const double ShareBeside = 0.3;

    // A poem's columns are ragged and stand close, and most of their rows may be read as one line right across both. Its
    // words still keep clear of the white between, as prose set in one column never does for long.
    private static double? GutterBetweenWords(List<ReadLine> lines, double width, int least)
    {
        var best = (From: 0.0, To: 0.0, Crossing: int.MaxValue);
        for (var share = 0.38; share <= 0.62; share += 0.005)
        {
            var at = width * share;
            var crossing = lines.Count(line => line.Words.Any(word => word.Box.Left < at && word.Box.Right > at));
            best = crossing < best.Crossing ? (at, at, crossing) : crossing == best.Crossing && at - best.To < width * 0.006 ? best with { To = at } : best;
        }
        var gutter = (best.From + best.To) / 2;
        var beside = lines.Count(line => line.Box.Left < gutter && (line.Box.Right > gutter
            || lines.Exists(other => other.Box.Left > gutter && Math.Abs(other.Foot - line.Foot) < line.Size * 0.6)));
        return beside >= Math.Max(least * 2, lines.Count * ShareBeside) && best.Crossing <= lines.Count * WordsMayCross ? gutter : null;
    }

    private static double? GutterBetweenLines(List<ReadLine> lines, double width, int least)
    {
        var best = (At: 0.0, Crossing: int.MaxValue);
        for (var share = 0.38; share <= 0.62; share += 0.01)
        {
            var at = width * share;
            var crossing = lines.Count(line => line.Box.Left < at && line.Box.Right > at);
            if (crossing < best.Crossing || (crossing == best.Crossing && Math.Abs(share - 0.5) < Math.Abs(best.At / width - 0.5)))
            {
                best = (at, crossing);
            }
        }

        var left = lines.Where(line => line.Box.Right <= best.At + line.Size).ToList();
        var right = lines.Where(line => line.Box.Left >= best.At - line.Size).ToList();
        var beside = left.Count(line => right.Any(other => Math.Abs(other.Foot - line.Foot) < line.Size));
        return beside >= least && best.Crossing <= lines.Count * 0.35 ? best.At : null;
    }
}

/// <summary>The straight edge a column's lines start or end on. It may lean, because the page was photographed by hand.</summary>
public readonly record struct PageEdge(double Start, double Lean)
{
    public double At(double height) => Start + Lean * height;

    /// <summary>Fits the edge to its outermost lines, setting aside the ones that start or end short of it.</summary>
    public static PageEdge Fit(IEnumerable<(double Height, double Side)> points, double tolerance, bool left)
    {
        var kept = points.ToList();
        var edge = Line(kept);
        for (var round = 0; round < 8; round++)
        {
            var outer = kept.Where(point => left
                ? point.Side <= edge.At(point.Height) + tolerance
                : point.Side >= edge.At(point.Height) - tolerance).ToList();
            if (outer.Count == kept.Count || outer.Count < 2)
            {
                break;
            }
            kept = outer;
            edge = Line(kept);
        }
        return edge;
    }

    private static PageEdge Line(List<(double Height, double Side)> points)
    {
        var height = points.Average(point => point.Height);
        var side = points.Average(point => point.Side);
        var spread = points.Sum(point => (point.Height - height) * (point.Height - height));
        // Fewer than four lines can't tell a leaning edge from an indented line.
        if (points.Count < 4 || spread < 1)
        {
            return new PageEdge(side, 0);
        }
        var lean = Math.Clamp(points.Sum(point => (point.Height - height) * (point.Side - side)) / spread, -0.05, 0.05);
        return new PageEdge(side - lean * height, lean);
    }
}
