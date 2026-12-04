using Android.Graphics;
using Android.Webkit;
using Codex.Ui;
using Constitution.Domain.Recipes.Links;

namespace Constitution.MealsTab;

/// <summary>
/// The web client for NYT's recipe page and sign-in: it follows NYT's own https pages (<see cref="NytHosts"/>) and refuses everything
/// else, so a redirect or link can't carry the owner's session off the site. It also says what happened, because none of this has met a
/// real page: hosts, status codes and counts only, never an address's path, a cookie or any page text.
/// </summary>
internal sealed class NytContainedClient(string what) : WebViewClient
{
    private const string LogTag = "RecipeLink";

    public override bool ShouldOverrideUrlLoading(WebView? view, IWebResourceRequest? request)
    {
        var url = request?.Url?.ToString();
        if (url is not null && Uri.TryCreate(url, UriKind.Absolute, out var target) && NytHosts.Allows(target))
        {
            return false;
        }

        HeadLog.Warn(LogTag, $"{what}: refused a move to {HostOf(url)} ({request?.Url?.Scheme ?? "no scheme"})");
        return true;
    }

    public override void OnPageFinished(WebView? view, string? url)
    {
        // Whether the jar holds NYT's session cookie, as a yes or no: the answer to "is the sign-in what is failing".
        var cookie = CookieManager.Instance?.GetCookie("https://www.nytimes.com");
        HeadLog.Info(LogTag, $"{what}: page finished on {HostOf(url)}, NYT session cookie {(NytSession.IsSignedIn(cookie) ? "present" : "absent")}");
    }

    public override void OnReceivedError(WebView? view, IWebResourceRequest? request, WebResourceError? error)
    {
        if (request?.IsForMainFrame == true)
        {
            HeadLog.Warn(LogTag, $"{what}: the page failed to load on {HostOf(request.Url?.ToString())}, error {(int?)error?.ErrorCode}");
        }
    }

    public override void OnReceivedHttpError(WebView? view, IWebResourceRequest? request, WebResourceResponse? errorResponse)
    {
        if (request?.IsForMainFrame == true)
        {
            HeadLog.Warn(LogTag, $"{what}: {HostOf(request.Url?.ToString())} answered {errorResponse?.StatusCode}");
        }
    }

    public override bool OnRenderProcessGone(WebView? view, RenderProcessGoneDetail? detail)
    {
        HeadLog.Warn(LogTag, $"{what}: the web view's renderer ended ({(detail?.DidCrash() == true ? "crashed" : "reclaimed")})");
        return true;
    }

    internal static string HostOf(string? url) =>
        Uri.TryCreate(url, UriKind.Absolute, out var parsed) ? parsed.Host : "an unreadable address";
}
