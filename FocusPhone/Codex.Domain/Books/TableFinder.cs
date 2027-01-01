namespace Codex.Domain.Books;

/// <summary>
/// Finds the tables on a page, which are kept as pictures: read as text, a table's columns run into each other, and an epub's
/// page is often too narrow to set one out again.
/// </summary>
public static class TableFinder
{
    private const double Hole = 1.8;
    private const double SameRow = 0.6;
    private const int Columns = 3;
    private const int EnoughRows = 5;

    // A row with a place left empty has a cell fewer.
    private const int MostBetween = 3;
    private const double Lined = 1.2;
    private const double ShareLined = 0.6;


    // Text set in columns fills them from side to side; the cells of a table are mostly white.
    private const double MostFilled = 0.72;

    private sealed record Row(Box Box, IReadOnlyList<double> Cells, double Size, double Inked);

    /// <summary>The page with its tables among its pictures, and their words left to them.</summary>
    public static ReadPage With(ReadPage page)
    {
        // A Bible's two columns and its references stand in three columns too.
        var top = page.Lines.Count == 0 ? 0 : page.Lines.Min(line => line.Foot);
        if (page.Lines.Where(line => line.Foot <= top + page.Height * 0.03).Any(line => BibleHead.Read(line.Text)?.Verse is not null))
        {
            return page;
        }
        var tables = Find(page);
        bool Inside(ReadLine line) => tables.Any(table => line.Box.Middle > table.Left && line.Box.Middle < table.Right && line.Foot > table.Top && line.Box.Top < table.Bottom);
        return tables.Count == 0 ? page : page with
        {
            Pictures = [.. page.Pictures.Concat(tables).OrderBy(box => box.Top)],
            Lines = page.Lines.Where(line => !Inside(line)).ToList(),
        };
    }

    public static IReadOnlyList<Box> Find(ReadPage page)
    {
        var rows = Rows(page);
        var found = new List<Box>();
        for (var from = 0; from < rows.Count; from++)
        {
            if (rows[from].Cells.Count < Columns)
            {
                continue;
            }
            var (to, between) = (from, 0);
            for (var at = from + 1; at < rows.Count && between <= MostBetween && rows[at].Cells.Count > 1; at++)
            {
                (to, between) = rows[at].Cells.Count >= Columns ? (at, 0) : (to, between + 1);
            }
            var table = rows.Skip(from).Take(to - from + 1).ToList();
            if (table.Count(row => row.Cells.Count >= Columns) >= EnoughRows && Aligned(table)
                && table.Sum(row => row.Inked) < table.Sum(row => row.Box.Width) * MostFilled)
            {
                var room = table[0].Size * 0.6;
                // Its last rows may have fewer cells than the rest.
                var box = table.Select(row => row.Box).Aggregate((all, next) => all.With(next));
                found.Add(new Box(Math.Max(0, box.Left - room), Math.Max(0, box.Top - room), Math.Min(page.Width, box.Right + room), Math.Min(page.Height, box.Bottom + room)));
            }
            from = to;
        }
        return found;
    }

    // Words on one level, in cells wherever the white between two of them is wider than any space in a line of text.
    private static List<Row> Rows(ReadPage page)
    {
        var rows = new List<List<ReadLine>>();
        foreach (var line in page.Lines.OrderBy(line => line.Foot))
        {
            if (rows.Count > 0 && line.Foot - rows[^1].Average(other => other.Foot) < line.Size * SameRow)
            {
                rows[^1].Add(line);
            }
            else
            {
                rows.Add([line]);
            }
        }
        return rows.Select(row =>
        {
            var size = LineReader.Median(row.Select(line => line.Size));
            var words = row.SelectMany(line => line.Words).OrderBy(word => word.Box.Left).ToList();
            var cells = new List<double>();
            var end = double.MinValue;
            foreach (var word in words)
            {
                if (word.Box.Left - end > size * Hole)
                {
                    cells.Add(word.Box.Left);
                }
                end = Math.Max(end, word.Box.Right);
            }
            return new Row(words.Select(word => word.Box).Aggregate((all, next) => all.With(next)), cells, size, words.Sum(word => word.Box.Width));
        }).ToList();
    }

    private static bool Aligned(List<Row> table)
    {
        var size = LineReader.Median(table.Select(row => row.Size));
        var starts = table.SelectMany(row => row.Cells).Order().ToList();
        var (columns, past) = (0, double.MinValue);
        foreach (var start in starts.Where(start => start > past))
        {
            if (table.Count(row => row.Cells.Any(cell => cell >= start && cell <= start + size * Lined)) >= table.Count * ShareLined)
            {
                columns++;
                past = start + size * Lined;
            }
        }
        return columns >= Columns;
    }
}
