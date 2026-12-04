using System.Text.RegularExpressions;
using AngleSharp.Dom;
using AngleSharp.Html.Parser;
using Foreword.Domain.Interfaces;
using Foreword.Domain.Models;
using Microsoft.Extensions.Logging;

namespace Foreword.Infrastructure.Nyt;

/// <summary>
/// The fallback for the list of stories: read the section front the way a reader would, through
/// the same logged-in page fetch the articles use, and take the dated article links on it. It has
/// no byline or abstract to offer, and it breaks if the page's markup stops linking articles by
/// their dated address, so it is only asked when the feeds could not answer.
/// </summary>
public class NytFrontPageClient : INytTopStoriesClient
{
    private const string FrontPage = "https://www.nytimes.com/";
    private const string OpinionPage = "https://www.nytimes.com/section/opinion";
    private const string Opinion = "Opinion";

    private static readonly Regex ArticlePath = new(@"^/\d{4}/\d{2}/\d{2}/.+\.html$", RegexOptions.Compiled);

    private readonly IArticlePageFetcher pageFetcher;
    private readonly ILogger<NytFrontPageClient> logger;

    public NytFrontPageClient(IArticlePageFetcher pageFetcher, ILogger<NytFrontPageClient> logger)
    {
        this.pageFetcher = pageFetcher;
        this.logger = logger;
    }

    public async Task<IReadOnlyList<TopStory>> GetTopNewsStories(int count) =>
        Take(await Read(FrontPage), story => story.Section != Opinion, count, FrontPage);

    public async Task<IReadOnlyList<TopStory>> GetTopOpinionArticles(int count) =>
        Take(await Read(OpinionPage), story => story.Section == Opinion, count, OpinionPage);

    private IReadOnlyList<TopStory> Take(IReadOnlyList<TopStory> stories, Func<TopStory, bool> keep, int count, string page)
    {
        var chosen = stories.Where(keep).Take(count).ToList();
        if (chosen.Count == 0)
        {
            throw new HttpRequestException($"No story links were found on {page}");
        }

        logger.LogInformation("Read {Count} stories from {Page}", chosen.Count, page);
        return chosen;
    }

    private async Task<IReadOnlyList<TopStory>> Read(string page)
    {
        var html = await pageFetcher.FetchPageHtmlAsync(page);
        var document = new HtmlParser().ParseDocument(html);
        var stories = new List<TopStory>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var anchor in document.QuerySelectorAll("a[href]"))
        {
            if (!Uri.TryCreate(new Uri(FrontPage), anchor.GetAttribute("href"), out var uri)) continue;
            if (!uri.Host.EndsWith("nytimes.com", StringComparison.OrdinalIgnoreCase)) continue;
            if (!ArticlePath.IsMatch(uri.AbsolutePath)) continue;

            var url = $"https://www.nytimes.com{uri.AbsolutePath}";
            var title = TitleOf(anchor);
            if (title.Length == 0 || !seen.Add(url)) continue;

            stories.Add(new TopStory
            {
                Title = title,
                Byline = string.Empty,
                Section = NytRssClient.SectionOf(url),
                Url = url,
            });
        }

        return stories;
    }

    private static string TitleOf(IElement anchor)
    {
        var heading = anchor.QuerySelector("h1, h2, h3, h4, p");
        return (heading ?? anchor).TextContent.Trim();
    }
}
