using System.Globalization;
using System.Text;
using Codex.Domain.Books;
using SkiaSharp;

namespace Codex.BookPaper;

/// <summary>A kind of lettering: its face, its color, and how far it stands above the line.</summary>
internal sealed record Hand(SKFont Font, SKColor Color, float Rise = 0);

/// <summary>A run in one hand, or a word nobody could read, as the page has it.</summary>
/// <param name="Cite">The note cited here, when it is a note's mark.</param>
/// <param name="Verse">The verse, when it is a verse's number.</param>
internal sealed record Run(string Text, SKFont Font, SKColor Color, float Rise, float Width, SKImage? Picture = null, string? Cite = null, int? Verse = null);

/// <summary>What is never parted between two lines.</summary>
/// <param name="Spaced">Whether a space stands before it, when it isn't the first on its line.</param>
internal sealed record Word(IReadOnlyList<Run> Runs, bool Spaced, bool EndsLine = false)
{
    public float Width { get; } = Runs.Sum(run => run.Width);

    public bool RightToLeft { get; } = Runs.Any(run => BookLettering.IsHebrew(run.Text));
}

/// <param name="From">The first of its words, by its place among the paragraph's.</param>
internal readonly record struct Line(int From, int To, float Indent);

/// <summary>
/// Turns a book's text into words the page can set. A letter the page's own face lacks, such as Hebrew, is borrowed from
/// the phone's. The tablet edition has no joined or pointed lettering, so a Hebrew word is set without its points; the epub
/// keeps them.
/// </summary>
/// <param name="picture">Cuts a place out of its page as a JPEG, or null when it can't.</param>
internal sealed class BookLettering(Func<PagePlace, byte[]?> picture)
{
    private const float PictureTall = 1.3f;
    private const int WidthsHeld = 20_000;

    private readonly Dictionary<(SKFont, string), float> widths = [];
    private readonly Dictionary<(SKTypeface, int), SKTypeface> faces = [];
    private readonly Dictionary<(SKFont, SKTypeface), SKFont> borrowed = [];

    public static bool IsHebrew(string text) => text.Any(letter => letter is (>= '\u0590' and < '\u0600') or (>= '\uFB1D' and < '\uFB50'));

    public float Space(SKFont font) => Measure(" ", font);

    public float Measure(string text, SKFont font)
    {
        if (!widths.TryGetValue((font, text), out var width))
        {
            if (widths.Count >= WidthsHeld)
            {
                widths.Clear();
            }
            widths[(font, text)] = width = font.MeasureText(text);
        }
        return width;
    }

