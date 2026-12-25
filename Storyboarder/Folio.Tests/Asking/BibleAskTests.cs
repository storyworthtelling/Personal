using Folio.Domain.Asking;
using Folio.Domain.Series;

namespace Folio.Tests.Asking;

public class BibleAskTests
{
    private static readonly Guid First = Guid.NewGuid();
    private static readonly Guid Second = Guid.NewGuid();

    private static SeriesBible Bible() => SeriesBible.Empty
        .WithBook(new SeriesBook(First, "The Glass Road", 1),
            [new BibleFact(BibleKind.Character, "Corvin Hale", ["Corvin"], "", "Master of the north furnace; grey eyes", "eyes grey as cooled glass")])
        .WithBook(new SeriesBook(Second, "The Glassmaker’s Apprentice", 2),
            [new BibleFact(BibleKind.Character, "Corvin Hale", [], "", "Green eyes", "his green eyes narrowed at the kiln"),
             new BibleFact(BibleKind.Setting, "Halvard", [], "", "The guild city", "the bridges of Halvard")]);

    [Fact]
    public void TheBibleIsSentNumberedWithEveryBooksWordsAndQuotes()
    {
        var text = BibleAsk.Text(Bible());

        Assert.Contains("[1] Character: Corvin Hale (also Corvin)", text);
        Assert.Contains("The Glass Road (book 1): Master of the north furnace; grey eyes — “eyes grey as cooled glass”", text);
        Assert.Contains("The Glassmaker’s Apprentice (book 2): Green eyes — “his green eyes narrowed at the kiln”", text);
        Assert.Contains("[2] Setting: Halvard", text);
    }

    [Fact]
    public void ACorrectionIsSentAsTheOwnersWord()
    {
        var text = BibleAsk.Text(Bible().Correct(BibleKind.Character, "Corvin Hale", "Grey eyes, always"));

        Assert.Contains("The author’s correction, which wins: Grey eyes, always", text);
    }

    [Fact]
    public void AnAnswerKeepsOnlyEvidenceTheBibleHoldsAndNamesItsEntry()
    {
        var reply = "{\"answer\": \"Grey in book 1, green in book 2. Book 1 is canon.\", \"found\": true, \"entry\": 1, " +
                    "\"evidence\": [{\"entry\": 1, \"book\": \"The Glass Road\", \"quote\": \"eyes grey as cooled glass\"}, " +
                    "{\"entry\": 1, \"book\": \"The Glass Road\", \"quote\": \"a quote nobody wrote\"}, " +
                    "{\"entry\": 9, \"book\": \"Nowhere\", \"quote\": \"the bridges of Halvard\"}]}";

        var answer = BibleAsk.Parse(reply, Bible());

        Assert.True(answer.Found);
        Assert.Equal("Corvin Hale", answer.Entry?.Name);
        var evidence = Assert.Single(answer.Evidence);
        Assert.Equal(("The Glass Road", "eyes grey as cooled glass"), (evidence.Book, evidence.Quote));
    }

    [Fact]
    public void AnAnswerTheBibleDoesNotHoldSaysSo()
    {
        var answer = BibleAsk.Parse("{\"answer\": \"The bible doesn’t say.\", \"found\": false, \"evidence\": []}", Bible());

        Assert.False(answer.Found);
        Assert.Null(answer.Entry);
    }

    [Fact]
    public void AnUnreadableReplyIsAFailure()
    {
        Assert.Throws<InvalidOperationException>(() => BibleAsk.Parse("no idea", Bible()));
    }

    [Fact]
    public void TheInstructionHoldsTheAnswerToTheBible()
    {
        var instruction = BibleAsk.Instruction;

        Assert.Contains("only from the series bible", instruction);
        Assert.Contains("\"found\": false", instruction);
    }
}
