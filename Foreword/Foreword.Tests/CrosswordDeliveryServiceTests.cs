using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Foreword.Domain.Brief;
using Foreword.Domain.Interfaces;
using Foreword.Domain.Models;
using Foreword.Infrastructure.Delivery;
using Storyworthtelling.Paper;
using Storyworthtelling.Remarkable;
using Xunit;

namespace Foreword.Tests;

public class CrosswordDeliveryServiceTests
{
    private readonly Mock<INytCrosswordClient> nytClient = new();
    private readonly Mock<IRemarkableClient> remarkableClient = new();
    private readonly Mock<INytTopStoriesClient> topStoriesClient = new();
    private readonly Mock<INytArticleClient> articleClient = new();
    private readonly Mock<IPdfComposer> pdfComposer = new();
    private readonly Mock<IComicClient> comics = new();
    private readonly Mock<IHistoryClient> history = new();
    private readonly FakePreferences preferences = new();

    private static readonly TopStory FakeNewsStory = new()
    {
        Title = "News", Byline = "By A", Section = "U.S.", Url = "https://nytimes.com/news",
        Abstract = "News summary."
    };
    private static readonly TopStory FakeOpinionStory = new()
    {
        Title = "Opinion", Byline = "By B", Section = "Opinion", Url = "https://nytimes.com/opinion",
        Abstract = "Opinion summary."
    };
    // A body with words in it. An ArticleContent with an EMPTY body now falls back to the abstract
    // — a fetch that succeeds and returns nothing usable reads on the page exactly like a story
    // with no words in it — so a fixture with no body would exercise the fallback rather than the
    // full-article path it was written for. See ...FallsBackWhenTheFetchReturnsNoText below.
    private static readonly ArticleContent FakeArticle = new()
    {
        Title = "News", Byline = "By A", Section = "U.S.",
        Body = [new TextBlock { Text = "The full text of the story." }]
    };

    public CrosswordDeliveryServiceTests()
    {
        // Neither extra is set up by default, so every existing test exercises the brief WITHOUT a
        // comic or a factoid — which is the morning where they could not be reached, and the one
        // that must still deliver.
        comics.Setup(c => c.Latest()).ReturnsAsync((int?)null);
        history.Setup(h => h.OnThisDay(It.IsAny<DateOnly>())).ReturnsAsync([]);
    }

    private CrosswordDeliveryService CreateService() =>
        new(nytClient.Object, new PaperDelivery(remarkableClient.Object), topStoriesClient.Object,
            articleClient.Object, pdfComposer.Object, preferences, comics.Object, history.Object,
            NullLogger<CrosswordDeliveryService>.Instance, voice, session, newsletters);

    private IMorningVoice? voice;
    private INytSessionReport? session;
    private INewsletters? newsletters;

    private sealed class Shelf(params Newsletter[] waiting) : INewsletters
    {
        public List<string> PrintedIds { get; } = [];

        public IReadOnlyList<Newsletter> Waiting() => waiting;

        public void Printed(IEnumerable<string> ids) => PrintedIds.AddRange(ids);
    }

    private static readonly Newsletter Almanac =
        new("a1", "The weekly almanac", "The Almanac", new DateTimeOffset(2025, 4, 13, 7, 0, 0, TimeSpan.Zero), "Invented words.");

