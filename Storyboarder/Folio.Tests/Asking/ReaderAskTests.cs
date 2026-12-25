using Folio.Domain.Asking;
using Folio.Domain.Reading;

namespace Folio.Tests.Asking;

public class ReaderAskTests
{
    private static readonly Persona Agent = PersonaCatalogue.Readers.First(p => p.ReaderName == "Hugo Hook");
    private const string Manuscript = "Chapter 1\n\nThe furnace had been cold for nine days when Wren came back.\nShe set her palm against the iron.";

    [Fact]
    public void TheConversationReplaysTheReviewThenEveryEarlierQuestionThenTheNewOne()
    {
        var earlier = new AskedTurn("Is the opening slow?", new ReaderAnswer("No.", []), DateTimeOffset.UnixEpoch);

        var turns = ReaderAsk.Conversation("Could I sell it?", "{\"verdict\":\"yes\"}", [earlier], "Would chapter one get a request?");

        Assert.Equal(["user", "assistant", "user", "assistant", "user"], turns.Select(t => t.Role));
        Assert.Equal("Could I sell it?", turns[0].Text);
        Assert.Equal("{\"verdict\":\"yes\"}", turns[1].Text);
        Assert.StartsWith("Is the opening slow?", turns[2].Text);
        Assert.Contains("Would chapter one get a request?", turns[4].Text);
        Assert.Contains("\"answer\"", turns[4].Text);
    }

    [Fact]
    public void AnEarlierAnswerIsReplayedAsTheReaderGaveIt()
    {
        var earlier = new AskedTurn("Q", new ReaderAnswer("Cut the charter.", [new AskedQuote("The Charter of", "Chapter 1")]), DateTimeOffset.UnixEpoch);

        var turns = ReaderAsk.Conversation("brief", "review", [earlier], "next");

        Assert.Contains("Cut the charter.", turns[3].Text);
        Assert.Contains("The Charter of", turns[3].Text);
    }

    [Fact]
    public void AReplyIsReadAsAnAnswerWithItsQuotes()
    {
        var answer = ReaderAsk.Parse("Here: {\"answer\": \"Yes, by the last page.\", \"quotes\": [{\"text\": \"cold for nine days\", \"chapter\": \"Chapter 1\"}]}");

        Assert.Equal("Yes, by the last page.", answer.Answer);
        Assert.Equal("cold for nine days", Assert.Single(answer.Quotes).Text);
    }

    [Fact]
    public void AReplyWithNoAnswerIsAFailureNotAnEmptyLetter()
    {
        Assert.Throws<InvalidOperationException>(() => ReaderAsk.Parse("{\"answer\": \"  \"}"));
        Assert.Throws<InvalidOperationException>(() => ReaderAsk.Parse("I couldn't say."));
    }

    [Fact]
    public void AQuoteTheBookDoesNotHoldIsDropped()
    {
        var answer = new ReaderAnswer("Yes.", [
            new AskedQuote("The  furnace had been cold", "Chapter 1"),
            new AskedQuote("a line nobody wrote", "Chapter 2"),
        ]);

        var checkedAnswer = ReaderAsk.Checked(answer, Manuscript);

        Assert.Equal("The  furnace had been cold", Assert.Single(checkedAnswer.Quotes).Text);
    }

    [Fact]
    public void TheBookStaysOpenAnHourAfterTheLastQuestionToAnyReader()
    {
        var asked = new DateTimeOffset(2026, 12, 14, 15, 10, 0, TimeSpan.Zero);

        Assert.Equal(asked.AddHours(1), ReaderAsk.OpenUntil([asked.AddMinutes(-30), asked]));
        Assert.Null(ReaderAsk.OpenUntil([]));
    }

    [Fact]
    public void TheLineOverTheFieldSaysHowLongTheBookStaysOpenOrThatItWillBeReread()
    {
        var zone = TimeZoneInfo.Utc;
        var asked = new DateTimeOffset(2026, 12, 14, 15, 10, 0, TimeSpan.Zero);

        Assert.Equal("Hugo has the book open until 4:10 pm.", ReaderAsk.OpenLine(Agent, asked.AddHours(1), asked.AddMinutes(5), zone));
        Assert.Equal("Hugo rereads the book for your first question. This takes about a minute.",
            ReaderAsk.OpenLine(Agent, asked.AddHours(1), asked.AddHours(2), zone));
        Assert.Equal("Hugo rereads the book for your first question. This takes about a minute.",
            ReaderAsk.OpenLine(Agent, null, asked, zone));
    }

    [Fact]
    public void AReaderIsCalledByTheFirstPartOfTheirName()
    {
        Assert.Equal("Hugo", ReaderAsk.FirstName(Agent));
        Assert.Equal("Prof. Craft", ReaderAsk.FirstName(PersonaCatalogue.Readers.First(p => p.ReaderName == "Prof. Craft")));
    }

    [Fact]
    public void TheAnswerInstructionKeepsTheReaderInCharacterAndHonest()
    {
        var instruction = ReaderAsk.AnswerInstruction("Is the ending earned?");

        Assert.Contains("Is the ending earned?", instruction);
        Assert.Contains("only words", instruction);
        Assert.Contains("never rewrite", instruction);
    }

    [Fact]
    public void AnOverlongOrEmptyQuestionIsRefusedBeforeAnythingIsSent()
    {
        Assert.NotNull(ReaderAsk.Refusal(""));
        Assert.NotNull(ReaderAsk.Refusal(new string('a', ReaderAsk.MaxQuestionLength + 1)));
        Assert.Null(ReaderAsk.Refusal("Is the ending earned?"));
    }
}
