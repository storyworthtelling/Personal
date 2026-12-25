using System.Text.Json;
using Moq;
using Folio.Domain.Analysis;
using Folio.Domain.Asking;
using Folio.Domain.External;
using Folio.Domain.Model;
using Folio.Domain.Reading;
using Folio.Domain.Series;
using Folio.Infrastructure.Services;
using Folio.Tests.Support;

namespace Folio.Tests.Services;

public class ReaderQuestionsTests : IDisposable
{
    private static readonly DateTimeOffset Start = new(2026, 12, 14, 15, 0, 0, TimeSpan.Zero);
    private static readonly Persona Agent = PersonaCatalogue.Readers.First(p => p.ReaderName == "Hugo Hook");
    private static readonly Persona Editor = PersonaCatalogue.Readers.First(p => p.ReaderName == "Edie Torial");
    private const string Text = "Chapter 1\n\nThe furnace had been cold for nine days when Wren came back.";

    private readonly TestDatabase database = new();
    private readonly FakeClock clock = new(Start);
    private readonly Mock<IClaudeAnalysisClient> claude = new();

    public void Dispose() => database.Dispose();

    private ReaderQuestions Questions() => new(database, claude.Object, clock);

    [Fact]
    public async Task AQuestionReplaysEveryEarlierOneAndKeepsOnlyQuotesTheBookHolds()
    {
        var draft = Seed(read: [Agent]);
        IReadOnlyList<AskedTurn>? sent = null;
        claude.Setup(c => c.AskReader(It.IsAny<Persona>(), Text, It.IsAny<ReadingFrame>(), It.IsAny<Review>(),
                It.IsAny<IReadOnlyList<AskedTurn>>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .Callback((Persona _, string _, ReadingFrame _, Review _, IReadOnlyList<AskedTurn> earlier, string _, CancellationToken _) => sent = earlier)
            .ReturnsAsync(new ReaderAnswer("Yes.", [new AskedQuote("cold for nine days", "Chapter 1"), new AskedQuote("invented", "Chapter 9")]));

        await Questions().AskAsync(draft, Agent.Id, "First?", CancellationToken.None);
        clock.Advance(TimeSpan.FromMinutes(10));
        var second = await Questions().AskAsync(draft, Agent.Id, "Second?", CancellationToken.None);

        Assert.Equal("First?", Assert.Single(sent!).Question);
        Assert.Equal("cold for nine days", Assert.Single(second.Quotes).Text);
        var conversation = await Questions().LoadAsync(draft, Agent.Id, CancellationToken.None);
        Assert.Equal(["First?", "Second?"], conversation.Turns.Select(turn => turn.Question));
    }

    [Fact]
    public async Task TheBookIsOpenAnHourAfterTheLatestQuestionToAnyReaderOfTheDraft()
    {
        var draft = Seed(read: [Agent, Editor]);
        claude.Setup(c => c.AskReader(It.IsAny<Persona>(), It.IsAny<string>(), It.IsAny<ReadingFrame>(), It.IsAny<Review>(),
                It.IsAny<IReadOnlyList<AskedTurn>>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ReaderAnswer("Yes.", []));

        await Questions().AskAsync(draft, Editor.Id, "Edie?", CancellationToken.None);
        var conversation = await Questions().LoadAsync(draft, Agent.Id, CancellationToken.None);

        Assert.Empty(conversation.Turns);
        Assert.Equal(Start.AddHours(1), conversation.OpenUntil);
    }

    [Fact]
    public async Task AReaderThatHasNotReadTheDraftIsNotAsked()
    {
        var draft = Seed(read: [Editor]);

        var refused = await Assert.ThrowsAsync<InvalidOperationException>(
            () => Questions().AskAsync(draft, Agent.Id, "Hello?", CancellationToken.None));

        Assert.Equal("Hugo hasn’t read this draft yet.", refused.Message);
        claude.VerifyNoOtherCalls();
    }

    [Fact]
    public async Task AFailedAnswerKeepsNothing()
    {
        var draft = Seed(read: [Agent]);
        claude.Setup(c => c.AskReader(It.IsAny<Persona>(), It.IsAny<string>(), It.IsAny<ReadingFrame>(), It.IsAny<Review>(),
                It.IsAny<IReadOnlyList<AskedTurn>>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new HttpRequestException("dropped"));

        await Assert.ThrowsAsync<HttpRequestException>(() => Questions().AskAsync(draft, Agent.Id, "Hello?", CancellationToken.None));

        Assert.Empty((await Questions().LoadAsync(draft, Agent.Id, CancellationToken.None)).Turns);
    }

    [Fact]
    public async Task TheBibleIsAskedWithTheWholeSeriesBible()
    {
        var series = Guid.NewGuid();
        var draft = Seed(read: [], seriesId: series);
        var bible = SeriesBible.Empty.WithBook(new SeriesBook(Guid.NewGuid(), "The Glass Road", 1),
            [new BibleFact(BibleKind.Character, "Corvin Hale", [], "", "Grey eyes", "grey as cooled glass")]);
        using (var context = database.NewContext())
        {
            context.SeriesBibles.Add(new SeriesBibleRecord { SeriesId = series, Json = SeriesBibleCodec.Write(bible), UpdatedAtUtc = Start });
            context.SaveChanges();
        }
        SeriesBible? asked = null;
        claude.Setup(c => c.AskBible(It.IsAny<SeriesBible>(), "Eyes?", It.IsAny<CancellationToken>()))
            .Callback((SeriesBible b, string _, CancellationToken _) => asked = b)
            .ReturnsAsync(new BibleAnswer("Grey.", true, [], null));

        var answer = await Questions().AskBibleAsync(draft, "Eyes?", CancellationToken.None);

        Assert.Equal("Grey.", answer.Answer);
        Assert.Equal("Corvin Hale", Assert.Single(asked!.Entries).Name);
    }

    [Fact]
    public async Task AnEmptyBibleIsNotAsked()
    {
        var draft = Seed(read: [], seriesId: Guid.NewGuid());

        var refused = await Assert.ThrowsAsync<InvalidOperationException>(
            () => Questions().AskBibleAsync(draft, "Eyes?", CancellationToken.None));

        Assert.Equal("The series bible is written once a book in the series has been read.", refused.Message);
        claude.VerifyNoOtherCalls();
    }

    private Guid Seed(IReadOnlyList<Persona> read, Guid? seriesId = null)
    {
        using var context = database.NewContext();
        var novel = new Novel
        {
            Title = "The Glassmaker’s Apprentice",
            GoogleDocId = "doc",
            CreatedAtUtc = Start,
            UpdatedAtUtc = Start,
            DraftNumber = 1,
            Stage = ProjectStage.Completed,
            SeriesId = seriesId,
        };
        novel.ProjectId = novel.Id;
        novel.Source = new SourceText { NovelId = novel.Id, FullText = Text, CharacterCount = Text.Length };
        novel.Analysis = new BookAnalysis { NovelId = novel.Id };
        foreach (var persona in read)
        {
            novel.PassReads.Add(new PassRead
            {
                NovelId = novel.Id,
                PassId = persona.Id,
                Json = JsonSerializer.Serialize(new Review(persona.Id, "Yes", "A review.", ["a"], ["b"], "c") { Score = 7, ScoreReason = "r" }),
            });
        }
        context.Novels.Add(novel);
        context.SaveChanges();
        return novel.Id;
    }
}
