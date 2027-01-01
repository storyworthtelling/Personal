using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Codex.Domain.Books;

namespace Foreword.Domain.Reading;

/// <summary>
/// Turns a page's pen strokes into notes, by where they are and nothing else: no one reads the writing. What stands beside
/// the text, or under it, is a note kept with the verse beside it. What is on the words (an underline, a circle, a word
/// between two lines, the highlighter) is a mark, kept with its word.
/// </summary>
public static class PenReader
{
    // In points. A line of handwriting is about 20 tall, and its words about 8 apart.
    private const float AcrossGap = 14;
    private const float DownGap = 10;
    private const float FlatEnough = 6;
    private const float LongEnough = 10;
    internal const float Speck = 4;
    private const float UnderLine = 5;
    private const float Gutter = 8;

    // How far a point may stand off the line drawn past it before it is worth keeping.
    private const float Shake = 0.12f;

    public static IReadOnlyList<PenNote> Read(PrintedReading printed, IEnumerable<PenPage> pages) =>
        [.. pages.SelectMany(page => printed.Pages.FirstOrDefault(lines => lines.Page == page.Page) is { Lines.Count: > 0 } lines ? Read(printed.Date, lines, page) : [])];

    private static IEnumerable<PenNote> Read(DateOnly date, PrintedPage printed, PenPage page)
    {
        var strokes = page.Strokes.Where(stroke => stroke.Points.Count > 0).Select(stroke => (Stroke: stroke, Box: Box.Of(stroke.Points)))
            .Where(held => !printed.Blocks.Any(block => block.Holds(held.Box.Middle))).ToList(); // a translation is another file's
        var writing = new List<(PenStroke Stroke, Box Box)>();
        foreach (var (stroke, box) in strokes)
        {
            if (Underlined(printed, box, stroke.IsHighlighter) is { } line)
            {
                yield return Mark(date, printed, line, [stroke], box);
            }
            else
            {
                writing.Add((stroke, box));
            }
        }

        foreach (var group in Together(writing))
        {
            var box = group.Select(held => held.Box).Aggregate((a, b) => a.With(b));
            if (box.Width < Speck && box.Height < Speck)
            {
                continue; // a touch of the pen, or of a hand
            }

            var drawn = group.Select(held => held.Stroke).ToList();
            // There is no margin beside the plan's passages, and their words don't print again.
            var on = printed.Kind switch { PenKind.Plan => null, PenKind.Interlinear => Nearest(printed, box.MiddleY), _ => OnTheWords(printed, box) };
            yield return on is not null ? Mark(date, printed, on, drawn, box) : Note(date, printed, drawn, box);
        }
    }

    private static PrintedLine? Underlined(PrintedPage page, Box box, bool highlighter)
    {
        var flat = box.Width >= LongEnough && box.Height <= Math.Max(FlatEnough, box.Width / 12);
        return !flat && !highlighter ? null : page.Lines
            .Where(line => line.Words.Any(word => word.Left < box.Right && word.Right > box.Left) && box.MiddleX < line.Right
                && box.MiddleY > line.Top - 1 && box.MiddleY < line.Top + line.Height + UnderLine)
            .MinBy(line => Math.Abs(box.MiddleY - (line.Top + (highlighter ? line.Height / 2 : line.Baseline + 2))));
    }

    private static PrintedLine? OnTheWords(PrintedPage page, Box box) => page.Lines
        .Where(line => line.Words.Count > 0 && box.MiddleX < line.Right + Gutter && box.Top < line.Top + line.Height && box.Bottom > line.Top)
        .MinBy(line => Math.Abs(box.MiddleY - (line.Top + line.Height / 2)));

    private static PenNote Mark(DateOnly date, PrintedPage page, PrintedLine line, IReadOnlyList<PenStroke> strokes, Box box)
    {
        // Hebrew runs the other way, and there a mark is often drawn under its word and not on it.
        var word = page.Kind == PenKind.Interlinear ? line.Words.MinBy(word => Math.Max(0, Math.Max(word.Left - box.MiddleX, box.MiddleX - word.Right)))!
            : line.Words.FirstOrDefault(word => word.Right > box.Left + 2) ?? line.Words[^1];
        return Kept(date, page, line, new WordPlace(word.Verse, word.Nth), onText: true, strokes, word.Left, line.Top + line.Baseline, box);
    }

    // Every row of an interlinear prints again where it was, so what is written between two goes with the closer.
    private static PrintedLine? Nearest(PrintedPage page, float level) =>
        page.Lines.Where(line => line.Words.Count > 0).MinBy(line => Math.Max(0, Math.Max(line.Top - level, level - line.Top - line.Height)));

