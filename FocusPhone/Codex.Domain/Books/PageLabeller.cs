using System.Text.RegularExpressions;

namespace Codex.Domain.Books;

/// <summary>What a line of print is for.</summary>
public enum LineRole
{
    /// <summary>The running head, the foot and the page number, which an epub makes for itself.</summary>
    Furniture,
    Body,
    Chapter,
    Section,
    Note,

    /// <summary>An ornament or a row of stars between two scenes.</summary>
    Break,

    /// <summary>The printed contents, whose page numbers mean nothing in an epub.</summary>
    Contents,
}

/// <param name="Mark">The mark a note opens with, on the line where it opens; the line's words no longer hold it.</param>
public sealed record LabelledLine(PlacedLine Placed, LineRole Role, string Mark = "")
{
    public string Text => Placed.Line.Text;
}

/// <summary>A page with every line's purpose known.</summary>
/// <param name="Index">Its place among the pages taken, from 0.</param>
/// <param name="Number">Its printed number, when known.</param>
public sealed record LabelledPage(int Index, int? Number, double Leading, IReadOnlyList<LabelledLine> Lines, IReadOnlyList<Box> Pictures, bool KnownBlank = false);

/// <summary>The whole book, labelled.</summary>
/// <param name="BodySize">The height of the main text's type.</param>
public sealed record LabelledBook(IReadOnlyList<LabelledPage> Pages, double BodySize, PageCount Count);

/// <summary>
/// Says what every line of a book is for, from its size, its place, the white around it and what the other pages do in the
/// same spot. It looks at the whole book at once, since a running head is only a running head because it repeats.
/// </summary>
public static partial class PageLabeller
{
    private const double SmallType = 0.92;
    private const double MostLines = 0.85;
    private const double WidestStep = 8;
    private const double TightLeading = 0.88;
    private const double LargeType = 1.14;
    private const double CommonShare = 0.15;
    private const int HeadWords = 9;
    private const int EnoughLines = 8;
    private const double ScrapSure = 0.5;

    public static LabelledBook Label(IReadOnlyList<ReadPage> pages)
    {
        var layouts = pages.Select(page => PageLayout.Of(WithoutScraps(page))).ToList();
        var rows = layouts.Select(EdgeRows).ToList();
        var count = PageNumbers.Of(rows.Select(row => row.SelectMany(NumbersIn).Distinct().ToList()).ToList<IReadOnlyList<int>>());
        var repeats = rows.SelectMany(row => row.Select(Folded).Where(text => text.Length > 0).Distinct())
            .GroupBy(text => text).ToDictionary(text => text.Key, text => text.Count());

        var furniture = layouts.Select((_, i) => rows[i].Where(row => IsFurniture(row, count.Numbers[i], repeats))
            .SelectMany(row => row.Lines).ToHashSet()).ToList();
        var content = layouts.Select((layout, i) => layout.Without(furniture[i])).ToList();
        // A page of three lines can't say how far apart its lines are; the book can.
        var leading = LineReader.Median(content.Where(layout => layout.Lines.Count >= EnoughLines).Select(layout => layout.Leading));
        content = content.Select(layout => layout.Lines.Count >= EnoughLines || leading <= 0 ? layout : layout with { Leading = leading }).ToList();
        var body = BodySizeOf(content.SelectMany(layout => layout.Lines));
        var top = LineReader.Median(content.Where(layout => layout.Lines.Count > 0).Select(layout => layout.Lines[0].Line.Box.Top));

        var labelled = new List<LabelledPage>();
        var notes = new NoteRun();
        var inContents = false;
        for (var i = 0; i < pages.Count; i++)
        {
            var lines = Roles(content[i], body, top, notes, ref inContents);
            labelled.Add(new LabelledPage(i, count.Numbers[i], content[i].Leading,
                [.. furniture[i].Select(line => new LabelledLine(line, LineRole.Furniture)), .. lines], pages[i].Pictures, pages[i].KnownBlank));
        }
        return new LabelledBook(labelled, body, count);
    }

    // Shadow, a stain or the table's grain, read as a letter or two nobody is sure of, or as giant ones.
    private static ReadPage WithoutScraps(ReadPage page)
    {
        var usual = LineReader.Median(page.Lines.Select(line => line.Size));
        bool IsScrap(ReadLine line) => line.Words.All(word => word.Text.Count(char.IsLetterOrDigit) < 3)
            && (line.Words.Average(word => word.Sure) < ScrapSure || (line.Size > usual * 1.6 && line.Text.Any(char.IsLower)));
        return page with { Lines = page.Lines.Where(line => !IsScrap(line)).ToList() };
    }

