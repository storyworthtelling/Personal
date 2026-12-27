using Codex.BookPaper;
using Codex.Domain.Books;
using SkiaSharp;
using Storyworthtelling.Paper;
using UglyToad.PdfPig;
using UglyToad.PdfPig.Content;
using Xunit;

namespace Codex.Tests.Books;

/// <summary>A scanned book as the reMarkable's own pages, read back out of the document.</summary>
public sealed class BookDocumentTests
{
    private const string Sentence = "The ice came in the second week of the new year, and nobody in the lower town heard it. ";

    private static TextPiece Words(string text) => new(PieceOfText.Words, text);

    private static TextPiece Cites(string note) => new(PieceOfText.Note, note);

    private static TextPiece Verse(int number) => new(PieceOfText.Verse, $"{number}");

    private static BookBlock Paragraph(params TextPiece[] pieces) => new(BlockKind.Paragraph, pieces, 0);

    private static BookNote Note(string id, string mark, params string[] paragraphs) => new(id, mark, [.. paragraphs.Select(text => Paragraph(Words(text)))], 0);

    private static string Many(int times) => string.Concat(Enumerable.Repeat(Sentence, times)).Trim();

    private static byte[] Jpeg(int width, int height)
    {
        using var picture = new SKBitmap(width, height);
        picture.Erase(SKColors.Gray);
        using var data = picture.Encode(SKEncodedImageFormat.Jpeg, 80);
        return data.ToArray();
    }

    private sealed record Read(IReadOnlyList<string> Pages, IReadOnlyList<IReadOnlyList<Word>> Words, int Images);

    private static Read Bind(IReadOnlyList<BookChapter> chapters, BookPictures? pictures = null, TabletBook? book = null)
    {
        using var to = new MemoryStream();
        var count = BookDocument.Write(to, chapters, BookOutline.Of(chapters), book ?? new TabletBook("The Harbor Winter", "Mara Lind"), pictures ?? BookPictures.None);
        using var pdf = PdfDocument.Open(to.ToArray());
        Assert.Equal(count, pdf.NumberOfPages);
        var pages = pdf.GetPages().ToList();
        Assert.All(pages, page => Assert.Equal((RemarkablePage.Width, RemarkablePage.Height), ((float)page.Width, (float)page.Height)));
        // A tab's label runs down the edge, and isn't part of what the page says.
        var words = pages.Select(page => (IReadOnlyList<Word>)[.. page.GetWords().Where(word => word.TextOrientation == TextOrientation.Horizontal)]).ToList();
        return new Read([.. words.Select(page => string.Join(' ', page.Select(word => word.Text)))], words, pages.Sum(page => page.NumberOfImages));
    }

    private static Word Find(Read read, int page, string text) => read.Words[page].First(word => word.Text.StartsWith(text, StringComparison.Ordinal));

    private static readonly BookChapter Freeze = new("7", "The Long Freeze",
    [
        Paragraph(Words("The gulls walked between the boats."), Cites("n31"), Words(" Anneke went down before the bakery opened.")),
        Paragraph(Words("She stood at the end of the mole"), Cites("n32"), Words(" for some time.")),
    ], [Note("n31", "31", "The log gives the date as the ninth."), Note("n32", "32", "The breakwater, not the animal.")]);

    [Fact]
    public void ANoteIsInTheMarginLevelWithItsLine()
    {
        var read = Bind([Freeze]);

        Assert.Equal(3, read.Pages.Count);
        Assert.Contains("Mara Lind", read.Pages[0]);
        Assert.Contains("Contents 7 The Long Freeze", read.Pages[1]);
        var (gulls, log) = (Find(read, 2, "gulls"), Find(read, 2, "log"));
        Assert.True(log.BoundingBox.Left > BookDocument.MarginLeft);
        Assert.InRange(Math.Abs(log.BoundingBox.Bottom - gulls.BoundingBox.Bottom), 0, 4);
        Assert.True(Find(read, 2, "breakwater").BoundingBox.Bottom < log.BoundingBox.Bottom);
        Assert.Contains("The Harbor Winter", read.Pages[2]);
    }

    [Fact]
    public void ANoteTooLongForTheMarginGoesOnBelow()
    {
        var chapter = Freeze with { Notes = [Note("n31", "31", Many(7) + " Last of all."), Freeze.Notes[1]] };

        var read = Bind([chapter]);

        var page = Assert.Single(read.Pages.Skip(2));
        Assert.Contains("Goes on below", page);
        Assert.Contains("31, continued", page);
        Assert.Equal(8, page.Split("lower").Length);
        Assert.True(Find(read, 2, "continued").BoundingBox.Bottom < Find(read, 2, "mole").BoundingBox.Bottom);
    }

