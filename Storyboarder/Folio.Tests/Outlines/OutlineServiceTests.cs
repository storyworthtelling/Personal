using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Moq;
using Folio.Domain.Asking;
using Folio.Domain.External;
using Folio.Domain.Imaging;
using Folio.Domain.Model;
using Folio.Domain.Outlines;
using Folio.Domain.Reading;
using Folio.Infrastructure.Configuration;
using Folio.Infrastructure.Services;
using Folio.Tests.Support;

namespace Folio.Tests.Outlines;

public class OutlineServiceTests : IDisposable
{
    private static readonly Guid Series = Guid.NewGuid();
    private readonly TestDatabase database = new();
    private readonly FakeClock clock = new(new(2026, 12, 22, 15, 0, 0, TimeSpan.Zero));
    private readonly Mock<IGoogleDocsClient> docs = new();
    private readonly Mock<IImageStore> store = new();
    private readonly Mock<IClaudeAnalysisClient> claude = new();

    public OutlineServiceTests()
    {
        docs.Setup(d => d.FetchText(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync("Wren Aldous takes the charter to Corvin Hale.");
        using var db = database.CreateDbContext();
        var one = Book("The Glass Harbor", 1, Series);
        db.Novels.AddRange(one, Book("The Lantern Oath", 2, Guid.NewGuid()));
        db.DesignRefs.AddRange(
            new DesignRef { NovelId = one.Id, Name = "Wren Aldous" },
            new DesignRef { NovelId = one.Id, Name = "Corvin Hale" });
        db.SaveChanges();
    }

    public void Dispose() => database.Dispose();

    private static Novel Book(string title, int number, Guid project) => new()
    {
        Title = title, ProjectId = project, SeriesId = Series, SeriesName = "The Lantern Guild", SeriesSequence = number,
        Stage = ProjectStage.Completed, GoogleDocId = "d",
    };

    private OutlineService Service() => new(database, docs.Object, store.Object, clock, Options.Create(new RateLimitOptions()));

    private async Task<Guid> Add(Guid? previous = null)
    {
        var fetched = await Service().FetchAsync("doc", "The Ember Charter, outline", "token", previous, CancellationToken.None);
        return await Service().AddAsync(fetched, fetched.Home, previous, CancellationToken.None);
    }

    private void Finish(Guid id)
    {
        using var db = database.CreateDbContext();
        var outline = db.Outlines.Single(o => o.Id == id);
        outline.Stage = OutlineStage.Read;
        outline.ReadAtUtc = clock.UtcNow;
        outline.OnRemarkable = true;
        outline.DriveFileId = "file";
        outline.ReadingJson = OutlineReadingCodec.Write([new OutlineRead(OutlinePart.Pace, OutlineStanding.Work, "It sags.", "Long.")]);
        db.SaveChanges();
    }

    [Fact]
    public async Task APickedOutlineIsGuessedToBeTheSeriesNextBookBeforeAnythingIsStored()
    {
        var fetched = await Service().FetchAsync("doc", "The Ember Charter, outline", "token", null, CancellationToken.None);
        Assert.Equal("The Ember Charter", fetched.Title);
        Assert.Equal("The Lantern Guild, book 3", fetched.Home.Label);
        Assert.Contains("The Glass Harbor", fetched.Homes.Select(home => home.Label));
        Assert.Empty(await Service().ListDeskAsync(CancellationToken.None));
    }

    [Fact]
    public async Task AnEmptyDocumentIsRefused()
    {
        docs.Setup(d => d.FetchText(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>())).ReturnsAsync(" \n");
        await Assert.ThrowsAsync<InvalidOperationException>(
            () => Service().FetchAsync("doc", "Outline", "token", null, CancellationToken.None));
    }

    [Fact]
    public async Task ItSaysWhereItIsAndWhereItWent()
    {
        var id = await Add();
        var reading = Assert.Single(await Service().ListDeskAsync(CancellationToken.None));
        Assert.Equal("Reading for structure, 1 of 5", reading.Status);
        Assert.False(reading.CanPutAway);

        Finish(id);
        var read = (await Service().GetAsync(id, CancellationToken.None))!;
        Assert.Equal("Outline for book 3 · read Dec 22 · printed to the reMarkable and Drive", read.Quiet(TimeZoneInfo.Utc));
    }

    [Fact]
    public async Task ALaterOutlineKeepsTheHomeAndCountsUp()
    {
        var first = await Add();
        Finish(first);
        clock.Advance(TimeSpan.FromDays(2));
        docs.Setup(d => d.FetchText(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<CancellationToken>())).ReturnsAsync("Nobody.");
        var second = (await Service().GetAsync(await Add(first), CancellationToken.None))!;
        Assert.Equal(2, second.Number);
        Assert.Equal("The Lantern Guild, book 3", second.Home.Label);
        Assert.Equal("Up from Sags", second.Moved(new OutlineRead(OutlinePart.Pace, OutlineStanding.Good, "", "")));
    }

    [Fact]
    public async Task OnePutAwayLeavesTheDeskForItsBooksPageAndComesBackIfTheBookGoes()
    {
        var id = await Add();
        Finish(id);
        await Service().PutAwayAsync(id, away: true, CancellationToken.None);
        Assert.Empty(await Service().ListDeskAsync(CancellationToken.None));
        Assert.Single(await Service().ForBookAsync(Series, CancellationToken.None));

        using (var db = database.CreateDbContext())
            db.Novels.ExecuteDelete();
        Assert.Single(await Service().ListDeskAsync(CancellationToken.None));
    }

    [Fact]
    public async Task ItStopsAndGoesAgainAndHidesBeforeItIsDeleted()
    {
        var id = await Add();
        await Service().StopAsync(id, CancellationToken.None);
        Assert.Equal("Stopped by you", (await Service().GetAsync(id, CancellationToken.None))!.Status);
        await Service().RetryAsync(id, CancellationToken.None);
        Assert.True((await Service().GetAsync(id, CancellationToken.None))!.Active);

        await Service().HideAsync(id, hidden: true, CancellationToken.None);
        Assert.Empty(await Service().ListDeskAsync(CancellationToken.None));
        await Service().HideAsync(id, hidden: false, CancellationToken.None);
        Assert.Single(await Service().ListDeskAsync(CancellationToken.None));
        await Service().DeleteAsync(id, CancellationToken.None);
        Assert.Null(await Service().GetAsync(id, CancellationToken.None));
        store.Verify(s => s.Delete($"outlines/{id}"));
    }

    [Fact]
    public async Task AReaderIsAskedAboutItWithTheEarlierQuestionsAndOnlyTrueQuotesKept()
    {
        var id = await Add();
        var agent = PersonaCatalogue.Readers.First(p => p.ReaderName == "Hugo Hook");
        IReadOnlyList<AskedTurn>? earlier = null;
        claude.Setup(c => c.AskAboutOutline(agent, "The Ember Charter", It.IsAny<string>(), It.IsAny<IReadOnlyList<OutlineRead>>(),
                It.IsAny<IReadOnlyList<AskedTurn>>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .Callback((Persona _, string _, string _, IReadOnlyList<OutlineRead> _, IReadOnlyList<AskedTurn> turns, string _, CancellationToken _) => earlier = turns)
            .ReturnsAsync(new ReaderAnswer("Yes.", [new AskedQuote("takes the charter", ""), new AskedQuote("invented", "")]));
        var questions = new OutlineQuestions(database, claude.Object, clock);

        await questions.AskAsync(id, agent.Id, "First?", CancellationToken.None);
        clock.Advance(TimeSpan.FromMinutes(1));
        var answer = await questions.AskAsync(id, agent.Id, "Second?", CancellationToken.None);

        Assert.Equal("First?", Assert.Single(earlier!).Question);
        Assert.Equal("takes the charter", Assert.Single(answer.Quotes).Text);
        Assert.Equal(2, (await questions.LoadAsync(id, agent.Id, CancellationToken.None)).Turns.Count);
    }
}
