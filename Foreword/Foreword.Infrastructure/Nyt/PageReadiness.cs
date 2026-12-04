using AngleSharp.Dom;
using AngleSharp.Html.Parser;
using System.Text.RegularExpressions;

namespace Foreword.Infrastructure.Nyt;

/// <summary>
/// Whether a page the web view has loaded is the whole article yet. The first snapshot is the
/// server's preview: a page or so of text and a "verifying access" notice, until the page's own
/// script has checked the subscription and filled in the rest. Taking the first snapshot is what
/// printed articles that stop mid-story.
/// </summary>
public static class PageReadiness
{
    public enum Verdict { Wait, Ready, GiveUp }

    /// <summary>How long one page may take to finish before what is there is taken as it is.</summary>
    public static readonly TimeSpan Patience = TimeSpan.FromSeconds(25);

    private static readonly Regex DatedPath = new(@"^/\d{4}/\d{2}/\d{2}/.+\.html$", RegexOptions.Compiled);

    /// <summary>Only an article waits on hydration; a section front has no body to wait for.</summary>
    public static bool AwaitsHydration(string url) =>
        Uri.TryCreate(url, UriKind.Absolute, out var uri) && DatedPath.IsMatch(uri.AbsolutePath);

    public static Verdict Decide(string html, TimeSpan elapsed)
    {
        var finished = IsFinished(html);
        if (finished) return Verdict.Ready;
        return elapsed >= Patience ? Verdict.GiveUp : Verdict.Wait;
    }

    private static bool IsFinished(string html)
    {
        var document = new HtmlParser().ParseDocument(html);

        // What the reader sees: the page ships its "enable JavaScript" line in <noscript> always.
        foreach (var hidden in document.QuerySelectorAll("script, noscript, style").ToList())
        {
            hidden.Remove();
        }

        var body =
            document.QuerySelector("section[name='articleBody']") ??
            document.QuerySelector("[name='articleBody']") ??
            document.QuerySelector("[data-testid='article-body']") ??
            document.QuerySelector("article");

        if (body is null) return false;

        var paragraphs = body.QuerySelectorAll("p").Select(p => p.TextContent).ToList();
        return paragraphs.Count > 0 && !paragraphs.Any(PaywallNotice.IsNotice);
    }
}
