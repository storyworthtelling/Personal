using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace Foreword.Domain.Reading;

/// <summary>One of a day's readings: the passage, or the plan's own words when they name none.</summary>
public sealed record PlannedReading(string Name, BiblePassage? Passage, bool IsPrimary);

/// <summary>What a plan asks for on one day, in the plan's own order.</summary>
public sealed record PlanDay(string Label, string Note, IReadOnlyList<PlannedReading> Readings)
{
    /// <summary>The day's primary reading first, then the others as the plan lists them.</summary>
    public IReadOnlyList<PlannedReading> PrimaryFirst => [.. Readings.OrderBy(reading => reading.IsPrimary ? 0 : 1)];

    /// <summary>Every reading's name in one line, as the title page lists them.</summary>
    public string Line => string.Join(" · ", Readings.Select(reading => reading.Name));

    /// <summary>What the checklist's Read Bible line says under it.</summary>
    public string PrimaryLine => string.Join(" · ", Readings.Where(reading => reading.IsPrimary).Select(reading => reading.Name)) is { Length: > 0 } primary
        ? $"{Label}: {primary}"
        : $"{Label}: {Line}";
}

/// <summary>
/// A year's Bible reading plan kept as a sheet: a row a day, its date ("Fri, Jan 1"), a column for each reading and one
/// that says which is the day's primary. Read by its column names, so a column added or moved changes nothing.
/// </summary>
public static partial class ReadingPlanSheet
{
    private static readonly string[] ReadingColumns = ["psalm", "old testament", "gospel", "new testament"]; // not copy: the sheet's column names

    /// <summary>
    /// The plan's day, or null when it has none for the date. The sheet's dates carry no year, so a row counts only when
    /// its weekday is the date's too: last year's plan never prints this year.
    /// </summary>
    public static PlanDay? DayOn(string csv, string sheetName, DateOnly date)
    {
        var rows = Rows(csv);
        if (rows.Count == 0)
        {
            return null;
        }

        var columns = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        for (var i = 0; i < rows[0].Count; i++)
        {
            columns.TryAdd(rows[0][i].Trim(), i);
        }

        string Cell(IReadOnlyList<string> row, string column) =>
            columns.TryGetValue(column, out var i) && i < row.Count ? row[i].Trim() : string.Empty;

        // not copy: the sheet's own date
        var written = date.ToString("ddd, MMM d", CultureInfo.InvariantCulture);
        if (rows.Skip(1).FirstOrDefault(r => string.Equals(Cell(r, "Date"), written, StringComparison.OrdinalIgnoreCase)) is not { } row) // not copy: a column name
        {
            return null;
        }

        var primaryCell = Cell(row, "Primary reading"); // not copy: a column name
        var primary = BiblePassage.Read(primaryCell) ?? [];
        var readings = ReadingColumns.SelectMany(column => InCell(Cell(row, column), primary)).ToList();
        readings.InsertRange(0, primary
            .Where(passage => readings.All(reading => !passage.Equals(reading.Passage)))
            .Select(passage => new PlannedReading(passage.Name, passage, IsPrimary: true)));

        var note = string.Join(" · ", new[] { Cell(row, "Preaching series"), Cell(row, "Season") }.Where(part => part.Length > 0)); // not copy: column names
        return readings.Count == 0 ? null : new PlanDay(LabelOf(sheetName), note, [.. readings.DistinctBy(reading => reading.Name)]);
    }

    /// <summary>Whether the rows have a day in them at all: a date under a column named for it, and a passage.</summary>
    public static bool HasDays(string csv)
    {
        var rows = Rows(csv);
        var at = rows.Count == 0 ? -1 : rows[0].ToList().FindIndex(name => name.Trim().Equals("Date", StringComparison.OrdinalIgnoreCase)); // not copy: a column name
        return at >= 0 && rows.Skip(1).Any(row => at < row.Count && row[at].Any(char.IsDigit)
            && row.Where((_, column) => column != at).Any(cell => BiblePassage.Read(cell) is not null));
    }

