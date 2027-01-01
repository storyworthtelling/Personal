using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using Foreword.Domain.Reading;
using UglyToad.PdfPig;
using UglyToad.PdfPig.Content;

namespace Foreword.Infrastructure.Reading;

/// <summary>
/// A reading plan as a church publishes it: a PDF with a page a week, its dates as the heading ("January 31 – February 6")
/// and a row a day ("SUN 31") with the day's passages beside it, the primary one in bold. It is turned into the same
/// comma-separated rows a plan's sheet gives, so the rest of Foreword reads one kind of plan.
/// </summary>
public static partial class ReadingPlanPdf
{
    /// <summary>Raised whenever a page would be read differently, so a copy an older Foreword made is made again.</summary>
    public const int Reader = 1;

    private static readonly string[] Columns =
        ["Date", "Season", "Psalm", "Old Testament", "Gospel", "New Testament", "Primary reading", "Preaching series"]; // not copy: the sheet's column names

    private sealed record Cell(string Text, double Left, bool Bold);

    private sealed class Day(DateOnly date, string weekday, double left)
    {
        public DateOnly Date => date;
        public string Weekday => weekday;
        public double Left => left;
        public List<Cell> Readings { get; } = [];
        public List<string> Notes { get; } = [];
    }

    /// <summary>The plan's days as the sheet's rows, or nothing when the PDF has no day laid out this way.</summary>
    public static string ToCsv(Stream pdf)
    {
        using var document = PdfDocument.Open(pdf);
        var rows = new StringBuilder();
        foreach (var page in document.GetPages())
        {
            Week(Lines(page), rows);
        }

        return rows.Length == 0 ? string.Empty : string.Join(',', Columns) + "\n" + rows;
    }

    private static void Week(List<List<Cell>> lines, StringBuilder rows)
    {
        var heading = lines.FindIndex(line => line.Count == 1 && WeekHeading().IsMatch(line[0].Text));
        if (heading < 0)
        {
            return;
        }

        // The year isn't on the page and isn't needed: a row is matched by its weekday as well. A leap year holds every date.
        var named = WeekHeading().Match(lines[heading][0].Text);
        var month = DateTime.ParseExact(named.Groups["month"].Value, "MMMM", CultureInfo.InvariantCulture).Month;
        var first = int.Parse(named.Groups["day"].Value, CultureInfo.InvariantCulture);
        var season = heading > 0 && lines[heading - 1] is [{ } above] && IsCapitals(above.Text)
            ? CultureInfo.InvariantCulture.TextInfo.ToTitleCase(above.Text.ToLowerInvariant())
            : string.Empty;

        var preaching = string.Empty;
        Day? day = null;
        foreach (var line in lines.Skip(heading + 1))
        {
            var cells = line;
            if (DayLabel().Match(line[0].Text) is { Success: true } label)
            {
                Write(day, season, preaching, rows);
                var number = int.Parse(label.Groups["day"].Value, CultureInfo.InvariantCulture);
                var inMonth = number < first ? (month % 12) + 1 : month;
                day = number >= 1 && number <= DateTime.DaysInMonth(2000, inMonth)
                    ? new Day(new DateOnly(2000, inMonth, number), label.Groups["weekday"].Value, line[0].Left)
                    : null;
                cells = line[1..];
            }
            else if (day is null)
            {
                // "Genesis 11 | Many Voices", over the week's rows.
                if (line.Count == 1 && line[0].Text.Split('|', 2) is [_, var title])
                {
                    preaching = title.Trim();
                }

                continue;
            }

            // A line in capitals ("REFLECTION & PRAYER") is the foot of the week.
            if (cells.Count > 0 && IsCapitals(cells[0].Text))
            {
                break;
            }

            foreach (var cell in cells)
            {
                if (cell.Left > day!.Left + 20 && cell.Text.Any(char.IsLetter) && (BiblePassage.Read(cell.Text) is not null || cell.Text.Any(char.IsDigit)))
                {
                    day.Readings.Add(cell);
                }
                else if (Math.Abs(cell.Left - day.Left) < 5)
                {
                    day.Notes.Add(cell.Text); // "New Year’s Day", under the date
                }
            }
        }

        Write(day, season, preaching, rows);
    }

    private static bool IsCapitals(string text) => text.Any(char.IsLetter) && text == text.ToUpperInvariant();

    private static void Write(Day? day, string season, string preaching, StringBuilder rows)
    {
        if (day is null || day.Readings.Count == 0)
        {
            return;
        }

        var sunday = day.Weekday.Equals("SUN", StringComparison.OrdinalIgnoreCase);
        var note = string.Join(" · ", new[] { string.Join(' ', day.Notes), sunday ? preaching : string.Empty }.Where(part => part.Length > 0));
        var weekday = CultureInfo.InvariantCulture.TextInfo.ToTitleCase(day.Weekday.ToLowerInvariant());
        string Reading(int at) => at < day.Readings.Count ? day.Readings[at].Text : string.Empty;
        string[] cells =
        [
            $"{weekday}, {day.Date.ToString("MMM d", CultureInfo.InvariantCulture)}", season,
            Reading(0), Reading(1), Reading(2), Reading(3),
            string.Join("; ", day.Readings.Where(reading => reading.Bold).Select(reading => reading.Text)), note,
        ];
        rows.AppendJoin(',', cells.Select(cell => '"' + cell.Replace("\"", "\"\"", StringComparison.Ordinal) + '"')).Append('\n');
    }

    // The page's lines from the top, each cut into the runs of words a wide gap parts.
    private static List<List<Cell>> Lines(Page page)
    {
        var lines = new List<List<Word>>();
        foreach (var word in page.GetWords().Where(word => word.Text.Trim().Length > 0).OrderByDescending(Foot))
        {
            if (lines.Count > 0 && Foot(lines[^1][0]) - Foot(word) < 3)
            {
                lines[^1].Add(word);
            }
            else
            {
                lines.Add([word]);
            }
        }

        return [.. lines.Select(Cells)];
    }

    // Letters stand on one line whatever their shapes, where a word's box moves with a comma or a tall capital.
    private static double Foot(Word word) => word.Letters[0].StartBaseLine.Y;

    private static List<Cell> Cells(List<Word> line)
    {
        var cells = new List<List<Word>>();
        foreach (var word in line.OrderBy(word => word.BoundingBox.Left))
        {
            if (cells.Count > 0 && word.BoundingBox.Left - cells[^1][^1].BoundingBox.Right < word.Letters[0].PointSize * 1.2)
            {
                cells[^1].Add(word);
            }
            else
            {
                cells.Add([word]);
            }
        }

        return [.. cells.Select(words => new Cell(
            string.Join(' ', words.Select(word => word.Text)),
            words[0].BoundingBox.Left,
            words.All(word => word.FontName?.Contains("Bold", StringComparison.OrdinalIgnoreCase) ?? false)))]; // not copy: a font's name
    }

    [GeneratedRegex(@"^(?<month>January|February|March|April|May|June|July|August|September|October|November|December) (?<day>\d{1,2})(?: ?[-–—] ?(?:\p{L}+ )?\d{1,2})?$")]
    private static partial Regex WeekHeading();

    [GeneratedRegex(@"^(?<weekday>SUN|MON|TUE|WED|THU|FRI|SAT)\.? (?<day>\d{1,2})$", RegexOptions.IgnoreCase)]
    private static partial Regex DayLabel();
}
