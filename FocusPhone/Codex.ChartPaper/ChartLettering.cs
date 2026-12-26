using Codex.Domain.Charts;
using SkiaSharp;

namespace Codex.ChartPaper;

/// <summary>
/// Lettering that may hold a sharp or a flat. No face on the page has those signs, and a face without one prints an empty
/// box, so they are drawn from the outlines the written music uses.
/// </summary>
internal static class ChartLettering
{
    // A space of the staff as a share of the type's size, which sets a sign about as tall as a capital, and the air round it.
    private const float Space = 0.29f;
    private const float Air = 0.04f;

    // Where each sign sits against the baseline, in spaces: the flat's bowl on it, the sharp about the middle of a capital.
    private const float FlatUp = 0.7f;
    private const float SharpUp = 1.12f;

    public static float Measure(string text, SKFont font) =>
        Runs(text).Sum(run => run.Sign is { } sign ? Width(sign, font.Size) : font.MeasureText(run.Text));

    /// <summary>Draws from the left end on the baseline, and returns where it ends.</summary>
    public static float Draw(SKCanvas canvas, string text, float x, float baseline, SKFont font, SKColor colour)
    {
        using var paint = new SKPaint { Color = colour, IsAntialias = true };
        foreach (var run in Runs(text))
        {
            if (run.Sign is { } sign)
            {
                var up = (sign == MusicSign.Flat ? FlatUp : SharpUp) * Space * font.Size;
                MusicOutline.Draw(canvas, sign, x + (Air * font.Size), baseline - up, Space * font.Size, paint);
                x += Width(sign, font.Size);
            }
            else
            {
                canvas.DrawText(run.Text, x, baseline, font, paint);
                x += font.MeasureText(run.Text);
            }
        }
        return x;
    }

    /// <summary>A title or a name, whose signs are words where the frame sets them in its own lettering.</summary>
    public static string InWords(string text) => text.Replace("♯", " sharp", StringComparison.Ordinal).Replace("♭", " flat", StringComparison.Ordinal);

    private static float Width(MusicSign sign, float size) => ((float)MusicGlyphs.Of(sign).Width * Space * size) + (2 * Air * size);

    private static IEnumerable<(string Text, MusicSign? Sign)> Runs(string text)
    {
        var from = 0;
        for (var at = 0; at < text.Length; at++)
        {
            if (text[at] is not ('♯' or '♭'))
            {
                continue;
            }
            if (at > from)
            {
                yield return (text[from..at], null);
            }
            yield return (string.Empty, text[at] == '♯' ? MusicSign.Sharp : MusicSign.Flat);
            from = at + 1;
        }
        if (from < text.Length)
        {
            yield return (text[from..], null);
        }
    }
}

/// <summary>The signs' outlines, read once each.</summary>
internal static class MusicOutline
{
    private static readonly SKPath?[] Paths = new SKPath?[Enum.GetValues<MusicSign>().Length];

    public static void Draw(SKCanvas canvas, MusicSign sign, float x, float y, float space, SKPaint paint)
    {
        var path = Paths[(int)sign] ??= SKPath.ParseSvgPathData(MusicGlyphs.Of(sign).Path);
        canvas.Save();
        canvas.Translate(x, y);
        canvas.Scale(space);
        canvas.DrawPath(path, paint);
        canvas.Restore();
    }
}