    /// <summary>
    /// The size of the main text: the largest type that a fair share of the book is set in. The commonest won't do, because
    /// a study Bible can hold more notes than scripture.
    /// </summary>
    internal static double BodySizeOf(IEnumerable<PlacedLine> lines)
    {
        var sizes = lines.Select(line => (line.Line.Size, Letters: line.Line.Text.Length)).Where(line => line.Letters > 20)
            .OrderByDescending(line => line.Size).ToList();
        double total = sizes.Sum(line => line.Letters);
        foreach (var (size, _) in sizes)
        {
            var near = sizes.Where(line => line.Size <= size && line.Size > size * 0.9).ToList();
            if (near.Sum(line => line.Letters) >= total * CommonShare)
            {
                return LineReader.Median(near.Select(line => line.Size));
            }
        }
        return sizes.Count > 0 ? sizes[sizes.Count / 2].Size : 1;
    }

    // A big first letter read as a line of its own goes back to the word it begins, and the lines beside it start where
    // they start because of it, not because they are indented.
    private static PageLayout WithCapitals(PageLayout layout, double body)
    {
        var lines = layout.Lines.ToList();
        for (var i = 0; i < lines.Count; i++)
        {
            var line = lines[i].Line;
            if (line.Words.Count == 1 && LineReader.IsBigCapital(line.Words[0], body))
            {
                var beside = lines.FindIndex(other => other.Line != line && other.Line.Box.Left >= line.Box.Right - body
                    && other.Line.Foot > line.Box.Top && other.Line.Box.Top < line.Box.Bottom);
                if (beside >= 0)
                {
                    var first = lines[beside].Line;
                    lines[beside] = lines[beside] with
                    {
                        Line = first with
                        {
                            Words = [first.Words[0] with { Text = line.Text + first.Words[0].Text, Box = first.Words[0].Box with { Left = line.Box.Left } }, .. first.Words.Skip(1)],
                            CapitalFoot = line.Box.Bottom,
                        },
                    };
                    lines.RemoveAt(i--);
                }
            }
        }

        var foot = 0.0;
        for (var i = 0; i < lines.Count; i++)
        {
            if (foot > 0 && (lines[i].Line.Box.Top + lines[i].Line.Box.Bottom) / 2 < foot)
            {
                lines[i] = lines[i] with { Margin = lines[i].Line.Box.Left };
            }
            else
            {
                foot = lines[i].Line.CapitalFoot;
            }
        }
        return layout with { Lines = lines };
    }

    /// <summary>
    /// The numbers standing on one page where a page number might, likeliest first, for counting pages as they are taken.
    /// </summary>
    public static IReadOnlyList<int> NumbersSeen(ReadPage page)
    {
        var layout = PageLayout.Of(WithoutScraps(page));
        // A page number is often tucked by the spine, read as a line of its own a little above or below its heading.
        var feet = layout.Lines.Select(line => line.Line.Foot).Order().ToList();
        var edge = feet.Count == 0 ? 0 : (feet[^1] - feet[0]) * EdgeShare;
        var alone = layout.Lines.Where(line => line.Line.Foot <= feet[0] + edge || line.Line.Foot >= feet[^1] - edge)
            .Where(line => line.Line.Words.Count == 1).SelectMany(line => NumbersIn(new Row([line], true, 0)));
        return alone.Concat(EdgeRows(layout).SelectMany(NumbersIn)).Distinct().ToList();
    }

    private const double EdgeShare = 0.04;

    private sealed record Row(IReadOnlyList<PlacedLine> Lines, bool AtTop, double Clear, bool Large = false);

    // The topmost and bottommost rows of print, each with the white between it and the rest of the page.
    private static List<Row> EdgeRows(PageLayout layout)
    {
        if (layout.Lines.Count == 0)
        {
            return [];
        }

        var byHeight = layout.Lines.OrderBy(line => line.Line.Foot).ToList();
        List<PlacedLine> Beside(PlacedLine edge) =>
            byHeight.Where(line => line == edge || Math.Abs(line.Line.Foot - edge.Line.Foot) < edge.Line.Size * 0.8)
                .OrderBy(line => line.Line.Box.Left).ToList();
        var top = Beside(byHeight[0]);
        var bottom = Beside(byHeight[^1]);
        var next = byHeight.FirstOrDefault(line => !top.Contains(line));
        var last = byHeight.LastOrDefault(line => !bottom.Contains(line));
        var rows = new List<Row> { new(top, true, next is null ? 0 : next.Line.Foot - top[0].Line.Foot) };
        if (next is not null && last is not null)
        {
            rows.Add(new Row(bottom, false, bottom[0].Line.Foot - last.Line.Foot));
        }
        var usual = LineReader.Median(layout.Lines.Select(line => line.Line.Size));
        return rows.Select(row => row with
        {
            Clear = layout.Leading > 0 ? row.Clear / layout.Leading : 0,
            Large = layout.Lines.Count >= EnoughLines && row.Lines.Max(line => line.Line.Size) > usual * LargeType,
        }).ToList();
    }

