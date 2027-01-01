using Codex.BookPaper;
using Codex.Domain.Books;
using Foreword.Domain.Reading;
using SkiaSharp;
using Storyworthtelling.Paper;
using Storyworthtelling.Paper.Binder;
using Storyworthtelling.Time;

namespace Foreword.Infrastructure.Pdf;

/// <summary>A page of the interlinear, ready to draw.</summary>
/// <param name="Opens">The verses that begin on it, with how far down.</param>
internal sealed record InterlinearPage(Action<SKCanvas> Draw, IReadOnlyList<PrintedLine> Lines, IReadOnlyList<PrintedBlock> Blocks, IReadOnlyDictionary<int, float> Opens);

/// <summary>
/// Sets a chapter in its own languages (the owner's approved boards): each verse in Hebrew, read from the right, then in the
/// Septuagint's Greek, or in the New Testament's alone, and under every word how it sounds, its English, its dictionary form
/// and its grammar. Then lines for the owner's translation, with what they have written there before. A verse carries on over
/// the page only at the end of a row, and its lines are never parted.
/// </summary>
internal static class InterlinearPages
{
    // In the tablet's own points, as a scanned book is set.
    private const float HebrewSize = 15;
    private const float GreekSize = 12;
    private const float HebrewUnder = 8.3f;
    private const float GreekUnder = 7.6f;
    private const float SoundSize = 7.3f;
    private const float EnglishSize = 7.9f;
    private const float GrammarSize = 6.8f;
    private const float HeadingSize = 11;
    private const float NoticeSize = 9;

    private const float HebrewLine = 20;
    private const float GreekLine = 16;
    private const float SoundLine = 9.5f;
    private const float EnglishLine = 10;
    private const float UnderLine = 10.5f;
    private const float GrammarLine = 9;
    private const float HeadingLine = 17;
    private const float BetweenWords = 7.1f;
    private const float BetweenRows = 5.6f;
    private const float BetweenVerses = 12;

    /// <summary>A line to write on, as tall as handwriting on the tablet.</summary>
    public const float WritingLine = 22;

    private const float BelowTheLast = 7; // for the tail of a letter
    private const float RuleWidth = 0.6f;

    private static readonly float RowTall = SoundLine + EnglishLine + UnderLine + GrammarLine;

    /// <summary>A word with what prints under it, and how wide the widest of them is.</summary>
    private sealed record Set(InterlinearWord Word, int Nth, ShapedWord Script, ShapedWord Lemma, float Width);

    public static IReadOnlyList<InterlinearPage> SetPages(TranslationChapter chapter, IReadOnlyList<PenNote> notes)
    {
        var marks = PenNote.For(notes, PenKind.Interlinear, "", chapter.Text.Book, chapter.Text.Chapter).ToLookup(note => note.At);
        var setter = new Setter(chapter.Text, marks);
        if (chapter.Unread)
        {
            setter.Notice("What you’ve translated couldn’t be opened this morning, so it isn’t printed here. It’s still in your Drive.");
        }

        foreach (var verse in chapter.Text.Verses)
        {
            setter.Verse(verse, chapter.Of(verse.Verse));
        }

        return setter.Pages();
    }

    /// <summary>How many lines a verse's block needs: room for its translation, and a line more once the owner has reached the last.</summary>
    internal static int LinesFor(InterlinearVerse verse, VerseTranslation? written)
    {
        var most = (int)((BookDocument.Column - HeadingLine - BelowTheLast) / WritingLine) - 1;
        var down = written?.Strokes.SelectMany(stroke => stroke.Points).Select(point => point.Y).DefaultIfEmpty(0).Max() ?? 0;
        var reached = (int)Math.Ceiling((down - BelowTheLast) / WritingLine);
        return Math.Min(most, Math.Max(verse.Lines, reached + 1));
    }

    internal static List<InkLine> InkOf(IEnumerable<PenStroke> strokes) => [.. strokes.Select(stroke => new InkLine(
        [.. stroke.Points.Select(point => new SKPoint(point.X, point.Y))], stroke.Width, new SKColor(stroke.Color).WithAlpha(byte.MaxValue), stroke.IsHighlighter))];

