using HarfBuzzSharp;
using SkiaSharp;
using SkiaSharp.HarfBuzz;

namespace Foreword.Infrastructure.Pdf;

/// <summary>A word shaped and ready to draw.</summary>
internal sealed record ShapedWord(SKTextBlob? Glyphs, float Width);

/// <summary>
/// Hebrew with its points and Greek with its accents, in Noto Serif's two faces (OFL, in Fonts): the suite's own serif has
/// neither. The points sit where the face's own rules put them, which drawing a letter at a time doesn't do.
/// </summary>
internal sealed class ScriptLettering
{
    private static readonly Lazy<SKTypeface> HebrewFace = new(() => Load("NotoSerifHebrew-Regular.ttf"));
    private static readonly Lazy<SKTypeface> GreekFace = new(() => Load("NotoSerif-Regular.ttf"));

    private readonly SKFont font;
    private readonly SKShaper shaper;
    private readonly Dictionary<string, ShapedWord> shaped = [];

    private ScriptLettering(SKTypeface face, float size)
    {
        font = new SKFont(face, size) { Edging = SKFontEdging.Antialias, Subpixel = true };
        shaper = new SKShaper(face);
    }

    public static ScriptLettering Hebrew(float size) => new(HebrewFace.Value, size);

    public static ScriptLettering Greek(float size) => new(GreekFace.Value, size);

    /// <summary>How far under the top of its line a word stands.</summary>
    public float Ascent => -font.Metrics.Ascent;

    public ShapedWord Shape(string word)
    {
        if (!shaped.TryGetValue(word, out var held))
        {
            shaped[word] = held = Shaped(word);
        }

        return held;
    }

    private ShapedWord Shaped(string word)
    {
        if (word.Length == 0)
        {
            return new ShapedWord(null, 0);
        }

        using var buffer = new HarfBuzzSharp.Buffer();
        buffer.AddUtf16(word);
        buffer.GuessSegmentProperties();
        var result = shaper.Shape(buffer, font);
        using var builder = new SKTextBlobBuilder();
        var run = builder.AllocatePositionedRun(font, result.Codepoints.Length);
        run.SetGlyphs([.. result.Codepoints.Select(glyph => (ushort)glyph)]);
        run.SetPositions(result.Points);
        return new ShapedWord(builder.Build(), result.Width);
    }

    private static SKTypeface Load(string name)
    {
        var assembly = typeof(ScriptLettering).Assembly;
        using var stream = assembly.GetManifestResourceStream(assembly.GetManifestResourceNames().Single(held => held.EndsWith(name, StringComparison.Ordinal)))!;
        return SKTypeface.FromStream(stream) ?? throw new InvalidOperationException("A font couldn’t be loaded.");
    }
}
