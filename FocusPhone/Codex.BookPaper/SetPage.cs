using Codex.Domain.Books;
using SkiaSharp;

namespace Codex.BookPaper;

/// <summary>A word on its line, or a picture, across the page in points.</summary>
public sealed record SetWord(float Left, float Right, WordPlace At);

/// <summary>A line of a set page, in points, so what was written on the page can be told by the words it was written at.</summary>
/// <param name="Baseline">How far under its top its words stand.</param>
/// <param name="Right">Where its text's room ends; what is further across is written in the margin.</param>
/// <param name="Block">Which of the chapter's blocks it is part of, or -1.</param>
/// <param name="Near">The study note's place or the article's title, where it is one of those.</param>
/// <param name="At">Its first word's place, or the last there was before it.</param>
/// <param name="Words">None for a line that isn't printed every time.</param>
public sealed record SetLine(float Top, float Height, float Baseline, float Right, int Block, string Near, WordPlace At, IReadOnlyList<SetWord> Words);

/// <summary>A page ready to draw, and where its lines came out.</summary>
/// <param name="Chapter">Which of the chapters it belongs to.</param>
public sealed record SetPage(Action<SKCanvas> Draw, int Chapter, IReadOnlyList<SetLine> Lines);

/// <summary>A stroke of the pen, in points from the place it is kept by.</summary>
public sealed record InkLine(IReadOnlyList<SKPoint> Points, float Width, SKColor Color, bool IsHighlighter);

/// <summary>Something written on a chapter another time.</summary>
/// <param name="At">The word it is on, or the first word of the line it is beside.</param>
/// <param name="OnText">Whether it goes back on its word as it was: points from the word's left and the line's baseline. Otherwise it goes in the margin, smaller, points from its own top left.</param>
/// <param name="Date">Said under it in the margin.</param>
public sealed record OldInk(WordPlace At, bool OnText, IReadOnlyList<InkLine> Strokes, string Date)
{
    internal float Width { get; } = Strokes.Count == 0 ? 0 : Strokes.Max(stroke => stroke.Points.Max(point => point.X));

    internal float Height { get; } = Strokes.Count == 0 ? 0 : Strokes.Max(stroke => stroke.Points.Max(point => point.Y)) + 3;
}