    [Fact]
    public void OneLongerThanHalfAPageFinishesAtTheChaptersEndWithNothingLost()
    {
        var chapter = Freeze with { Notes = [Note("n31", "31", Many(20), "A second paragraph of it."), Freeze.Notes[1]] };

        var read = Bind([chapter, new BookChapter("8", "The Thaw", [Paragraph(Words("It went."))], [])]);

        Assert.Contains("At the chapter’s end", read.Pages[2]);
        Assert.Contains("The rest of the notes 31, continued", read.Pages[3]);
        var note = string.Join(' ', read.Pages.Skip(2));
        Assert.Equal(21, note.Split("lower").Length);
        Assert.Contains("A second paragraph of it.", note);
        Assert.Contains("The Thaw", read.Pages[^1]);
    }

    [Fact]
    public void EveryWordOfALongChapterIsThereOnceAndInOrder()
    {
        var said = string.Join(' ', Enumerable.Range(1, 3000).Select(i => $"w{i}"));

        var read = Bind([new BookChapter("", "", [Paragraph(Words(said))], [])]);

        Assert.Equal(Enumerable.Range(1, 3000).Select(i => $"w{i}"), read.Words.Skip(2).SelectMany(page => page).Select(word => word.Text).Where(word => word.StartsWith('w')));
    }

    [Fact]
    public void ABibleHasItsBooksItsReferencesBesideTheirVersesAndItsNotesAfterEachChapter()
    {
        BookChapter Amos(int number, params VerseReferences[] references) => new("", $"Amos {number}",
            [
                new BookBlock(BlockKind.Section, [Words("The Dry Hills")], 0),
                Paragraph(Words("The words of the herdsman. "), Verse(2), Words("And he said that the hills would dry."), Cites("a"), Words(" "), Verse(3), Words("They dried.")),
            ], [Note("a", "a", "Or withered")])
        {
            Group = "Amos",
            Scripture = new ScriptureChapter(29, number, references, [new StudyNote("1:2–3", 2, [Paragraph(Words("The men of the hills kept sheep."))])], [new BookArticle("The Bells", [Paragraph(Words("Every ford had a bell."))])]),
        };

        var read = Bind([Amos(1, new(2, "ch. 7:14"), new(9, "ver. 3")), Amos(2), new BookChapter("", "Maps", [Paragraph(Words("The coast."))], [])]);

        Assert.Contains("Books Amos Maps", read.Pages[1]);
        Assert.Contains("Amos 1 2", read.Pages[2]);
        var chapter = read.Pages[3];
        Assert.Contains("Notes on Amos 1 1:2–3 The men of the hills kept sheep.", chapter);
        Assert.Contains("The Bells Every ford had a bell.", chapter);
        Assert.InRange(Math.Abs(Find(read, 3, "ch.").BoundingBox.Bottom - Find(read, 3, "hills").BoundingBox.Bottom), 0, 25);
        Assert.Contains("ver. 3", chapter);
        Assert.Contains("Or withered", chapter);
    }

    [Fact]
    public void PicturesAndWordsNobodyCouldReadGoInAsTheyAre()
    {
        var map = new Box(0, 0, 900, 600);
        var word = new PagePlace(4, new Box(1, 1, 9, 3));
        var asked = new List<PagePlace>();

        var read = Bind(
            [new BookChapter("", "The Coast", [Paragraph(Words("They sailed for "), new TextPiece(PieceOfText.Cut, "Skarrn", word), Words(" at dawn.")), new BookBlock(BlockKind.Picture, [], 5, map)], [])],
            new BookPictures(place => { asked.Add(place); return Jpeg(80, 20); }, _ => 1000), new TabletBook("Coasts", "", Jpeg(60, 90)));

        Assert.Equal([word, new PagePlace(5, map)], asked);
        Assert.Equal(3, read.Images);
        Assert.Contains("Skarrn", Bind([new BookChapter("", "", [Paragraph(new TextPiece(PieceOfText.Cut, "Skarrn", word))], [])]).Pages[2]);
    }

    [Fact]
    public void AHebrewWordIsTurnedRoundAndAPageWithNothingOnItIsStillAPage()
    {
        var read = Bind([new BookChapter("", "Kindness", [Paragraph(Words("The word is \u05D7\u05B6\u05E1\u05B6\u05D3, loyal love."))], []), new BookChapter("9", "", [], [])]);

        Assert.Contains("loyal love.", read.Pages[2]);
        Assert.DoesNotContain("\u05B6", read.Pages[2]);
        Assert.Equal(4, read.Pages.Count);
    }
}