    // Beside the line its first words stand at.
    private static PenNote Note(DateOnly date, PrintedPage page, IReadOnlyList<PenStroke> strokes, Box box)
    {
        var level = box.Top + Math.Min(box.Height, 2 * DownGap) / 2;
        var line = page.Lines.MinBy(line => Math.Max(0, Math.Max(line.Top - level, level - line.Top - line.Height)))!;
        return Kept(date, page, line, line.At, onText: false, strokes, box.Left, box.Top, box);
    }

    private static PenNote Kept(DateOnly date, PrintedPage page, PrintedLine line, WordPlace at, bool onText, IReadOnlyList<PenStroke> strokes, float left, float top, Box box) => new(
        IdOf(date, page.Page, box, strokes), date, page.Kind, page.Source, line.Book, line.Chapter, line.Part, page.Kind == PenKind.Plan ? at with { Nth = 0 } : at, onText, line.Place,
        [.. strokes.Select(stroke => stroke with { Points = [.. Drawn(stroke.Points).Select(point => new PenPoint(point.X - left, point.Y - top))] })]);

    // The same page read twice gives the same notes, so a morning tried again keeps each once.
    private static string IdOf(DateOnly date, int page, Box box, IReadOnlyList<PenStroke> strokes)
    {
        var said = string.Create(CultureInfo.InvariantCulture, $"{date:yyyy-MM-dd} {page} {box.Left:0.0} {box.Top:0.0} {box.Right:0.0} {box.Bottom:0.0} {strokes.Count} {strokes.Sum(stroke => stroke.Points.Count)}");
        return Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(said)))[..16];
    }

    private static List<List<(PenStroke Stroke, Box Box)>> Together(List<(PenStroke Stroke, Box Box)> strokes)
    {
        var groups = new List<(List<(PenStroke Stroke, Box Box)> Held, Box Box)>();
        foreach (var stroke in strokes)
        {
            var (held, box) = (new List<(PenStroke Stroke, Box Box)> { stroke }, stroke.Box);
            for (var near = groups.FindIndex(Near); near >= 0; near = groups.FindIndex(Near))
            {
                held = [.. groups[near].Held, .. held];
                box = box.With(groups[near].Box);
                groups.RemoveAt(near);
            }

            groups.Add((held, box));

            bool Near((List<(PenStroke Stroke, Box Box)> Held, Box Box) group) => group.Box.Left < box.Right + AcrossGap && group.Box.Right > box.Left - AcrossGap
                && group.Box.Top < box.Bottom + DownGap && group.Box.Bottom > box.Top - DownGap;
        }

        return [.. groups.OrderBy(group => group.Box.Top).Select(group => group.Held)];
    }

    // The tablet notes a point every few hundredths of a second; the ones that change nothing are let go (Douglas and Peucker's way).
    internal static IReadOnlyList<PenPoint> Drawn(IReadOnlyList<PenPoint> points)
    {
        if (points.Count < 3)
        {
            return points;
        }

        var kept = new bool[points.Count];
        kept[0] = kept[^1] = true;
        var parts = new Stack<(int From, int To)>([(0, points.Count - 1)]);
        while (parts.TryPop(out var part))
        {
            var (most, at) = (Shake, -1);
            for (var i = part.From + 1; i < part.To; i++)
            {
                if (Off(points[i], points[part.From], points[part.To]) is var off && off > most)
                {
                    (most, at) = (off, i);
                }
            }

            if (at > 0)
            {
                kept[at] = true;
                parts.Push((part.From, at));
                parts.Push((at, part.To));
            }
        }

        return [.. points.Where((_, i) => kept[i])];
    }

    private static float Off(PenPoint point, PenPoint from, PenPoint to)
    {
        var (across, down) = (to.X - from.X, to.Y - from.Y);
        var length = across * across + down * down;
        var along = length == 0 ? 0 : Math.Clamp(((point.X - from.X) * across + (point.Y - from.Y) * down) / length, 0, 1);
        return MathF.Sqrt(MathF.Pow(point.X - from.X - along * across, 2) + MathF.Pow(point.Y - from.Y - along * down, 2));
    }

    internal readonly record struct Box(float Left, float Top, float Right, float Bottom)
    {
        public float Width => Right - Left;

        public float Height => Bottom - Top;

        public float MiddleX => (Left + Right) / 2;

        public float MiddleY => (Top + Bottom) / 2;

        public PenPoint Middle => new(MiddleX, MiddleY);

        public static Box Of(IReadOnlyList<PenPoint> points) => new(points.Min(p => p.X), points.Min(p => p.Y), points.Max(p => p.X), points.Max(p => p.Y));

        public Box With(Box other) => new(Math.Min(Left, other.Left), Math.Min(Top, other.Top), Math.Max(Right, other.Right), Math.Max(Bottom, other.Bottom));
    }
}