    /// <summary>What the plan is called: the first word of its sheet's name, or Reading when that says nothing.</summary>
    public static string LabelOf(string sheetName)
    {
        var word = Words().Match(Path.GetFileNameWithoutExtension(sheetName)).Value;
        return word.Length < 3 || word.Equals("reading", StringComparison.OrdinalIgnoreCase) || word.Equals("bible", StringComparison.OrdinalIgnoreCase)
            ? "Reading"
            : char.ToUpperInvariant(word[0]) + word[1..].ToLowerInvariant();
    }

    /// <summary>Whether a sheet's name says it is a reading plan.</summary>
    public static bool IsPlan(string sheetName) =>
        sheetName.Contains("reading", StringComparison.OrdinalIgnoreCase) && sheetName.Contains("plan", StringComparison.OrdinalIgnoreCase);

    // A cell that names no chapter at all ("TBD") is no reading. One that has numbers and still can't be read is named as written.
    private static IEnumerable<PlannedReading> InCell(string cell, IReadOnlyList<BiblePassage> primary) =>
        BiblePassage.Read(cell) is { } passages
            ? passages.Select(passage => new PlannedReading(passage.Name, passage, primary.Contains(passage)))
            : cell.Any(char.IsDigit) ? [new PlannedReading(cell, null, IsPrimary: false)] : [];

    private static List<IReadOnlyList<string>> Rows(string csv)
    {
        var rows = new List<IReadOnlyList<string>>();
        var row = new List<string>();
        var cell = new StringBuilder();
        var quoted = false;
        for (var i = 0; i < csv.Length; i++)
        {
            var c = csv[i];
            if (quoted)
            {
                if (c == '"' && i + 1 < csv.Length && csv[i + 1] == '"')
                {
                    cell.Append('"');
                    i++;
                }
                else if (c == '"')
                {
                    quoted = false;
                }
                else
                {
                    cell.Append(c);
                }
            }
            else if (c == '"')
            {
                quoted = true;
            }
            else if (c is ',' or '\n')
            {
                row.Add(cell.ToString());
                cell.Clear();
                if (c == '\n')
                {
                    rows.Add(row);
                    row = [];
                }
            }
            else if (c is not ('\r' or '\uFEFF'))
            {
                cell.Append(c);
            }
        }

        if (cell.Length > 0 || row.Count > 0)
        {
            row.Add(cell.ToString());
            rows.Add(row);
        }

        return rows;
    }

    [GeneratedRegex(@"\p{L}+")]
    private static partial Regex Words();
}

/// <summary>What of a day's readings is printed in full, and what is only named.</summary>
public sealed record ReadingFit(IReadOnlyList<PlannedReading> Printed, IReadOnlyList<string> Named)
{
    /// <summary>The most verses of one translation a day may print, which is its publisher's rule.</summary>
    public const int MostVerses = 100;

    /// <summary>
    /// The primary reading first, then each other that still fits whole; the rest are named. A first reading longer than
    /// the limit by itself prints as far as it goes.
    /// </summary>
    public static ReadingFit Of(PlanDay day)
    {
        var printed = new List<PlannedReading>();
        var named = new List<string>();
        var left = MostVerses;
        foreach (var reading in day.PrimaryFirst)
        {
            if (reading.Passage is not { } passage)
            {
                named.Add(reading.Name);
            }
            else if (passage.Verses <= left)
            {
                printed.Add(reading);
                left -= passage.Verses;
            }
            else if (printed.Count == 0)
            {
                var (first, rest) = Cut(passage, left);
                printed.Add(reading with { Name = first.Name, Passage = first });
                named.Add(rest.Name);
                left = 0;
            }
            else
            {
                named.Add(reading.Name);
            }
        }

        return new ReadingFit(printed, named);
    }

    private static (BiblePassage First, BiblePassage After) Cut(BiblePassage passage, int verses)
    {
        var first = new List<VerseSpan>();
        var rest = new List<VerseSpan>();
        foreach (var span in passage.Spans)
        {
            if (verses == 0)
            {
                rest.Add(span);
                continue;
            }

            var (fits, over) = span.Cut(verses);
            first.Add(fits);
            verses -= fits.Verses;
            if (over is not null)
            {
                rest.Add(over);
            }
        }

        return (new BiblePassage(first), new BiblePassage(rest));
    }
}
