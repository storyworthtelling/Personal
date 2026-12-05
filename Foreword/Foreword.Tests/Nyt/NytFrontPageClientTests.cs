using Foreword.Domain.Interfaces;
using Foreword.Domain.Models;
using Foreword.Infrastructure.Nyt;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace Foreword.Tests.Nyt;

public class NytFrontPageClientTests
{
    private const string Front = """
        <html><body>
          <a href="/section/world">World</a>
          <section>
            <a href="https://www.nytimes.com/2026/12/04/world/europe/big-news.html"><h3>Big News</h3></a>
            <a href="/2026/12/04/us/politics/second.html"><p>Second Story</p></a>
            <a href="/2026/12/04/us/politics/second.html"><p>Second Story</p></a>
            <a href="/2026/12/04/opinion/column.html"><h3>A Column</h3></a>
            <a href="/2026/12/04/us/politics/image-only.html"><img src="x.jpg"/></a>
          </section>
        </body></html>
        """;

    private static (NytFrontPageClient client, List<string> asked) Client(string html)
    {
        var asked = new List<string>();
        return (new NytFrontPageClient(new Fetcher(html, asked), NullLogger<NytFrontPageClient>.Instance), asked);
    }

    [Fact]
    public async Task NewsIsReadFromTheFrontPage()
    {
        var (client, asked) = Client(Front);

        await client.GetTopNewsStories(5);

        Assert.Equal("https://www.nytimes.com/", asked.Single());
    }

    [Fact]
    public async Task OpinionIsReadFromTheOpinionSection()
    {
        var (client, asked) = Client(Front);

        await client.GetTopOpinionArticles(5);

        Assert.Equal("https://www.nytimes.com/section/opinion", asked.Single());
    }

    [Fact]
    public async Task TakesDatedArticleLinksOnceEachWithTheirHeadline()
    {
        var (client, _) = Client(Front);

        var stories = await client.GetTopNewsStories(5);

        Assert.Equal(["Big News", "Second Story"], stories.Select(s => s.Title));
        Assert.Equal("https://www.nytimes.com/2026/12/04/us/politics/second.html", stories[1].Url);
        Assert.Equal("U.S.", stories[1].Section);
    }

    [Fact]
    public async Task OpinionTakesOnlyTheOpinionLinks()
    {
        var (client, _) = Client(Front);

        var stories = await client.GetTopOpinionArticles(5);

        Assert.Equal(["A Column"], stories.Select(s => s.Title));
    }

    [Fact]
    public async Task AFrontPageWithNoStoriesFailsRatherThanReturnNothing()
    {
        var (client, _) = Client("<html><body>Just a moment...</body></html>");

        await Assert.ThrowsAsync<HttpRequestException>(() => client.GetTopNewsStories(5));
    }

    private sealed class Fetcher(string html, List<string> asked) : IArticlePageFetcher
    {
        public Task<string> FetchPageHtmlAsync(string url)
        {
            asked.Add(url);
            return Task.FromResult(html);
        }
    }
}
