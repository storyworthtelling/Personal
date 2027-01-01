using System.Text.RegularExpressions;

namespace Codex.Domain.Books;

/// <summary>A line of scripture in its place, and the chapter whose big number stands beside its start.</summary>
/// <param name="Beside">Whether that number, or the one above, pushes the line in.</param>
internal sealed record ScriptureLine(PlacedLine Placed, int? Chapter = null, bool Beside = false);

/// <summary>
/// A page of a study Bible cut into its four kinds of print: the text itself, the narrow column of references beside it, the
/// translators' tiny notes under it, and the study notes at the foot of the page.
/// </summary>
/// <param name="Body">The height of the scripture's type.</param>
internal sealed partial record BibleZones(
    IReadOnlyList<ScriptureLine> Text, double Leading, IReadOnlyList<ReadLine> References, IReadOnlyList<ReadLine> Translators, PageLayout Study, double Body)
{
    // How wide a letter is against the height of the text's type. A line's own height can be misread; its width can't.
    private const double SmallPitch = 0.42;
    private const double SmallType = 0.74;

    // Against the page's own text, which settles it better than the book's does: a page can be taken nearer or farther.
    private const double SmallToUsual = 0.76;
    private const int WideEnough = 10;
    private const double BigNumber = 1.35;
    private const double SplitHole = 0.7;
    private const double Step = 1.35;
    private const double NearEdge = 1.2;
    private const int EnoughLines = 8;
    private const double ShareAnEdge = 0.55;
    private const int AroundLine = 9;
    private const double ReferenceWidth = 0.2;
    private const double MayCross = 0.12;

    public static BibleZones Of(ReadPage page, double body)
    {
        var lines = page.Lines.Select(Tidied).OfType<ReadLine>().ToList();
        var big = new List<ReadWord>();
        lines = lines.Select(line => WithoutBigNumber(line, body, big)).OfType<ReadLine>().ToList();
        var numbers = BigNumbers(big, body);

        var foot = FootOfText(page, lines, body);
        var (above, below) = (lines.Where(line => !foot(line)).ToList(), lines.Where(foot).ToList());
        (above, var beside) = WithoutReferences(above, page.Width, body);
        var pitches = above.Where(line => line.Text.Length >= WideEnough).Select(Pitch).ToList();
        var usual = pitches.Count >= EnoughLines ? LineReader.Median(pitches) : 0;
        var main = above.Where(line => !IsSmall(line, body, usual)).ToList();
        var small = above.Except(main).ToList();

        main = WithMarginNumbers(main, body);
        var layout = PageLayout.InOrder(CutAtGutter(main, page.Width), page.Width);
        (layout, var strays) = WithoutStrays(layout, page.Width, body);

        var references = beside.Concat(strays).ToList();
        var translators = new List<ReadLine>();
        foreach (var line in small)
        {
            var column = ColumnOver(layout, line);
            if (column is null)
            {
                references.Add(line);
            }
            else if (layout.Lines.Any(other => other.Column == column && other.Line.Foot > line.Foot))
            {
                // Small type with text under it, such as a psalm's title, is part of the text.
                layout = PageLayout.InOrder(layout.Lines.Select(placed => placed.Line).Append(line), page.Width);
            }
            else
            {
                translators.Add(line);
            }
        }

        // What the reference column couldn't hold runs on at the foot of the text, under a heading of its own.
        translators = translators.OrderBy(line => line.Box.Left > page.Width / 2 ? 1 : 0).ThenBy(line => line.Foot).ToList();
        if (translators.FindIndex(line => ChapterHeading().IsMatch(line.Text) || IsReferences(line)) is >= 0 and var spill)
        {
            references.AddRange(translators.Skip(spill));
            translators = translators.Take(spill).ToList();
        }

        return new BibleZones(WithBigNumbers(layout, numbers, body), layout.Leading, Ordered(references, page.Width), translators,
            PageLayout.InOrder(CutAtGutter(below, page.Width, 1), page.Width, 1), body);
    }

    /// <summary>A heading in the reference column, "Chapter 18" or "Psalm 131".</summary>
    [GeneratedRegex(@"^(?:chapter|psalm)\s*(\d{1,3})\b[.,)]?\s*(.*)$", RegexOptions.IgnoreCase)]
    internal static partial Regex ChapterHeading();

    /// <summary>The verse a study note opens with, in digits: "17:22", "1:3–2:5".</summary>
    [GeneratedRegex(@"^(\d{1,3}):(\d{1,3})(?:[–—~-](?:\d{1,3}:)?\d{1,3})?[a-c]?[.,:;]?$")]
    internal static partial Regex NotePlace();

    /// <summary>Whether a line opens a study note: a place, and then words that begin a sentence.</summary>
    internal static bool OpensStudyNote(ReadLine line) =>
        line.Words.Count > 1 && NotePlace().IsMatch(line.Words[0].Lead + line.Words[0].Text) && BeginsSentence(line.Words[1].Text);

    private static bool BeginsSentence(string text) => text.FirstOrDefault(letter => char.IsLetterOrDigit(letter)) is var first && (char.IsUpper(first) || first == '\0' || text[0] is '“' or '‘' or '"');

    // The owner's ruled lines and the edge of a tint are read as strokes; between words a stroke is a capital I.
    private static ReadLine? Tidied(ReadLine line)
    {
        static bool IsWord(ReadWord word) => word.Text.Any(char.IsLetterOrDigit) || word.Lead.Any(char.IsLetterOrDigit) || word.Trail.Any(char.IsLetterOrDigit);
        var from = line.Words.TakeWhile(word => !IsWord(word) && word.Text is not ("“" or "‘" or "[" or "(" or "—")).Count();
        var over = line.Words.Reverse().TakeWhile(word => !IsWord(word)).Count();
        if (from == line.Words.Count || line.Words.Count - from - over <= 0)
        {
            return null;
        }
        var words = line.Words.Skip(from).Take(line.Words.Count - from - over).Select(word => word.Text is "|" or "]" ? word with { Text = "I" } : word).ToList();
        return words is [{ Text.Length: 1 } only] && !char.IsAsciiDigit(only.Text[0]) ? null : line with { Words = words };
    }

    // "rch. 2:1, 3; See 1 Cor. 4:21": places and hardly a word, where a translators' note opens with its figure and a word.
    private static bool IsReferences(ReadLine line) =>
        Place().Count(line.Text) > 1 && line.Words.Count(word => word.Text.Count(char.IsLetter) > 4) < 2 && !(line.Words[0].Lead + line.Words[0].Text).Any(letter => char.IsAsciiDigit(letter));

    [GeneratedRegex(@"\d{1,3}:\d")]
    private static partial Regex Place();

    private static double Pitch(ReadLine line) => line.Box.Width / Math.Max(1, line.Words.Sum(word => word.Lead.Length + word.Text.Length + word.Trail.Length + 1) - 1);

    private static bool IsSmall(ReadLine line, double body, double usual) =>
        line.Text.Length >= 3 ? Pitch(line) < Math.Max(body * SmallPitch, line.Text.Length >= WideEnough ? usual * SmallToUsual : 0) : line.Size < body * SmallType;

    // Takes the figures of a chapter's big number off the front of a line.
    private static ReadLine? WithoutBigNumber(ReadLine line, double body, List<ReadWord> big)
    {
        var figures = line.Words.TakeWhile(word => word.Text.Length is > 0 and <= 3 && word.Text.All(char.IsAsciiDigit) && word.Box.Height > body * BigNumber).ToList();
        big.AddRange(figures);
        return figures.Count == 0 ? line : figures.Count == line.Words.Count ? null : line with { Words = line.Words.Skip(figures.Count).ToList(), CapitalFoot = 0 };
    }

    // The big numbers and where they stand. One two lines tall can have its figures read into two lines.
    private static List<(Box Box, int Number)> BigNumbers(List<ReadWord> big, double body)
    {
        var joined = new List<(Box Box, string Figures)>();
        foreach (var word in big.OrderBy(word => word.Box.Left))
        {
            var at = joined.FindIndex(held => word.Box.Left - held.Box.Right < body && Math.Min(held.Box.Bottom, word.Box.Bottom) - Math.Max(held.Box.Top, word.Box.Top) > body * 0.5);
            if (at < 0)
            {
                joined.Add((word.Box, word.Text));
            }
            else
            {
                joined[at] = (joined[at].Box.With(word.Box), joined[at].Figures + word.Text);
            }
        }
        return joined.Select(held => (held.Box, Number: int.TryParse(held.Figures, out var number) ? number : 0)).Where(held => held.Number is > 0 and <= 150).ToList();
    }

    // Which lines stand below the text: under the rule, or where there is none, from the first study note's opening up to
    // the white above the lines that carry the last page's note on.
    private static Func<ReadLine, bool> FootOfText(ReadPage page, List<ReadLine> lines, double body)
    {
        var opening = lines.Where(OpensStudyNote).ToList();
        var first = lines.Count == 0 ? 0 : lines.Min(line => line.Foot);
        foreach (var rule in page.Rules.Where(rule => rule.At(page.Width / 2) > first + body * 3))
        {
            bool Under(ReadLine line) => (line.Box.Top + line.Foot) / 2 > rule.At(line.Box.Middle);
            if (lines.Any(Under) && (opening.Count == 0 || opening.Exists(Under)))
            {
                return Under;
            }
        }
        if (opening.Count == 0)
        {
            return _ => false;
        }

        var top = opening.MinBy(line => line.Foot)!;
        for (var going = true; going;)
        {
            var over = lines.Where(line => line.Foot < top.Foot - top.Size * 0.5 && line.Box.Left < top.Box.Right && line.Box.Right > top.Box.Left).MaxBy(line => line.Foot);
            var step = LineReader.Median(lines.Where(line => line.Foot > top.Foot).OrderBy(line => line.Foot).Zip(lines.Where(line => line.Foot > top.Foot).OrderBy(line => line.Foot).Skip(1), (one, next) => next.Foot - one.Foot).Where(gap => gap > body * 0.8));
            going = over is not null && step > 0 && top.Foot - over.Foot < step * Step && over.Size < body * 0.96 && !VerseMarks.Of(over, 0).Any(mark => mark.Skipped >= 1);
            top = going ? over! : top;
        }
        var edge = top.Box.Top;
        return line => line.Foot > edge + top.Size * 0.3;
    }

    // In a poem the verse numbers stand out in the margin, and may be read as lines of their own.
    private static List<ReadLine> WithMarginNumbers(List<ReadLine> lines, double body)
    {
        var kept = lines.ToList();
        foreach (var alone in lines.Where(line => line.Words.Count == 1 && line.Words[0].Text.Length <= 3 && line.Words[0].Text.All(char.IsAsciiDigit)))
        {
            kept.Remove(alone);
            var at = kept.FindIndex(line => Math.Abs(line.Foot - alone.Foot) < body * 0.6 && line.Box.Left > alone.Box.Right && line.Box.Left - alone.Box.Right < body * 6);
            if (at >= 0)
            {
                kept[at] = kept[at] with { Words = [alone.Words[0], .. kept[at].Words] };
            }
        }
        return kept;
    }

    // Two columns' lines at one height read as one are cut at the white between the columns.
    private static List<ReadLine> CutAtGutter(List<ReadLine> lines, double width, int beside = 4)
    {
        if (PageLayout.Gutter(lines, width, beside) is not { } gutter)
        {
            return lines;
        }
        return lines.SelectMany<ReadLine, ReadLine>(line =>
        {
            if (line.Box.Left > gutter - line.Size * 3 || line.Box.Right < gutter + line.Size * 3)
            {
                return [line];
            }
            var at = Enumerable.Range(1, line.Words.Count - 1)
                .Where(i => line.Words[i].Box.Left - line.Words[i - 1].Box.Right > line.Size * SplitHole
                    && line.Words[i - 1].Box.Right < gutter + line.Size * 1.5 && line.Words[i].Box.Left > gutter - line.Size * 1.5)
                .Cast<int?>().FirstOrDefault();
            return at is { } cut ? [line with { Words = line.Words.Take(cut).ToList() }, line with { Words = line.Words.Skip(cut).ToList() }] : [line];
        }).ToList();
    }

    // The narrow column of references stands behind a white of its own, before the text or after it, that leans with the
    // page and that hardly a word crosses.
    private static (List<ReadLine> Text, List<ReadLine> References) WithoutReferences(List<ReadLine> lines, double width, double body)
    {
        if (lines.Count < EnoughLines * 2)
        {
            return (lines, []);
        }
        var middle = (lines.Min(line => line.Foot) + lines.Max(line => line.Foot)) / 2;
        var words = lines.SelectMany((line, i) => line.Words.Select(word => (Line: i, word.Box, Up: line.Foot - middle))).ToArray();
        var (least, most) = (words.Min(word => word.Box.Left), words.Max(word => word.Box.Right));
        (int Score, double At, double Lean, bool After)? best = null;
        foreach (var after in new[] { false, true })
        {
            for (var lean = -0.04; lean <= 0.04; lean += 0.01)
            {
                for (var into = width * 0.03; into < width * ReferenceWidth; into += body * 0.25)
                {
                    var at = after ? most - into : least + into;
                    // Most places cut through the text, which is quickly seen.
                    var crossing = 0;
                    foreach (ref readonly var word in words.AsSpan())
                    {
                        var here = at + lean * word.Up;
                        if (word.Box.Left < here - body * 0.1 && word.Box.Right > here + body * 0.1 && ++crossing > lines.Count * MayCross)
                        {
                            break;
                        }
                    }
                    if (crossing > lines.Count * MayCross)
                    {
                        continue;
                    }
                    var held = words.Where(word => after ? word.Box.Middle > at + lean * word.Up : word.Box.Middle < at + lean * word.Up).ToList();
                    var rows = held.GroupBy(word => word.Line).ToList();
                    // The verse numbers in a poem's margin stand in a column too.
                    var worded = rows.Count(row => row.Sum(word => word.Box.Width) > body * 1.5);
                    var near = rows.Count(row => (after ? row.Min(word => word.Box.Left - lean * word.Up) - at : at - row.Max(word => word.Box.Right - lean * word.Up)) < body * (after ? 1.2 : 6));
                    if (worded < EnoughLines || worded < rows.Count * 0.6 || near < rows.Count * 0.6 || crossing > rows.Count * MayCross)
                    {
                        continue;
                    }
                    var score = rows.Count - crossing * 6;
                    if (best is null || score > best.Value.Score)
                    {
                        best = (score, at, lean, after);
                    }
                }
            }
        }
        if (best is not { } found)
        {
            return (lines, []);
        }

        var (text, references) = (new List<ReadLine>(), new List<ReadLine>());
        foreach (var line in lines)
        {
            var edge = found.At + found.Lean * (line.Foot - middle);
            var beyond = line.Words.Where(word => found.After == word.Box.Middle > edge).ToList();
            if (beyond.Count > 0)
            {
                references.Add(line with { Words = beyond });
            }
            if (beyond.Count < line.Words.Count)
            {
                text.Add(beyond.Count == 0 ? line : line with { Words = line.Words.Except(beyond).ToList() });
            }
        }
        return (text, references);
    }

    // Lines, and the ends of lines, that stand outside the columns most of the page keeps to.
    private static (PageLayout Layout, List<ReadLine> Strays) WithoutStrays(PageLayout layout, double width, double body)
    {
        var strays = new List<ReadLine>();
        var kept = new List<ReadLine>();
        foreach (var column in layout.Lines.GroupBy(line => line.Column))
        {
            var held = column.Select(line => line.Line).ToList();
            var left = Usual(held, line => -line.Box.Left, body);
            var right = Usual(held, line => line.Box.Right, body);
            foreach (var line in held)
            {
                // No line of the text is all within a letter or so of its column's edge.
                if (right?.At(line.Foot) < line.Box.Left + body * NearEdge || -left?.At(line.Foot) > line.Box.Right - body * NearEdge)
                {
                    strays.Add(line);
                    continue;
                }
                var words = line.Words.ToList();
                var over = words.FindIndex(word => word.Box.Left > right?.At(line.Foot) + body * 0.4);
                if (over > 0)
                {
                    strays.Add(line with { Words = words.Skip(over).ToList() });
                    words = words.Take(over).ToList();
                }
                var before = words.FindLastIndex(word => word.Box.Right < -left?.At(line.Foot) - body * 0.4) + 1;
                if (before > 0 && before < words.Count)
                {
                    strays.Add(line with { Words = words.Take(before).ToList() });
                    words = words.Skip(before).ToList();
                }
                kept.Add(words.Count == line.Words.Count ? line : line with { Words = words });
            }
        }
        return strays.Count == 0 ? (layout, strays) : (PageLayout.InOrder(kept, width), strays);
    }

    // The edge a column's fullest lines share, however many run on over it. It leans with the page. A poem has none.
    private static PageEdge? Usual(List<ReadLine> lines, Func<ReadLine, double> side, double body)
    {
        var sides = lines.Select(side).ToList();
        var best = (Count: 0, Edge: 0.0);
        foreach (var edge in sides)
        {
            var near = sides.Count(other => other <= edge && other > edge - body * 2);
            best = near > best.Count || (near == best.Count && edge < best.Edge) ? (near, edge) : best;
        }
        return lines.Count < EnoughLines || best.Count < lines.Count * ShareAnEdge ? null
            : PageEdge.Fit(lines.Where(line => side(line) <= best.Edge && side(line) > best.Edge - body * 2).Select(line => (line.Foot, side(line))), body * 0.3, left: false);
    }

    // The column a small line stands in, or null for one beside or between them.
    private static int? ColumnOver(PageLayout layout, ReadLine line)
    {
        foreach (var column in layout.Lines.GroupBy(placed => placed.Column).OrderByDescending(column => column.Key))
        {
            var near = column.MinBy(placed => Math.Abs(placed.Line.Foot - line.Foot))!;
            var shared = Math.Min(near.Edge, line.Box.Right) - Math.Max(near.Margin, line.Box.Left);
            if (shared > line.Box.Width * 0.5)
            {
                return column.Key;
            }
        }
        return null;
    }

    // The references read down: beside each other only when there is a column of them on either side of the page.
    private static List<ReadLine> Ordered(List<ReadLine> references, double width) =>
        references.OrderBy(line => line.Box.Middle > width / 2 && references.Exists(other => other.Box.Middle < width / 2) ? 1 : 0).ThenBy(line => line.Foot).ToList();

    private static List<ScriptureLine> WithBigNumbers(PageLayout layout, List<(Box Box, int Number)> numbers, double body)
    {
        var lines = layout.Lines.Select(line => new ScriptureLine(line with { Margin = NearMargin(layout, line, body) })).ToList();
        foreach (var (box, number) in numbers)
        {
            var beside = lines.Select((line, i) => (line, i)).Where(item => item.line.Placed.Line.Box.Left >= box.Middle && item.line.Placed.Line.Box.Left < box.Right + body * 4
                && (item.line.Placed.Line.Box.Top + item.line.Placed.Line.Foot) / 2 is var middle && middle > box.Top - body * 0.4 && middle < box.Bottom + body * 0.2).Select(item => item.i).ToList();
            for (var i = 0; i < beside.Count; i++)
            {
                var held = lines[beside[i]];
                lines[beside[i]] = held with { Placed = held.Placed with { Margin = lines[beside[0]].Placed.Line.Box.Left }, Chapter = i == 0 ? number : null, Beside = true };
            }
        }
        return lines;
    }

    // A page curves toward its spine, so prose is measured from the lines round it, though never far from the whole
    // column's own edge: a stretch of a poem may have nothing at the margin at all.
    private static double NearMargin(PageLayout layout, PlacedLine line, double body)
    {
        var near = layout.Lines.Where(other => other.Column == line.Column && Math.Abs(other.Line.Foot - line.Line.Foot) < layout.Leading * AroundLine).ToList();
        return Math.Clamp(PageEdge.Fit(near.Select(other => (other.Line.Foot, other.Line.Box.Left)), body * 0.2, left: true).At(line.Line.Foot), line.Margin, line.Margin + body * 0.9);
    }
}