    private sealed class Setter(InterlinearChapter chapter, ILookup<WordPlace, PenNote> marks)
    {
        private readonly ScriptLettering hebrew = ScriptLettering.Hebrew(HebrewSize);
        private readonly ScriptLettering greek = ScriptLettering.Greek(GreekSize);
        private readonly ScriptLettering hebrewUnder = ScriptLettering.Hebrew(HebrewUnder);
        private readonly ScriptLettering greekUnder = ScriptLettering.Greek(GreekUnder);
        private readonly SKFont sound = Font(EmbeddedTypefaces.SansRegular, SoundSize);
        private readonly SKFont english = Font(EmbeddedTypefaces.SansSemibold, EnglishSize);
        private readonly SKFont grammar = Font(EmbeddedTypefaces.SansRegular, GrammarSize);
        private readonly SKFont heading = Font(EmbeddedTypefaces.SerifSemibold, HeadingSize);
        private readonly SKFont notice = Font(EmbeddedTypefaces.SansRegular, NoticeSize);

        private readonly List<InterlinearPage> done = [];
        private List<Action<SKCanvas>> drawn = [];
        private List<PrintedLine> lines = [];
        private List<PrintedBlock> blocks = [];
        private Dictionary<int, float> opens = [];
        private float down;

        public IReadOnlyList<InterlinearPage> Pages()
        {
            if (drawn.Count > 0)
            {
                EndPage();
            }

            return done;
        }

        public void Notice(string text)
        {
            foreach (var line in SkiaText.Wrap(notice, text, BookDocument.Width))
            {
                Say(line, notice, BookDocument.Left, NoticeSize, SheetFrame.InkSoft);
                down += NoticeSize * 1.4f;
            }

            down += BetweenRows;
        }

        public void Verse(InterlinearVerse verse, VerseTranslation? written)
        {
            var place = BibleCanon.Books[chapter.Book].Verses.Count == 1 ? Quantities.Number(verse.Verse) : $"{Quantities.Number(chapter.Chapter)}:{Quantities.Number(verse.Verse)}";
            var rows = Rows(verse.Hebrew, 0, hebrew, hebrewUnder).Select(row => (Row: row, IsHebrew: true))
                .Concat(Rows(verse.Greek, verse.Hebrew.Count, greek, greekUnder).Select(row => (Row: row, IsHebrew: false))).ToList();
            Need(HeadingLine + Tall(rows[0].IsHebrew));
            opens[verse.Verse] = BookDocument.Top + down;
            Heading(place);
            foreach (var (row, isHebrew) in rows)
            {
                if (!Fits(Tall(isHebrew)))
                {
                    EndPage();
                    Heading($"{place}, continued");
                }

                Row(row, isHebrew, verse.Verse);
            }

            var count = LinesFor(verse, written);
            var tall = count * WritingLine + BelowTheLast;
            if (!Fits(tall))
            {
                EndPage();
                Heading($"{place}, continued");
            }

            Write(verse.Verse, count, tall, written);
            down += tall + BetweenVerses;
        }

        private static float Tall(bool isHebrew) => (isHebrew ? HebrewLine : GreekLine) + RowTall + BetweenRows;

        private bool Fits(float tall) => down + tall <= BookDocument.Column;

        private void Need(float tall)
        {
            if (!Fits(tall))
            {
                EndPage();
            }
        }

        private void EndPage()
        {
            var drawing = drawn;
            done.Add(new InterlinearPage(canvas => drawing.ForEach(draw => draw(canvas)), lines, blocks, opens));
            (drawn, lines, blocks, opens, down) = ([], [], [], [], 0);
        }

        private void Heading(string text)
        {
            Say(text, heading, BookDocument.Left, HeadingSize + 1, PageFurniture.Signature.Deep);
            down += HeadingLine;
        }

        private List<List<Set>> Rows(IReadOnlyList<InterlinearWord> words, int before, ScriptLettering script, ScriptLettering under)
        {
            var rows = new List<List<Set>>();
            var width = 0f;
            for (var i = 0; i < words.Count; i++)
            {
                var (word, shaped, lemma) = (words[i], script.Shape(words[i].Text), under.Shape(words[i].Lemma));
                var wide = new[] { shaped.Width, lemma.Width, sound.MeasureText(word.Sound), english.MeasureText(word.English), grammar.MeasureText(word.Grammar) }.Max();
                if (rows.Count == 0 || width + BetweenWords + wide > BookDocument.Width)
                {
                    rows.Add([]);
                    width = -BetweenWords;
                }

                rows[^1].Add(new Set(word, before + i + 1, shaped, lemma, wide));
                width += BetweenWords + wide;
            }

            return rows;
        }