    /// <summary>A paragraph's words.</summary>
    /// <param name="text">The hand it is set in.</param>
    /// <param name="room">The longest line there is; a word longer than that is cut.</param>
    /// <param name="mark">The mark to print for a note, or null for one that isn't there.</param>
    public List<Word> Words(IEnumerable<TextPiece> pieces, Hand text, float room, Hand? raised = null, Func<string, string?>? mark = null)
    {
        var words = new List<Word>();
        var runs = new List<Run>();
        var spaced = false;

        void End(bool line = false)
        {
            if (runs.Count > 0 || line)
            {
                words.Add(new Word([.. runs], spaced, line));
                runs.Clear();
                spaced = false;
            }
        }

        foreach (var piece in pieces)
        {
            switch (piece.Kind)
            {
                case PieceOfText.Words:
                    var said = new StringBuilder();
                    foreach (var letter in piece.Value)
                    {
                        if (letter is ' ' or '\n' or '\t' or '\r')
                        {
                            Add(said);
                            End();
                            spaced = true;
                            continue;
                        }
                        if (char.IsControl(letter))
                        {
                            continue;
                        }
                        said.Append(letter);
                        // A line may end after a dash.
                        if (letter == '—' || (letter is '-' or '–' && said.Length > 1))
                        {
                            Add(said);
                            End();
                        }
                    }
                    Add(said);
                    break;
                case PieceOfText.LineEnd:
                    End(line: true);
                    break;
                case PieceOfText.Cut:
                    if (piece.Place is { } place && picture(place) is { Length: > 0 } jpeg && SKImage.FromEncodedData(jpeg) is { Height: > 0 } cut)
                    {
                        runs.Add(new Run(piece.Value, text.Font, text.Color, 0, Math.Min(room, cut.Width * text.Font.Size * PictureTall / cut.Height), cut));
                    }
                    else
                    {
                        Add(new StringBuilder(piece.Value.Trim()));
                    }
                    break;
                case PieceOfText.Verse when raised is not null:
                    // A verse begins a new word, and its number goes with the word after it.
                    if (runs.Count > 0)
                    {
                        End();
                        spaced = true;
                    }
                    runs.Add(In(raised, piece.Value + "\u2009") with { Verse = int.TryParse(piece.Value, NumberStyles.None, CultureInfo.InvariantCulture, out var verse) ? verse : null });
                    break;
                case PieceOfText.Note when raised is not null && mark?.Invoke(piece.Value) is { } printed:
                    // It goes with the word before it, even across the end of a piece.
                    if (runs.Count == 0 && !spaced && words.Count > 0 && !words[^1].EndsLine)
                    {
                        (var last, spaced) = (words[^1], words[^1].Spaced);
                        words.RemoveAt(words.Count - 1);
                        runs.AddRange(last.Runs);
                    }
                    runs.Add(In(raised, printed) with { Cite = piece.Value });
                    break;
            }
        }
        End();
        return words;

        Run In(Hand hand, string letters) => new(letters, hand.Font, hand.Color, hand.Rise, Measure(letters, hand.Font));

        void Add(StringBuilder letters)
        {
            foreach (var (part, font) in Faces(letters.ToString(), text.Font))
            {
                var set = part;
                // Only a scrap of a bad reading is ever this long.
                while (set.Length > 1 && Measure(set, font) > room)
                {
                    var most = Math.Max(1, font.BreakText(set, room));
                    if (most < set.Length && char.IsLowSurrogate(set[most]))
                    {
                        most++;
                    }
                    End();
                    runs.Add(new Run(set[..most], font, text.Color, text.Rise, Measure(set[..most], font)));
                    End();
                    set = set[most..];
                }
                if (set.Length > 0)
                {
                    runs.Add(new Run(set, font, text.Color, text.Rise, Measure(set, font)));
                }
            }
            letters.Clear();
        }
    }

    /// <summary>A paragraph's lines.</summary>
    /// <param name="first">How far the first line is set in.</param>
    /// <param name="turned">How far a line turned over is set in, as in a poem.</param>
    public List<Line> Wrap(IReadOnlyList<Word> words, int from, float room, SKFont font, float first = 0, float turned = 0)
    {
        var lines = new List<Line>();
        var space = Space(font);
        var (start, indent) = (from, first);
        var used = indent;
        for (var i = from; i < words.Count; i++)
        {
            var width = words[i].Runs.Count == 0 ? 0 : (i > start && words[i].Spaced ? space : 0) + words[i].Width;
            if (i > start && used + width > room + 0.01f)
            {
                lines.Add(new Line(start, i, indent));
                (start, indent) = (i, turned);
                (used, width) = (indent, words[i].Width);
            }
            used += width;
            if (words[i].EndsLine)
            {
                lines.Add(new Line(start, i + 1, indent));
                (start, indent, used) = (i + 1, 0, 0);
            }
        }
        if (start < words.Count)
        {
            lines.Add(new Line(start, words.Count, indent));
        }
        return lines;
    }

    /// <summary>How wide a line comes out.</summary>
    public float WidthOf(IReadOnlyList<Word> words, Line line, SKFont font) => Placed(words, line, font).Sum(run => run.Gap + run.Run.Width);

    /// <summary>Where each word of a line stands: its place among the paragraph's words, its left and its right, from the line's own left.</summary>
    public IReadOnlyList<(int Word, float Left, float Right)> Places(IReadOnlyList<Word> words, Line line, SKFont font)
    {
        var places = new List<(int Word, float Left, float Right)>();
        var x = line.Indent;
        foreach (var (run, gap, word) in Placed(words, line, font))
        {
            x += gap;
            if (places.Count > 0 && places[^1].Word == word)
            {
                places[^1] = places[^1] with { Right = x + run.Width };
            }
            else
            {
                places.Add((word, x, x + run.Width));
            }
            x += run.Width;
        }
        return places;
    }

    /// <summary>Where each note cited on a line has its mark: its left and right, from the line's own left.</summary>
    public IEnumerable<(string Note, float Left, float Right)> Cites(IReadOnlyList<Word> words, Line line, SKFont font)
    {
        var x = line.Indent;
        foreach (var (run, gap, _) in Placed(words, line, font))
        {
            x += gap;
            if (run.Cite is { } note)
            {
                yield return (note, x, x + run.Width);
            }
            x += run.Width;
        }
    }