    // Post's newsletters (Phase 2, release 1) are printed in the brief and marked printed only once the brief reached the tablet.
    [Fact]
    public async Task WaitingNewslettersArePrintedAndMarkedOnlyOnceTheBriefLands()
    {
        var date = new DateOnly(2025, 4, 14);
        var shelf = new Shelf(Almanac);
        newsletters = shelf;
        nytClient.Setup(c => c.DownloadDailyPuzzle(date)).ReturnsAsync([1]);
        topStoriesClient.Setup(c => c.GetTopNewsStories(5)).ReturnsAsync([FakeNewsStory]);
        topStoriesClient.Setup(c => c.GetTopOpinionArticles(3)).ReturnsAsync([]);
        articleClient.Setup(c => c.GetArticle(FakeNewsStory.Url)).ReturnsAsync(FakeArticle);
        IReadOnlyList<ArticleContent>? composed = null;
        pdfComposer.Setup(c => c.Compose(
                It.IsAny<IReadOnlyList<ArticleContent>>(), It.IsAny<byte[]>(), It.IsAny<DateOnly>(),
                It.IsAny<string>(), It.IsAny<IReadOnlyList<ComicStrip>?>(), It.IsAny<HistoryNote?>()))
            .Callback((IReadOnlyList<ArticleContent> a, byte[] _, DateOnly _, string _, IReadOnlyList<ComicStrip>? _, HistoryNote? _) => composed = a)
            .Returns([9]);
        remarkableClient.Setup(c => c.Upload(It.IsAny<string>(), It.IsAny<byte[]>(), It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new HttpRequestException("refused"));

        await Assert.ThrowsAnyAsync<Exception>(() => CreateService().DeliverDailyPuzzle(date));
        Assert.Contains(composed!, article => article.Section == NewsletterShelf.Section && article.Title == "The weekly almanac");
        Assert.Empty(shelf.PrintedIds);

        remarkableClient.Reset();
        await CreateService().DeliverDailyPuzzle(date);
        Assert.Equal(["a1"], shelf.PrintedIds);
    }

    private sealed class SessionReport : INytSessionReport
    {
        public List<NytSessionVerdict> Told { get; } = [];

        public void Report(NytSessionVerdict verdict) => Told.Add(verdict);
    }

    private static ArticleContent Cut(string title) => new()
    {
        Title = title, Byline = "", Section = "U.S.", Cut = true,
        Body = [new TextBlock { Text = "Only the first page." }]
    };

    /// <summary>A morning where the articles stop at NYT's notice says the session needs signing in.</summary>
    [Fact]
    public async Task AMorningOfCutArticlesSaysTheSessionNeedsSigningIn()
    {
        var date = new DateOnly(2025, 4, 14);
        var report = new SessionReport();
        session = report;
        nytClient.Setup(c => c.DownloadDailyPuzzle(date)).ReturnsAsync([1]);
        topStoriesClient.Setup(c => c.GetTopNewsStories(5)).ReturnsAsync([FakeNewsStory, FakeOpinionStory]);
        topStoriesClient.Setup(c => c.GetTopOpinionArticles(3)).ReturnsAsync([]);
        articleClient.Setup(c => c.GetArticle(FakeNewsStory.Url)).ReturnsAsync(Cut("News"));
        articleClient.Setup(c => c.GetArticle(FakeOpinionStory.Url)).ReturnsAsync(Cut("Opinion"));
        pdfComposer.Setup(c => c.Compose(
                It.IsAny<IReadOnlyList<ArticleContent>>(), It.IsAny<byte[]>(), It.IsAny<DateOnly>(),
                It.IsAny<string>(), It.IsAny<IReadOnlyList<ComicStrip>?>(), It.IsAny<HistoryNote?>()))
            .Returns([9]);

        await CreateService().DeliverDailyPuzzle(date);

        Assert.Equal([NytSessionVerdict.NeedsSignIn], report.Told);
    }

    [Fact]
    public async Task AMorningOfWholeArticlesSaysSignedIn()
    {
        var date = new DateOnly(2025, 4, 14);
        var report = new SessionReport();
        session = report;
        nytClient.Setup(c => c.DownloadDailyPuzzle(date)).ReturnsAsync([1]);
        topStoriesClient.Setup(c => c.GetTopNewsStories(5)).ReturnsAsync([FakeNewsStory]);
        topStoriesClient.Setup(c => c.GetTopOpinionArticles(3)).ReturnsAsync([]);
        articleClient.Setup(c => c.GetArticle(FakeNewsStory.Url)).ReturnsAsync(FakeArticle);
        pdfComposer.Setup(c => c.Compose(
                It.IsAny<IReadOnlyList<ArticleContent>>(), It.IsAny<byte[]>(), It.IsAny<DateOnly>(),
                It.IsAny<string>(), It.IsAny<IReadOnlyList<ComicStrip>?>(), It.IsAny<HistoryNote?>()))
            .Returns([9]);

        await CreateService().DeliverDailyPuzzle(date);

        Assert.Equal([NytSessionVerdict.SignedIn], report.Told);
    }

    [Fact]
    public async Task AMorningWithNoStoryFetchedSaysNothingAboutTheSession()
    {
        var date = new DateOnly(2025, 4, 14);
        var report = new SessionReport();
        session = report;
        nytClient.Setup(c => c.DownloadDailyPuzzle(date)).ReturnsAsync([1]);
        topStoriesClient.Setup(c => c.GetTopNewsStories(5)).ReturnsAsync([FakeNewsStory]);
        topStoriesClient.Setup(c => c.GetTopOpinionArticles(3)).ReturnsAsync([]);
        articleClient.Setup(c => c.GetArticle(FakeNewsStory.Url)).ThrowsAsync(new HttpRequestException("offline"));

        await CreateService().DeliverDailyPuzzle(date);

        Assert.DoesNotContain(NytSessionVerdict.NeedsSignIn, report.Told);
        Assert.DoesNotContain(NytSessionVerdict.SignedIn, report.Told);
    }

    private sealed class BriefVoice : IMorningVoice
    {
        public IReadOnlyList<string>? Told { get; private set; }

        public Task<string> LineAsync(string seat, IReadOnlyList<string> facts, CancellationToken cancellationToken)
        {
            Assert.Equal("brief-opening", seat);
            Told = facts;
            return Task.FromResult("A short brief this morning.");
        }
    }

    /// <summary>The brief's opening is wired (audit W10.4): told the story count and the crossword, in words.</summary>
    [Fact]
    public async Task TheBriefOpensInTheOwnersVoice()
    {
        var date = new DateOnly(2025, 4, 14);
        var briefVoice = new BriefVoice();
        voice = briefVoice;
        string? printed = null;
        nytClient.Setup(c => c.DownloadDailyPuzzle(date)).ReturnsAsync([1]);
        topStoriesClient.Setup(c => c.GetTopNewsStories(5)).ReturnsAsync([FakeNewsStory]);
        topStoriesClient.Setup(c => c.GetTopOpinionArticles(3)).ReturnsAsync([]);
        articleClient.Setup(c => c.GetArticle(FakeNewsStory.Url)).ReturnsAsync(FakeArticle);
        pdfComposer.Setup(c => c.Compose(
                It.IsAny<IReadOnlyList<ArticleContent>>(), It.IsAny<byte[]>(), It.IsAny<DateOnly>(),
                It.IsAny<string>(), It.IsAny<IReadOnlyList<ComicStrip>?>(), It.IsAny<HistoryNote?>()))
            .Callback<IReadOnlyList<ArticleContent>, byte[], DateOnly, string, IReadOnlyList<ComicStrip>?, HistoryNote?>(
                (_, _, _, line, _, _) => printed = line)
            .Returns([9]);

        await CreateService().DeliverDailyPuzzle(date);

        Assert.Equal("A short brief this morning.", printed);
        Assert.Equal(["One story in the brief this morning.", "The crossword is at the back."], briefVoice.Told);
    }

    /// <summary>The Sources screen's values, at their defaults.</summary>
    private sealed class FakePreferences : IBriefPreferences
    {
        public int NewsCount { get; set; } = 5;
        public int OpinionCount { get; set; } = 3;
        public IReadOnlyList<Feed> Feeds { get; set; } = [];
        public int SeenComic { get; set; }
        public ReadingTaste Taste { get; set; } = ReadingTaste.Empty;

        public void FeedsAfterAMorning(IReadOnlyCollection<string> failed, DateOnly today)
        {
        }
    }

    [Fact]
    public async Task DeliverDailyPuzzle_DownloadsPuzzleForGivenDate()
    {
        var date = new DateOnly(2025, 4, 14);
        nytClient.Setup(c => c.DownloadDailyPuzzle(date)).ReturnsAsync([1, 2, 3]);
        topStoriesClient.Setup(c => c.GetTopNewsStories(5)).ReturnsAsync([]);
        topStoriesClient.Setup(c => c.GetTopOpinionArticles(3)).ReturnsAsync([]);
        pdfComposer.Setup(c => c.Compose(
            It.IsAny<IReadOnlyList<ArticleContent>>(), It.IsAny<byte[]>(), It.IsAny<DateOnly>(),
            It.IsAny<string>(), It.IsAny<IReadOnlyList<ComicStrip>?>(), It.IsAny<HistoryNote?>()))
            .Returns([9]);

        await CreateService().DeliverDailyPuzzle(date);

        nytClient.Verify(c => c.DownloadDailyPuzzle(date), Times.Once);
    }

    [Fact]
    public async Task DeliverDailyPuzzle_FetchesTopNewsAndOpinionStories()
    {
        var date = new DateOnly(2025, 4, 14);
        nytClient.Setup(c => c.DownloadDailyPuzzle(date)).ReturnsAsync([1]);
        topStoriesClient.Setup(c => c.GetTopNewsStories(5)).ReturnsAsync([]);
        topStoriesClient.Setup(c => c.GetTopOpinionArticles(3)).ReturnsAsync([]);
        pdfComposer.Setup(c => c.Compose(
            It.IsAny<IReadOnlyList<ArticleContent>>(), It.IsAny<byte[]>(), It.IsAny<DateOnly>(),
            It.IsAny<string>(), It.IsAny<IReadOnlyList<ComicStrip>?>(), It.IsAny<HistoryNote?>()))
            .Returns([9]);

        await CreateService().DeliverDailyPuzzle(date);

        topStoriesClient.Verify(c => c.GetTopNewsStories(5), Times.Once);
        topStoriesClient.Verify(c => c.GetTopOpinionArticles(3), Times.Once);
    }

    [Fact]
    public async Task DeliverDailyPuzzle_FetchesFullArticleForEachStory()
    {
        var date = new DateOnly(2025, 4, 14);
        nytClient.Setup(c => c.DownloadDailyPuzzle(date)).ReturnsAsync([1]);
        topStoriesClient.Setup(c => c.GetTopNewsStories(5)).ReturnsAsync([FakeNewsStory]);
        topStoriesClient.Setup(c => c.GetTopOpinionArticles(3)).ReturnsAsync([FakeOpinionStory]);
        articleClient.Setup(c => c.GetArticle(It.IsAny<string>())).ReturnsAsync(FakeArticle);
        pdfComposer.Setup(c => c.Compose(
            It.IsAny<IReadOnlyList<ArticleContent>>(), It.IsAny<byte[]>(), It.IsAny<DateOnly>(),
            It.IsAny<string>(), It.IsAny<IReadOnlyList<ComicStrip>?>(), It.IsAny<HistoryNote?>()))
            .Returns([9]);

        await CreateService().DeliverDailyPuzzle(date);

        articleClient.Verify(c => c.GetArticle(FakeNewsStory.Url), Times.Once);
        articleClient.Verify(c => c.GetArticle(FakeOpinionStory.Url), Times.Once);
    }

    [Fact]
    public async Task DeliverDailyPuzzle_UploadsPdfComposedFromArticlesAndCrossword()
    {
        var date = new DateOnly(2025, 4, 14);
        var crosswordBytes = new byte[] { 1, 2, 3 };
        var composedBytes = new byte[] { 9, 8, 7 };
        nytClient.Setup(c => c.DownloadDailyPuzzle(date)).ReturnsAsync(crosswordBytes);
        topStoriesClient.Setup(c => c.GetTopNewsStories(5)).ReturnsAsync([FakeNewsStory]);
        topStoriesClient.Setup(c => c.GetTopOpinionArticles(3)).ReturnsAsync([]);
        articleClient.Setup(c => c.GetArticle(FakeNewsStory.Url)).ReturnsAsync(FakeArticle);
        pdfComposer.Setup(c => c.Compose(
                It.IsAny<IReadOnlyList<ArticleContent>>(), crosswordBytes, It.IsAny<DateOnly>(),
                It.IsAny<string>(), It.IsAny<IReadOnlyList<ComicStrip>?>(), It.IsAny<HistoryNote?>()))
            .Returns(composedBytes);

        await CreateService().DeliverDailyPuzzle(date);

        remarkableClient.Verify(c => c.Upload(It.IsAny<string>(), composedBytes, null, It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task DeliverDailyPuzzle_UploadsTitleContainingDate()
    {
        var date = new DateOnly(2025, 4, 14);
        nytClient.Setup(c => c.DownloadDailyPuzzle(date)).ReturnsAsync([1]);
        topStoriesClient.Setup(c => c.GetTopNewsStories(5)).ReturnsAsync([]);
        topStoriesClient.Setup(c => c.GetTopOpinionArticles(3)).ReturnsAsync([]);
        pdfComposer.Setup(c => c.Compose(
            It.IsAny<IReadOnlyList<ArticleContent>>(), It.IsAny<byte[]>(), It.IsAny<DateOnly>(),
            It.IsAny<string>(), It.IsAny<IReadOnlyList<ComicStrip>?>(), It.IsAny<HistoryNote?>()))
            .Returns([9]);

        await CreateService().DeliverDailyPuzzle(date);

        remarkableClient.Verify(c => c.Upload(
            It.Is<string>(t => t.Contains("2025-04-14")),
            It.IsAny<byte[]>(), null, It.IsAny<CancellationToken>()),
            Times.Once);
    }

    [Fact]
    public async Task DeliverDailyPuzzle_UploadsTitleNamedMorningBriefNotCrossword()
    {
        var date = new DateOnly(2025, 4, 14);
        nytClient.Setup(c => c.DownloadDailyPuzzle(date)).ReturnsAsync([1]);
        topStoriesClient.Setup(c => c.GetTopNewsStories(5)).ReturnsAsync([]);
        topStoriesClient.Setup(c => c.GetTopOpinionArticles(3)).ReturnsAsync([]);
        pdfComposer.Setup(c => c.Compose(
            It.IsAny<IReadOnlyList<ArticleContent>>(), It.IsAny<byte[]>(), It.IsAny<DateOnly>(),
            It.IsAny<string>(), It.IsAny<IReadOnlyList<ComicStrip>?>(), It.IsAny<HistoryNote?>()))
            .Returns([9]);

        await CreateService().DeliverDailyPuzzle(date);

        remarkableClient.Verify(c => c.Upload(
            It.Is<string>(t => t.Contains("Morning Brief") && !t.Contains("Crossword")),
            It.IsAny<byte[]>(), null, It.IsAny<CancellationToken>()),
            Times.Once);
    }

    [Fact]
    public async Task DeliverBonusPuzzle_UploadsTitleWithoutCrosswordWording()
    {
        var date = new DateOnly(2025, 6, 1);
        nytClient.Setup(c => c.DownloadBonusPuzzle(date)).ReturnsAsync([1]);

        await CreateService().DeliverBonusPuzzle(date);

        remarkableClient.Verify(c => c.Upload(
            It.Is<string>(t => !t.Contains("Crossword")),
            It.IsAny<byte[]>(), null, It.IsAny<CancellationToken>()),
            Times.Once);
    }

    [Fact]
    public async Task DeliverDailyPuzzle_StillDeliversCrosswordWhenNewsFetchFails()
    {
        var date = new DateOnly(2025, 4, 14);
        var crosswordBytes = new byte[] { 1, 2, 3 };
        nytClient.Setup(c => c.DownloadDailyPuzzle(date)).ReturnsAsync(crosswordBytes);
        topStoriesClient.Setup(c => c.GetTopNewsStories(5)).ThrowsAsync(new HttpRequestException("down"));
        topStoriesClient.Setup(c => c.GetTopOpinionArticles(3)).ThrowsAsync(new HttpRequestException("down"));

        await CreateService().DeliverDailyPuzzle(date);

        remarkableClient.Verify(c => c.Upload(It.IsAny<string>(), crosswordBytes, null, It.IsAny<CancellationToken>()), Times.Once);
        pdfComposer.Verify(c => c.Compose(It.IsAny<IReadOnlyList<ArticleContent>>(), It.IsAny<byte[]>(), It.IsAny<DateOnly>(),
            It.IsAny<string>(), It.IsAny<IReadOnlyList<ComicStrip>?>(), It.IsAny<HistoryNote?>()), Times.Never);
    }

    /// <summary>
    /// A fetch can SUCCEED and return nothing usable — an empty body reads on the page exactly like
    /// a story with no words in it, which is the same failure wearing a success code. It falls back
    /// to the abstract and is marked, like any other failed fetch (bug B1).
    /// </summary>
    [Fact]
    public async Task DeliverDailyPuzzle_FallsBackWhenTheFetchReturnsNoText()
    {
        var date = new DateOnly(2025, 4, 14);
        nytClient.Setup(c => c.DownloadDailyPuzzle(date)).ReturnsAsync([1]);
        topStoriesClient.Setup(c => c.GetTopNewsStories(5)).ReturnsAsync([FakeNewsStory]);
        topStoriesClient.Setup(c => c.GetTopOpinionArticles(3)).ReturnsAsync([]);
        articleClient.Setup(c => c.GetArticle(FakeNewsStory.Url)).ReturnsAsync(
            new ArticleContent { Title = "News", Byline = "By A", Section = "U.S.", Body = [] });
        pdfComposer.Setup(c => c.Compose(
                It.IsAny<IReadOnlyList<ArticleContent>>(), It.IsAny<byte[]>(), It.IsAny<DateOnly>(),
                It.IsAny<string>(), It.IsAny<IReadOnlyList<ComicStrip>?>(), It.IsAny<HistoryNote?>()))
            .Returns([9]);

        await CreateService().DeliverDailyPuzzle(date);

        pdfComposer.Verify(c => c.Compose(
            It.Is<IReadOnlyList<ArticleContent>>(list => list.Single().AbstractOnly),
            It.IsAny<byte[]>(), It.IsAny<DateOnly>(), It.IsAny<string>(),
            It.IsAny<IReadOnlyList<ComicStrip>?>(), It.IsAny<HistoryNote?>()), Times.Once);
    }

    [Fact]
    public async Task DeliverDailyPuzzle_UsesAbstractWhenArticleFetchFails()
    {
        var date = new DateOnly(2025, 4, 14);
        var crosswordBytes = new byte[] { 1, 2, 3 };
        nytClient.Setup(c => c.DownloadDailyPuzzle(date)).ReturnsAsync(crosswordBytes);
        topStoriesClient.Setup(c => c.GetTopNewsStories(5)).ReturnsAsync([FakeNewsStory]);
        topStoriesClient.Setup(c => c.GetTopOpinionArticles(3)).ReturnsAsync([FakeOpinionStory]);
        articleClient.Setup(c => c.GetArticle(FakeNewsStory.Url)).ThrowsAsync(new HttpRequestException("403"));
        articleClient.Setup(c => c.GetArticle(FakeOpinionStory.Url)).ReturnsAsync(FakeArticle);
        pdfComposer.Setup(c => c.Compose(It.IsAny<IReadOnlyList<ArticleContent>>(), crosswordBytes)).Returns([9]);

        await CreateService().DeliverDailyPuzzle(date);

        pdfComposer.Verify(c => c.Compose(
            It.Is<IReadOnlyList<ArticleContent>>(list =>
                list.Count == 2 &&
                list[0].Title == FakeNewsStory.Title &&
                list[0].Body.Count == 1 &&
                ((TextBlock)list[0].Body[0]).Text == FakeNewsStory.Abstract),
            crosswordBytes, It.IsAny<DateOnly>(), It.IsAny<string>(),
            It.IsAny<IReadOnlyList<ComicStrip>?>(), It.IsAny<HistoryNote?>()), Times.Once);
    }

    [Fact]
    public async Task DeliverBonusPuzzle_DownloadsBonusPuzzleForGivenDate()
    {
        var date = new DateOnly(2025, 6, 1);
        nytClient.Setup(c => c.DownloadBonusPuzzle(date)).ReturnsAsync([1]);

        await CreateService().DeliverBonusPuzzle(date);

        nytClient.Verify(c => c.DownloadBonusPuzzle(date), Times.Once);
    }

    [Fact]
    public async Task DeliverBonusPuzzle_UploadsPdfWithMonthAndYearInTitle()
    {
        var date = new DateOnly(2025, 6, 1);
        nytClient.Setup(c => c.DownloadBonusPuzzle(date)).ReturnsAsync([1]);

        await CreateService().DeliverBonusPuzzle(date);

        remarkableClient.Verify(c => c.Upload(
            It.Is<string>(t => t.Contains("June") && t.Contains("2025")),
            It.IsAny<byte[]>(), null, It.IsAny<CancellationToken>()),
            Times.Once);
    }

    [Fact]
    public async Task DeliverBonusPuzzle_DoesNotFetchNews()
    {
        var date = new DateOnly(2025, 6, 1);
        nytClient.Setup(c => c.DownloadBonusPuzzle(date)).ReturnsAsync([1]);

        await CreateService().DeliverBonusPuzzle(date);

        topStoriesClient.Verify(c => c.GetTopNewsStories(It.IsAny<int>()), Times.Never);
        topStoriesClient.Verify(c => c.GetTopOpinionArticles(It.IsAny<int>()), Times.Never);
    }
}
