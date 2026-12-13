using System.Text;
using System.Text.Json;

namespace Codex.Domain.Apps;

/// <summary>
/// What Gemini is asked to paint for a shelf's bookend (Phase 2, release 1). The wording is the one the
/// owner approved after three rounds of test paintings: one simple object seen strictly from the front,
/// cast in one piece with a plinth and a brace on the right, on flat magenta so it can be cut out. Only
/// the shelf's name changes, and it is cleaned so it can never read as an instruction.
/// </summary>
public static class BookendPaintPrompt
{
    /// <summary>A painting is tried this many times before the shelf keeps its drawn glyph.</summary>
    public const int MostTries = 3;

    private const int LongestName = 40;

    public static string For(string shelfName)
    {
        var name = Clean(shelfName);
        return
            $"A cast-bronze bookend for a bookshelf labelled \"{name}\". Choose one simple, instantly recognisable object that " +
            $"stands for \"{name}\" and sculpt it as the bookend’s statuette. Choose an object that reads clearly from straight " +
            "in front: not one best known from the side, such as a cart, a car or a ship. The object is solid and compact, with " +
            "no thin wires, strings, spokes or open frameworks.\n\n" +
            "The view: strictly from the front, at eye level, orthographic, with no perspective and no tilt. The statuette faces " +
            "the viewer squarely and is upright and symmetrical where its subject allows. Nothing is turned, slanted, leaning or " +
            "seen from above or from the side. A box, cube or building shows only its front face, flat to the viewer.\n\n" +
            "The casting is one solid piece made of three joined parts:\n" +
            "1. A low, flat, rectangular bronze plinth along the bottom, whose bottom edge is perfectly straight and level.\n" +
            "2. On the right edge, a tall, thin, upright bronze brace rising straight up from the plinth. It is seen edge-on as a " +
            "narrow vertical bar, about twice the statuette’s height. This is the part that holds the books up.\n" +
            "3. The statuette, standing on the plinth and pushed hard against the brace, so its right side presses into the brace " +
            "along its height and the two are cast as one. No wood, background or magenta shows between the statuette and the " +
            "brace; the metal flows from one into the other.\n\n" +
            "Every part of the statuette touches the parts beside it, and nothing floats or is detached.\n\n" +
            "The finish: sculpted in the round with real depth, in antique bronze with a dark patina and warm polished highlights, " +
            "lit by warm firelight from the upper left. Painted in loose watercolour and fine ink line.\n\n" +
            "Leave out text, letters, numbers, faces, people, animals, books, the shelf, shadows, borders and frames.\n\n" +
            "The background is a perfectly flat, solid pure magenta (#FF00FF) that fills the entire image to every edge.";
    }

    // Letters, digits, spaces and a little punctuation only, on one line, so a name is a name.
    private static string Clean(string shelfName)
    {
        var kept = new StringBuilder();
        foreach (var c in shelfName ?? string.Empty)
        {
            if (char.IsLetterOrDigit(c) || c is '&' or '-' or '\'' or '’' or ',' or '.')
            {
                kept.Append(c);
            }
            else if (kept.Length > 0 && kept[^1] != ' ')
            {
                kept.Append(' ');
            }
        }
        var name = kept.ToString().Trim();
        return name.Length > LongestName ? name[..LongestName].TrimEnd() : name;
    }
}

/// <summary>The parts of a painted shelf glyph: the painting's file on the phone, its size, and what to draw without it.</summary>
public readonly record struct PaintedGlyphParts(string File, int PixelWidth, int PixelHeight, string Fallback);

/// <summary>
/// A shelf's bookend painted on the phone is kept in its <see cref="Category.Glyph"/> as
/// <c>paint:&lt;w&gt;x&lt;h&gt;:&lt;file&gt;|&lt;fallback&gt;</c>: the painting's size (so the shelf lays out
/// without opening it), its file in the app's own storage, and the glyph drawn when the file is gone.
/// </summary>
public static class PaintedGlyph
{
    private const string Prefix = "paint:";

    public static string Encode(string file, int pixelWidth, int pixelHeight, string fallback) =>
        $"{Prefix}{pixelWidth}x{pixelHeight}:{file}|{Fallback(fallback)}";

    /// <summary>A file name for a shelf's painting: its id made safe, and the try, so a redraw never reuses a cached name.</summary>
    public static string FileFor(string categoryId, int attempt)
    {
        var slug = new StringBuilder();
        foreach (var c in (categoryId ?? string.Empty).ToLowerInvariant())
        {
            if (c is >= 'a' and <= 'z' or >= '0' and <= '9')
            {
                slug.Append(c);
            }
            else if (slug.Length > 0 && slug[^1] != '-')
            {
                slug.Append('-');
            }
        }
        return $"bookend-{slug.ToString().Trim('-')}-{attempt}";
    }

