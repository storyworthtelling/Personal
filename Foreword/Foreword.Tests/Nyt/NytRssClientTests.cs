using System.Net;
using System.Text;
using Foreword.Infrastructure.Nyt;
using Xunit;

namespace Foreword.Tests.Nyt;

public class NytRssClientTests
{
    private static NytRssClient Client(Func<Uri, HttpResponseMessage> answer, out List<Uri> asked)
    {
        var requests = new List<Uri>();
        asked = requests;
        return new NytRssClient(new HttpClient(new Handler(answer, requests)));
    }

    private static HttpResponseMessage Rss(params (string title, string creator, string link, string description)[] items)
    {
        var xml = new StringBuilder(
            "<?xml version=\"1.0\" encoding=\"UTF-8\"?><rss version=\"2.0\" xmlns:dc=\"http://purl.org/dc/elements/1.1/\"><channel><title>NYT</title>");
        foreach (var item in items)
        {
            xml.Append($"<item><title>{item.title}</title><link>{item.link}</link><dc:creator>{item.creator}</dc:creator><description>{item.description}</description></item>");
        }
        xml.Append("</channel></rss>");
        return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(xml.ToString(), Encoding.UTF8, "text/xml") };
    }

    [Fact]
    public async Task NewsComesFromTheHomePageFeed()
    {
        var client = Client(_ => Rss(), out var asked);

        await client.GetTopNewsStories(5);

        Assert.Equal("https://rss.nytimes.com/services/xml/rss/nyt/HomePage.xml", asked.Single().ToString());
    }

    [Fact]
    public async Task OpinionComesFromTheOpinionFeed()
    {
        var client = Client(_ => Rss(), out var asked);

        await client.GetTopOpinionArticles(5);

        Assert.Equal("https://rss.nytimes.com/services/xml/rss/nyt/Opinion.xml", asked.Single().ToString());
    }

    [Fact]
    public async Task MapsAnItemToAStory()
    {
        var client = Client(_ => Rss(("Big News", "By Jane Doe", "https://www.nytimes.com/2026/12/04/world/europe/big-news.html", "It happened.")), out _);

        var story = Assert.Single(await client.GetTopNewsStories(5));

        Assert.Equal("Big News", story.Title);
        Assert.Equal("By Jane Doe", story.Byline);
        Assert.Equal("https://www.nytimes.com/2026/12/04/world/europe/big-news.html", story.Url);
        Assert.Equal("It happened.", story.Abstract);
        Assert.Equal("World", story.Section);
    }

    [Theory]
    [InlineData("https://www.nytimes.com/2026/12/04/us/politics/a.html", "U.S.")]
    [InlineData("https://www.nytimes.com/2026/12/04/nyregion/a.html", "New York")]
    [InlineData("https://www.nytimes.com/2026/12/04/business/a.html", "Business")]
    [InlineData("https://www.nytimes.com/2026/12/04/opinion/a.html", "Opinion")]
    [InlineData("https://www.nytimes.com/2026/12/04/theater/a.html", "Theater")]
    public void TheSectionIsReadFromTheAddress(string url, string section) =>
        Assert.Equal(section, NytRssClient.SectionOf(url));

    [Fact]
    public void AnAddressWithoutADateHasNoSection() =>
        Assert.Equal(string.Empty, NytRssClient.SectionOf("https://www.nytimes.com/interactive/foo"));

    [Fact]
    public async Task NewsLeavesOutOpinionThatTheHomeFeedCarries()
    {
        var client = Client(_ => Rss(
            ("A", "", "https://www.nytimes.com/2026/12/04/us/a.html", ""),
            ("B", "", "https://www.nytimes.com/2026/12/04/opinion/b.html", "")), out _);

        var stories = await client.GetTopNewsStories(5);

        Assert.Equal(["A"], stories.Select(s => s.Title));
    }

    // A video page has no article body, so a video chosen for the brief printed as a bare summary in a story's place.
    [Fact]
    public async Task AVideoNeverTakesAStorysPlace()
    {
        var client = Client(_ => Rss(
            ("Watch", "", "https://www.nytimes.com/video/opinion/100000000000001/watch.html", ""),
            ("Read", "", "https://www.nytimes.com/2026/12/04/opinion/read.html", "")), out _);

        var opinion = await client.GetTopOpinionArticles(1);

        Assert.Equal(["Read"], opinion.Select(s => s.Title));
    }

    // The home feed's videos carry no date, so an opinion one passed the filter that keeps opinion out of the news.
    [Fact]
    public async Task TheNewsHasNoVideos()
    {
        var client = Client(_ => Rss(
            ("Watch", "", "https://www.nytimes.com/video/opinion/100000000000002/watch.html", ""),
            ("Read", "", "https://www.nytimes.com/2026/12/04/us/read.html", "")), out _);

        var news = await client.GetTopNewsStories(1);

        Assert.Equal(["Read"], news.Select(s => s.Title));
    }

    [Fact]
    public async Task StopsAtTheCount()
    {
        var client = Client(_ => Rss(
            ("A", "", "https://www.nytimes.com/2026/12/04/us/a.html", ""),
            ("B", "", "https://www.nytimes.com/2026/12/04/us/b.html", ""),
            ("C", "", "https://www.nytimes.com/2026/12/04/us/c.html", "")), out _);

        Assert.Equal(2, (await client.GetTopNewsStories(2)).Count);
    }

    [Fact]
    public async Task AFailedFetchSaysSo()
    {
        var client = Client(_ => new HttpResponseMessage(HttpStatusCode.Forbidden), out _);

        var thrown = await Assert.ThrowsAsync<HttpRequestException>(() => client.GetTopNewsStories(5));

        Assert.Contains("403", thrown.Message);
    }

    [Fact]
    public async Task ADocumentThatIsNotAFeedFailsRatherThanReturnNothing()
    {
        var client = Client(_ => new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("<html>blocked</html>") }, out _);

        await Assert.ThrowsAsync<HttpRequestException>(() => client.GetTopNewsStories(5));
    }

    private sealed class Handler(Func<Uri, HttpResponseMessage> answer, List<Uri> asked) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            asked.Add(request.RequestUri!);
            return Task.FromResult(answer(request.RequestUri!));
        }
    }
}