    private static string TextOf(Row row) => string.Join(' ', row.Lines.Select(line => line.Line.Text));

    private static string Folded(Row row) => string.Concat(TextOf(row).Where(char.IsLetter)).ToLowerInvariant();

    // A page number stands first or last in its row.
    private static IEnumerable<int> NumbersIn(Row row)
    {
        var words = TextOf(row).Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (words.Length == 0 || words.Length > HeadWords)
        {
            return [];
        }
        return new[] { words[0], words[^1] }.Distinct()
            .Select(word => int.TryParse(word.Trim('.', '-', '–', '—', '[', ']', '|', '·'), out var number) ? number : 0).Where(number => number is > 0 and < 5000);
    }

    private static bool IsFurniture(Row row, int? number, Dictionary<string, int> repeats)
    {
        var words = TextOf(row).Split(' ', StringSplitOptions.RemoveEmptyEntries).Length;
        // A chapter's number stands where a page number might, but no page number is set bigger than the text.
        if (words > HeadWords || row.Large)
        {
            return false;
        }

        var text = Folded(row);
        var numbered = number is { } expected && NumbersIn(row).Contains(expected);
        if (text.Length == 0)
        {
            return numbered;
        }
        if (RomanNumber().IsMatch(TextOf(row)) && row.Clear > 1.3)
        {
            return true;
        }
        var repeated = repeats.GetValueOrDefault(text);
        return repeated >= 3 || (numbered && (repeated >= 2 || (row.AtTop && row.Clear > 1.15)));
    }

    private sealed class NoteRun
    {
        public string Last { get; set; } = "";

        public bool Open { get; set; }
    }

    private static List<LabelledLine> Roles(PageLayout layout, double body, double top, NoteRun notes, ref bool inContents)
    {
        var foot = NotesAtFoot(layout, body, notes);
        var text = layout.Without(foot.Keys.Select(at => layout.Lines[at]).ToHashSet());
        var lines = WithCapitals(text.Lines.Count >= EnoughLines ? text : text with { Leading = layout.Leading }, body).Lines;
        var labelled = new List<LabelledLine>();
        var heading = false;
        for (var i = 0; i < lines.Count; i++)
        {
            var line = lines[i];
            var atTop = i == 0;
            var sunk = atTop && line.Line.Box.Top > top + layout.Leading * 1.2;
            var role = RoleOf(line, i + 1 < lines.Count ? lines[i + 1] : null, i > 0 ? lines[i - 1] : null, layout.Leading, body, sunk);
            if (atTop && role == LineRole.Section && (sunk || line.Line.Size > body * 1.4))
            {
                role = LineRole.Chapter;
            }
            // A chapter's number and its title stand one under the other.
            if (heading && role == LineRole.Section && line.Above < layout.Leading * 4)
            {
                role = LineRole.Chapter;
            }
            heading = role == LineRole.Chapter;

            if (role == LineRole.Chapter)
            {
                inContents = ContentsTitle().IsMatch(line.Line.Text);
            }
            else if (inContents && role != LineRole.Break)
            {
                inContents = EndsInPage(line) || (i + 1 < lines.Count && EndsInPage(lines[i + 1])) || (i > 0 && EndsInPage(lines[i - 1]));
            }
            labelled.Add(new LabelledLine(line, inContents ? LineRole.Contents : role));
        }
        labelled.AddRange(foot.OrderBy(note => note.Key).Select(note => note.Value));
        return labelled;
    }

    private static bool EndsInPage(PlacedLine line) => EndsInNumber().IsMatch(line.Line.Text);

    private static LineRole RoleOf(PlacedLine line, PlacedLine? next, PlacedLine? before, double leading, double body, bool sunk)
    {
        var text = line.Line.Text;
        if (!text.Any(char.IsLetterOrDigit))
        {
            return LineRole.Break;
        }

        var measure = line.Edge - line.Margin;
        var shortLine = line.Line.Box.Width < measure * 0.75;
        if (NamedChapter().IsMatch(text) && shortLine && (sunk || line.Above == 0 || line.Above > leading * 1.5))
        {
            return LineRole.Chapter;
        }
        // A short line can be read larger than it is, but nothing sets a heading in the middle of a sentence.
        if (before is not null && before.Column == line.Column && line.Above < leading * 1.35
            && (Vocabulary.EndsBroken(before.Line.Text) || (Unfinished(before.Line.Text) && char.IsLower(text.First(char.IsLetterOrDigit)))))
        {
            return LineRole.Body;
        }
        if (line.Line.Size > body * LargeType && line.Line.Words.Count <= 14)
        {
            return LineRole.Section;
        }
        if (line.Line.Size < body * SmallType || !shortLine || text.Length < 2 || !Unfinished(text))
        {
            return LineRole.Body;
        }

        var apart = sunk || line.Above > leading * 1.35;
        var letters = text.Where(char.IsLetter).ToList();
        var capitals = letters.Count >= 4 && letters.All(char.IsUpper);
        if (apart && (line.Centered || capitals))
        {
            return LineRole.Section;
        }
        // A bold heading looks like any short line, but it follows a finished sentence and a gap, and isn't the
        // start of a poem: the line under it runs the full measure.
        var full = next is not null && next.Column == line.Column && next.Slack < measure * 0.12;
        return apart && full && Math.Abs(line.Indent) < line.Line.Size && char.IsUpper(text[0]) && before is not null && !Unfinished(before.Line.Text)
            ? LineRole.Section
            : LineRole.Body;
    }