    /// <summary>Whether a painting's file (no extension) was painted for this shelf: its prefix, then only the try's digits.</summary>
    public static bool IsFileOf(string file, string categoryId)
    {
        var prefix = FileFor(categoryId, 0)[..^1];
        return file.StartsWith(prefix, StringComparison.Ordinal)
            && file.Length > prefix.Length
            && file[prefix.Length..].All(char.IsAsciiDigit);
    }

    public static PaintedGlyphParts? Parse(string? glyph)
    {
        if (glyph is null || !glyph.StartsWith(Prefix, StringComparison.Ordinal))
        {
            return null;
        }
        var bar = glyph.IndexOf('|');
        var size = glyph.IndexOf(':', Prefix.Length);
        if (bar < 0 || size < 0 || size > bar)
        {
            return null;
        }
        var dimensions = glyph[Prefix.Length..size].Split('x');
        var file = glyph[(size + 1)..bar];
        var fallback = glyph[(bar + 1)..];
        if (dimensions.Length != 2
            || !int.TryParse(dimensions[0], out var width) || width <= 0
            || !int.TryParse(dimensions[1], out var height) || height <= 0
            || file.Length == 0 || !file.All(c => c is >= 'a' and <= 'z' or >= '0' and <= '9' or '-')
            || fallback.Length == 0)
        {
            return null;
        }
        return new PaintedGlyphParts(file, width, height, fallback);
    }

    /// <summary>What to draw when the painting can't be: the glyph it replaced, or the glyph itself.</summary>
    public static string? Fallback(string? glyph) =>
        glyph is not null && glyph.StartsWith(Prefix, StringComparison.Ordinal)
            ? Parse(glyph)?.Fallback
            : glyph;
}

/// <summary>
/// Claude's look at a painted bookend as a whole (owner's ruling: the object may face any way; the
/// bookend may not): the brace upright on the right, the plinth level, the piece seen from the front,
/// and no words or faces. Anything unreadable fails, so a doubtful painting is tried again.
/// </summary>
public readonly record struct BookendVerdict(bool Passes, IReadOnlyList<string> Failed)
{
    public const string Instruction =
        "You check a painting of a cast-bronze bookend before it goes on a bookshelf. Judge the bookend as a whole, not " +
        "which way its statuette faces. Answer with only a JSON object with four true or false fields: " +
        "\"braceOnRight\": a tall upright bar stands straight up at the right edge, joined to the rest; " +
        "\"plinthLevel\": the base along the bottom is flat and level, not tilted or seen from above; " +
        "\"frontOn\": the bookend as a whole is seen from the front, not turned to one side; " +
        "\"noWordsOrFaces\": there are no letters, numbers, words, faces, people or animals.";

    private static readonly (string Field, string Name)[] Checks =
    [
        ("braceOnRight", "brace"),
        ("plinthLevel", "plinth"),
        ("frontOn", "front"),
        ("noWordsOrFaces", "words"),
    ];

    public static BookendVerdict Read(string? reply)
    {
        var start = reply?.IndexOf('{') ?? -1;
        var end = reply?.LastIndexOf('}') ?? -1;
        if (start < 0 || end <= start)
        {
            return Unreadable;
        }
        try
        {
            using var document = JsonDocument.Parse(reply![start..(end + 1)]);
            var failed = new List<string>();
            foreach (var (field, name) in Checks)
            {
                if (!document.RootElement.TryGetProperty(field, out var value)
                    || value.ValueKind is not (JsonValueKind.True or JsonValueKind.False))
                {
                    return Unreadable;
                }
                if (value.ValueKind == JsonValueKind.False)
                {
                    failed.Add(name);
                }
            }
            return new BookendVerdict(failed.Count == 0, failed);
        }
        catch (JsonException)
        {
            return Unreadable;
        }
    }

    private static BookendVerdict Unreadable => new(false, ["unreadable"]);
}

/// <summary>A cut-out picture: straight ARGB pixels, row by row.</summary>
public readonly record struct KeyedPicture(int[] Pixels, int Width, int Height);

/// <summary>
/// Cuts a bookend out of the flat magenta Gemini paints it on (the scratch keyer the mock-ups were made
/// with, in C#): how far each pixel is from the border's colour and how magenta it is set its alpha; the
/// background is what is reached from the edge, plus any magenta shut inside the bronze; the magenta
/// fringe is taken out of the edges; and the picture is cropped to what is left. Null when the border is
/// not magenta (a framed picture) or almost nothing is left.
/// </summary>
public static class MagentaKey
{
    private const float LeastShare = 0.02f;

