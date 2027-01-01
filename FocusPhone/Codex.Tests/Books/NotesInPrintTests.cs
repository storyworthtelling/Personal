using Codex.Domain.Books;
using Xunit;

namespace Codex.Tests.Books;

/// <summary>What is a note and what only looks like one, each from something a real printed page does. All words are invented.</summary>
public sealed class NotesInPrintTests
{
    private const double Small = Typesetter.Body * 0.78;
    private const string Harbor = "The harbor had been frozen since the first week of the year and nobody on the front could say when it would open again, though the chandler had his own ideas.";
    private const string Boats = "Mara counted the boats from the window of the net loft, eleven of them, and wrote the number down in the book where her father had always written it.";
    private const string Ropes = "In the rope sheds the men sat round the stove and told each other the winters they remembered, each one colder than the one the last man had told.";

    private static Typesetter Headed() => new Typesetter().Head("THE HARBOR WINTER", "MARA LIND");

    private static ScannedBook Made(params Typesetter[] pages)
    {
        var plain = Headed().Paragraph(Harbor, 0).Paragraph(Boats).Paragraph(Ropes).Paragraph(Harbor).Paragraph(Boats);
        return BookMaker.Make([.. pages.Select(page => page.Page()), plain.Folio(90).Page(), plain.Folio(91).Page()]);
    }

    private static List<BookNote> Notes(ScannedBook book) => book.Chapters.SelectMany(chapter => chapter.Notes).ToList();

    private static string TextOf(ScannedBook book) => string.Join('\n', book.Chapters.SelectMany(chapter => chapter.Blocks).Select(block => block.Text));

    [Fact]
    public void AnOpenBooksPrintShrinksTowardItsFootAndThatIsNoNote()
    {
        var page = Headed();
        var size = Typesetter.Body;
        foreach (var line in Enumerable.Range(0, 26))
        {
            page.Line(line == 20 ? "2. The keeper rang the bell for the second time that winter," : "and the men on the front heard it and came out of the sheds,", 0, size);
            size *= 0.985;
        }

        var book = Made(page);

        Assert.Empty(Notes(book));
        Assert.Empty(book.Doubts);
        Assert.Contains("2. The keeper rang", TextOf(book));
    }

    [Fact]
    public void TheVerseNumbersOfAPassageStayInTheTextAndAreAskedAboutByNobody()
    {
        var passage = Headed().Paragraph("^21^Now the frost was hard in the hills. ^’^And the keeper went up to the bell. ^23^He rang it three times, ^4^and the men came out of the sheds. ^25^Nobody spoke.", 0).Paragraph(Boats);
        var noted = Headed().Paragraph(Harbor.Replace("year", "year^1^"), 0).Paragraph(Ropes).Foot("^1^ The log of the harbor master gives the third of January.");

        var book = Made(passage, noted);

        Assert.Empty(book.Doubts);
        Assert.Single(Notes(book));
        Assert.Contains("²¹Now the frost was hard in the hills. ²²And the keeper went up to the bell. ²³He rang it three times, ²⁴and the men came out of the sheds. ²⁵Nobody spoke.", TextOf(book));
    }

    [Fact]
    public void MarksWhoseNotesWereNeverScannedStayWhereTheyStand()
    {
        var page = Headed().Paragraph(Harbor.Replace("year", "year^21^").Replace("again,", "again,^22^"), 0).Paragraph(Boats.Replace("loft,", "loft,^23^")).Paragraph(Ropes.Replace("stove", "stove^24^"));

        var text = TextOf(Made(page));

        Assert.Contains("year²¹ and", text);
        Assert.Contains("loft,²³ eleven", text);
    }

    [Fact]
    public void TwoShortNotesMayShareALine()
    {
        var page = Headed().Paragraph(Harbor.Replace("year", "year^1^"), 0).Paragraph(Boats.Replace("loft,", "loft,^2^")).At(1380)
            .Line("^2^The same, p. 9.", 400, Small).At(1380).Line("^1^Harbor log, p. 4.", 20, Small);

        var book = Made(page);

        Assert.Equal([("1", "Harbor log, p. 4."), ("2", "The same, p. 9.")], Notes(book).Select(note => (note.Mark, note.Text)));
        Assert.Empty(book.Doubts);
    }

    [Fact]
    public void ANoteThatLostItsOwnMarkIsKnownByTheOneBesideIt()
    {
        var page = Headed().Paragraph(Harbor.Replace("year", "year^1^"), 0).Paragraph(Boats.Replace("loft,", "loft,^2^")).At(1380)
            .Line("Harbor log, p. 4.", 20, Small).At(1380).Line("^2^The same, p. 9.", 400, Small);

        Assert.Equal([("1", "Harbor log, p. 4."), ("2", "The same, p. 9.")], Notes(Made(page)).Select(note => (note.Mark, note.Text)));
    }

    [Fact]
    public void ANotesSecondLineMayOpenWithAFigureOfItsOwn()
    {
        var page = Headed().Paragraph(Harbor.Replace("year", "year^60^"), 0).Paragraph(Boats).At(1340)
            .Line("60. See the harbor log, and the keeper’s books for both winters;", 0, Small).Line("1 Reed 4, where it is told again.", 25, Small);

        var note = Assert.Single(Notes(Made(page)));

        Assert.Equal("60", note.Mark);
        Assert.EndsWith("both winters; 1 Reed 4, where it is told again.", note.Text);
    }

    [Fact]
    public void QuestionsUnderTheirOwnHeadingAreNoNotes()
    {
        var page = Headed().Paragraph(Harbor, 0).Paragraph(Boats).Centered("QUESTIONS FOR THE LONG EVENINGS", Small, 60)
            .Line("1. Why did the keeper ring the bell three times that night?", 20, Typesetter.Body * 0.95, 20).Line("2. Who counted the boats before Mara did, and where?", 20, Typesetter.Body * 0.95, 20);

        var book = Made(page);

        Assert.Empty(Notes(book));
        Assert.Contains("1. Why did the keeper", TextOf(book));
    }

    [Fact]
    public void APassageInSmallerTypeUnderItsHeadingIsNoNote()
    {
        var page = Headed().Paragraph(Harbor, 0).Paragraph(Boats).Paragraph(Ropes).Centered("THE KEEPER’S BOOK 1.1–2", Typesetter.Body, 50)
            .Line("The frost comes down", 20, Small, 10).Paragraph("^1^Let me tell you, all of you on the front, about the bell which I rang for you. You heard it, and you came, ^2^and you were warm.", 30, Small, 30);

        var book = Made(page);

        Assert.Empty(Notes(book));
        Assert.Contains("Let me tell you", TextOf(book));
    }
}