        private void Row(List<Set> row, bool isHebrew, int verse)
        {
            var (script, under, line) = isHebrew ? (hebrew, hebrewUnder, HebrewLine) : (greek, greekUnder, GreekLine);
            var top = BookDocument.Top + down;
            var baseline = line * 0.78f;
            var x = isHebrew ? BookDocument.Right : BookDocument.Left;
            var words = new List<PrintedWord>();
            foreach (var word in row)
            {
                var left = isHebrew ? x - word.Width : x;
                var middle = left + word.Width / 2;
                Shaped(word.Script, middle, top + baseline, SheetFrame.Ink);
                var at = top + line;
                Centered(word.Word.Sound, sound, middle, at + SoundSize, SheetFrame.InkSoft);
                at += SoundLine;
                Centered(word.Word.English, english, middle, at + EnglishSize, SheetFrame.Ink);
                at += EnglishLine;
                Shaped(word.Lemma, middle, at + UnderLine * 0.78f, SheetFrame.Ink);
                at += UnderLine;
                Centered(word.Word.Grammar, grammar, middle, at + GrammarSize, SheetFrame.InkSoft);
                words.Add(new PrintedWord(left, left + word.Width, verse, word.Nth));
                foreach (var mark in marks[new WordPlace(verse, word.Nth)])
                {
                    Ink(mark.Strokes, left, top + baseline);
                }

                x = isHebrew ? left - BetweenWords : left + word.Width + BetweenWords;
            }

            var tall = line + RowTall;
            lines.Add(new PrintedLine(top, tall, baseline, BookDocument.Right + 1, chapter.Book, chapter.Chapter, 0,
                new WordPlace(verse, row[0].Nth), PenPlaces.Verse(chapter.Book, chapter.Chapter, verse), words));
            down += tall + BetweenRows;
        }

        private void Write(int verse, int count, float tall, VerseTranslation? written)
        {
            var top = BookDocument.Top + down;
            blocks.Add(new PrintedBlock(chapter.Book, chapter.Chapter, verse, BookDocument.Left, top, BookDocument.Right, top + tall));
            drawn.Add(canvas =>
            {
                using var rule = new SKPaint { Color = SheetFrame.InkMuted, StrokeWidth = RuleWidth, IsStroke = true, IsAntialias = true };
                for (var i = 1; i <= count; i++)
                {
                    canvas.DrawLine(BookDocument.Left, top + i * WritingLine, BookDocument.Right, top + i * WritingLine, rule);
                }
            });
            if (written is not null)
            {
                Ink(written.Strokes, BookDocument.Left, top);
            }
        }

        // As it was written, where it was.
        private void Ink(IEnumerable<PenStroke> strokes, float left, float top)
        {
            var ink = InkOf(strokes);
            drawn.Add(canvas => ink.ForEach(line => BookDocument.Draw(canvas, line, left, top, 1)));
        }

        private void Centered(string text, SKFont font, float middle, float baseline, SKColor color)
        {
            var left = middle - font.MeasureText(text) / 2;
            drawn.Add(canvas => BookDocument.Say(canvas, text, left, baseline, font, color));
        }

        private void Say(string text, SKFont font, float left, float drop, SKColor color)
        {
            var baseline = BookDocument.Top + down + drop;
            drawn.Add(canvas => BookDocument.Say(canvas, text, left, baseline, font, color));
        }

        private void Shaped(ShapedWord word, float middle, float baseline, SKColor color)
        {
            if (word.Glyphs is { } glyphs)
            {
                drawn.Add(canvas =>
                {
                    using var paint = new SKPaint { Color = color, IsAntialias = true };
                    canvas.DrawText(glyphs, middle - word.Width / 2, baseline, paint);
                });
            }
        }

        private static SKFont Font(SKTypeface face, float size) => new(face, size) { Edging = SKFontEdging.Antialias, Subpixel = true };
    }
}