    public static KeyedPicture? Cut(int[] argb, int width, int height)
    {
        if (argb.Length != width * height || width < 2 || height < 2)
        {
            return null;
        }

        var (bgR, bgG, bgB) = BorderMedian(argb, width, height);
        if (Math.Min(bgR, bgB) - bgG < 120f)
        {
            return null; // not painted on magenta
        }

        var count = width * height;
        var alpha = new float[count];
        var distance = new float[count];
        var magenta = new float[count];
        for (var i = 0; i < count; i++)
        {
            var (r, g, b) = Rgb(argb[i]);
            distance[i] = MathF.Sqrt((r - bgR) * (r - bgR) + (g - bgG) * (g - bgG) + (b - bgB) * (b - bgB));
            magenta[i] = Math.Min(r, b) - g;
            var a = Clamp01((distance[i] - 40f) / 50f);
            if (magenta[i] > 90f)
            {
                a = Math.Min(a, Clamp01((140f - magenta[i]) / 50f));
            }
            alpha[i] = a;
        }

        // The background is what the edge reaches; anything shut in is the bronze, except magenta holes.
        var reached = new bool[count];
        var queue = new Queue<int>();
        void Seed(int i)
        {
            if (alpha[i] < 0.5f && !reached[i])
            {
                reached[i] = true;
                queue.Enqueue(i);
            }
        }
        for (var x = 0; x < width; x++)
        {
            Seed(x);
            Seed((height - 1) * width + x);
        }
        for (var y = 0; y < height; y++)
        {
            Seed(y * width);
            Seed(y * width + width - 1);
        }
        while (queue.Count > 0)
        {
            var i = queue.Dequeue();
            int x = i % width, y = i / width;
            if (x > 0) Seed(i - 1);
            if (x < width - 1) Seed(i + 1);
            if (y > 0) Seed(i - width);
            if (y < height - 1) Seed(i + width);
        }

        int left = width, top = height, right = -1, bottom = -1, kept = 0;
        for (var i = 0; i < count; i++)
        {
            var a = reached[i] ? alpha[i] : 1f;
            if (magenta[i] > 60f && distance[i] < 110f)
            {
                a = Math.Min(a, Clamp01((distance[i] - 40f) / 70f));
            }
            alpha[i] = a;
            if (a > 0f)
            {
                int x = i % width, y = i / width;
                left = Math.Min(left, x);
                right = Math.Max(right, x);
                top = Math.Min(top, y);
                bottom = Math.Max(bottom, y);
                kept++;
            }
        }
        if (right < 0 || kept < count * LeastShare)
        {
            return null;
        }

        var outWidth = right - left + 1;
        var outHeight = bottom - top + 1;
        var pixels = new int[outWidth * outHeight];
        for (var y = 0; y < outHeight; y++)
        for (var x = 0; x < outWidth; x++)
        {
            var i = (top + y) * width + left + x;
            var (r, g, b) = Rgb(argb[i]);
            var spill = Math.Max(magenta[i], 0f) * (1f - alpha[i]) * 0.6f;
            pixels[y * outWidth + x] = Argb(alpha[i] * 255f, r - spill, g, b - spill);
        }
        return new KeyedPicture(pixels, outWidth, outHeight);
    }

    private static (float R, float G, float B) BorderMedian(int[] argb, int width, int height)
    {
        var reds = new List<float>();
        var greens = new List<float>();
        var blues = new List<float>();
        void Add(int i)
        {
            var (r, g, b) = Rgb(argb[i]);
            reds.Add(r);
            greens.Add(g);
            blues.Add(b);
        }
        for (var x = 0; x < width; x++)
        {
            Add(x);
            Add((height - 1) * width + x);
        }
        for (var y = 0; y < height; y++)
        {
            Add(y * width);
            Add(y * width + width - 1);
        }
        return (Median(reds), Median(greens), Median(blues));
    }

    private static float Median(List<float> values)
    {
        values.Sort();
        return values[values.Count / 2];
    }

    private static (float R, float G, float B) Rgb(int pixel) =>
        ((pixel >> 16) & 0xFF, (pixel >> 8) & 0xFF, pixel & 0xFF);

    private static int Argb(float a, float r, float g, float b) =>
        (Byte(a) << 24) | (Byte(r) << 16) | (Byte(g) << 8) | Byte(b);

    private static int Byte(float value) => (int)MathF.Round(Math.Clamp(value, 0f, 255f));

    private static float Clamp01(float value) => Math.Clamp(value, 0f, 1f);
}