    public void Draw(SKCanvas canvas, IReadOnlyList<Word> words, Line line, float left, float baseline, SKFont font)
    {
        var x = left + line.Indent;
        var said = new StringBuilder();
        var from = x;
        Run? hand = null;
        void Say()
        {
            if (hand is not null && said.Length > 0)
            {
                using var paint = new SKPaint { Color = hand.Color, IsAntialias = true };
                canvas.DrawText(said.ToString(), from, baseline - hand.Rise, hand.Font, paint);
            }
            said.Clear();
            hand = null;
        }

        // What is in one hand goes down as one string, so it is found again as it reads.
        foreach (var (run, gap, _) in Placed(words, line, font))
        {
            var same = hand is not null && run.Picture is null && ReferenceEquals(run.Font, hand.Font) && run.Color == hand.Color && run.Rise == hand.Rise;
            if (!same)
            {
                Say();
            }
            x += gap;
            if (run.Picture is { } cut)
            {
                var tall = run.Width * cut.Height / cut.Width;
                canvas.DrawImage(cut, new SKRect(x, baseline + run.Font.Size * 0.28f - tall, x + run.Width, baseline + run.Font.Size * 0.28f), new SKSamplingOptions(SKFilterMode.Linear));
            }
            else
            {
                if (hand is null)
                {
                    (hand, from) = (run, x);
                }
                else if (gap > 0)
                {
                    said.Append(' ');
                }
                said.Append(run.Text);
            }
            x += run.Width;
        }
        Say();
    }

    // Hebrew words standing together read from the right.
    private IEnumerable<(Run Run, float Gap, int Word)> Placed(IReadOnlyList<Word> words, Line line, SKFont font)
    {
        var space = Space(font);
        for (var i = line.From; i < line.To;)
        {
            var together = 1;
            while (words[i].RightToLeft && i + together < line.To && words[i + together].RightToLeft)
            {
                together++;
            }
            for (var j = 0; j < together; j++)
            {
                var word = words[i + together - 1 - j];
                var gap = i + j > line.From && words[i + j].Spaced ? space : 0;
                foreach (var run in word.Runs)
                {
                    yield return (run, gap, i + together - 1 - j);
                    gap = 0;
                }
            }
            i += together;
        }
    }

    // The word in as many faces as it takes, a Hebrew part turned round to be drawn from the left.
    private IEnumerable<(string Text, SKFont Font)> Faces(string word, SKFont font)
    {
        if (word.Length == 0)
        {
            yield break;
        }
        if (IsHebrew(word))
        {
            word = Turned(word);
        }
        var part = new StringBuilder();
        var held = font;
        foreach (var rune in word.EnumerateRunes())
        {
            var next = FaceFor(rune, font);
            if (!ReferenceEquals(next, held) && part.Length > 0)
            {
                yield return (part.ToString(), held);
                part.Clear();
            }
            held = next;
            part.Append(rune.ToString());
        }
        yield return (part.ToString(), held);
    }

    // Without its points, and turned round. A stop or a bracket at either end belongs to the sentence, and stays where it is.
    private static string Turned(string word)
    {
        static bool Hebrew(char letter) => IsHebrew(letter.ToString());
        var letters = word.Where(letter => letter is not (>= '\u0591' and <= '\u05C7') || letter is '\u05BE' or '\u05C0' or '\u05C3').ToArray();
        var (from, to) = (Array.FindIndex(letters, Hebrew), Array.FindLastIndex(letters, Hebrew));
        if (from >= 0)
        {
            Array.Reverse(letters, from, to - from + 1);
        }
        return new string(letters);
    }

    private SKFont FaceFor(Rune rune, SKFont font)
    {
        // Both of the page's faces have every letter of these.
        if (rune.Value < 0x250)
        {
            return font;
        }
        if (!faces.TryGetValue((font.Typeface, rune.Value), out var face))
        {
            face = font.Typeface.GetGlyph(rune.Value) != 0 ? font.Typeface : SKFontManager.Default.MatchCharacter(rune.Value) ?? font.Typeface;
            faces[(font.Typeface, rune.Value)] = face;
        }
        if (ReferenceEquals(face, font.Typeface))
        {
            return font;
        }
        if (!borrowed.TryGetValue((font, face), out var other))
        {
            borrowed[(font, face)] = other = new SKFont(face, font.Size) { Edging = font.Edging, Subpixel = true };
        }
        return other;
    }
}
