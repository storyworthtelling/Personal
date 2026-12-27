using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Linq;
using Foreword.Domain.Interfaces;
using Foreword.Domain.Models;

namespace Foreword.Infrastructure.Nyt;

/// <summary>
/// The day's stories from NYT's public RSS feeds, which need no key. It replaces the Top Stories
/// API, which NYT is withdrawing; only the list comes from here, the article itself is still read
/// from its page with the subscriber's session.
/// </summary>
public class NytRssClient : INytTopStoriesClient
{
    private const string HomeFeed = "https://rss.nytimes.com/services/xml/rss/nyt/HomePage.xml";
    private const string OpinionFeed = "https://rss.nytimes.com/services/xml/rss/nyt/Opinion.xml";
    private const string Opinion = "Opinion";

    private static readonly XNamespace DublinCore = "http://purl.org/dc/elements/1.1/";
    private static readonly Regex DatedPath = new(@"^/\d{4}/\d{2}/\d{2}/([^/]+)/", RegexOptions.Compiled);

    private static readonly Dictionary<string, string> Names = new(StringComparer.OrdinalIgnoreCase)
    {
        ["us"] = "U.S.",
        ["nyregion"] = "New York",
        ["t-magazine"] = "T Magazine",
        ["dealbook"] = "DealBook",
    };

    private readonly HttpClient httpClient;

    public NytRssClient(HttpClient httpClient)
    {
        this.httpClient = httpClient;
    }

    public async Task<IReadOnlyList<TopStory>> GetTopNewsStories(int count) =>
        (await Read(HomeFeed)).Where(story => story.Section != Opinion).Take(count).ToList();

    public async Task<IReadOnlyList<TopStory>> GetTopOpinionArticles(int count) =>
        (await Read(OpinionFeed)).Take(count).ToList();

    /// <summary>The desk a story is filed under, read from its address: the segment after the date.</summary>
    public static string SectionOf(string url)
    {
        var path = Uri.TryCreate(url, UriKind.Absolute, out var uri) ? uri.AbsolutePath : url;
        var match = DatedPath.Match(path);
        if (!match.Success) return string.Empty;

        var segment = match.Groups[1].Value;
        if (Names.TryGetValue(segment, out var name)) return name;

        var words = segment.Split('-', StringSplitOptions.RemoveEmptyEntries)
            .Select(word => char.ToUpperInvariant(word[0]) + word[1..]);
        return string.Join(' ', words);
    }

    /// <summary>A video's page has no article to print, so it is never one of the day's stories.</summary>
    private static bool IsVideo(string url) =>
        Uri.TryCreate(url, UriKind.Absolute, out var uri) && uri.AbsolutePath.StartsWith("/video/", StringComparison.OrdinalIgnoreCase);

    private async Task<IReadOnlyList<TopStory>> Read(string feedUrl)
    {
        using var response = await httpClient.GetAsync(feedUrl);
        if (!response.IsSuccessStatusCode)
        {
            throw new HttpRequestException(
                $"NYT RSS feed failed: {(int)response.StatusCode} ({response.StatusCode}) for {feedUrl}",
                inner: null, response.StatusCode);
        }

        var text = await response.Content.ReadAsStringAsync();
        XDocument document;
        try
        {
            document = XDocument.Parse(text);
        }
        catch (XmlException ex)
        {
            throw new HttpRequestException($"NYT RSS feed was not a feed: {feedUrl}", ex);
        }

        if (document.Root?.Name.LocalName != "rss")
        {
            throw new HttpRequestException($"NYT RSS feed was not a feed: {feedUrl}");
        }

        return document.Descendants("item")
            .Select(item => new { item, link = item.Element("link")?.Value.Trim() ?? string.Empty })
            .Where(entry => entry.link.Length > 0 && !IsVideo(entry.link))
            .Select(entry => new TopStory
            {
                Title = entry.item.Element("title")?.Value.Trim() ?? string.Empty,
                Byline = entry.item.Element(DublinCore + "creator")?.Value.Trim() ?? string.Empty,
                Section = SectionOf(entry.link),
                Url = entry.link,
                Abstract = entry.item.Element("description")?.Value.Trim() ?? string.Empty,
            })
            .ToList();
    }
}