    private static bool Unfinished(string text) => text.TrimEnd('”', '’', '"', '\'', ')') is not [.., '.' or '!' or '?' or ':' or ';' or ','];

    // The small type at the foot of each column, cut into its notes. Small type with no mark that carries nothing on from
    // the page before is a quotation or a caption, and stays in the text.
    private static Dictionary<int, LabelledLine> NotesAtFoot(PageLayout layout, double body, NoteRun notes)
    {
        var found = new Dictionary<int, LabelledLine>();
        foreach (var column in layout.Lines.Select((line, i) => (Line: line, At: i)).GroupBy(item => item.Line.Column).OrderBy(group => group.Key))
        {
            var lines = column.ToList();
            var start = lines.Count;
            // A short line's size can come out wrong, but it still stands as close under the last as small type does.
            // On a page of nothing but notes no single line can be anything else.
            var allSmall = lines.Count >= EnoughLines && lines.Count(item => item.Line.Line.Size < body * SmallType) > lines.Count * MostLines;
            while (start > 0 && (allSmall || lines[start - 1].Line.Line.Size < body * SmallType
                || (start > 1 && lines[start - 2].Line.Line.Size < body * SmallType && lines[start - 1].Line.Above < layout.Leading * TightLeading)))
            {
                start--;
            }

            var opened = lines.FindIndex(start, item => OpensNote(item.Line, notes.Last, body) is not null);
            var carried = notes.Open || (opened > start && lines[start].Line.Above > layout.Leading * 1.3);
            var from = opened < 0 ? (notes.Open ? start : lines.Count) : carried ? start : opened;
            for (var i = from; i < lines.Count; i++)
            {
                var (line, at) = lines[i];
                if (OpensNote(line, notes.Last, body) is { } read)
                {
                    notes.Last = read.Mark == $"{LineReader.Unread}" && int.TryParse(notes.Last, out var number) ? $"{number + 1}" : read.Mark;
                    found[at] = new LabelledLine(line with { Line = read.Line }, LineRole.Note, read.Mark);
                }
                else
                {
                    found[at] = new LabelledLine(line, LineRole.Note);
                }
                notes.Open = Unfinished(line.Line.Text);
            }
            if (from == lines.Count && column.Key <= 0)
            {
                notes.Open = false;
            }
        }
        return found;
    }

    // A note starts at the margin or a paragraph's step in: what starts halfway across lost its beginning. And in a line
    // read larger than the text itself, a mark nobody could make out isn't one.
    private static (string Mark, ReadLine Line)? OpensNote(PlacedLine line, string last, double body) =>
        line.Indent < line.Line.Size * WidestStep && NoteMark.Read(line.Line, last) is { } read
        && (line.Line.Size <= body || read.Mark != $"{LineReader.Unread}") ? read : null;

    [GeneratedRegex(@"^\s*[-–—]?\s*[ivxlc]{1,7}\s*[-–—]?\s*$")]
    private static partial Regex RomanNumber();

    [GeneratedRegex(@"^((chapter|part|book|act|letter|section)\s+(\d+|[ivxlc]+|one|two|three|four|five|six|seven|eight|nine|ten|eleven|twelve|thirteen|fourteen|fifteen|sixteen|seventeen|eighteen|nineteen|twenty\S*|thirty\S*|forty\S*)\b.*|prologue|epilogue|preface|foreword|introduction|afterword|appendix(\s\S+)?|acknowledg\S*ments?|(end)?notes|bibliography|glossary|index|contents|table of contents|dedication|conclusion)$", RegexOptions.IgnoreCase)]
    private static partial Regex NamedChapter();

    [GeneratedRegex(@"^(table of )?contents$", RegexOptions.IgnoreCase)]
    private static partial Regex ContentsTitle();

    [GeneratedRegex(@"\s(\d{1,4}|[ivxlc]{1,6})$")]
    private static partial Regex EndsInNumber();
}
