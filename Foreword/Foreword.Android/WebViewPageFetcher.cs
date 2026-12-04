using System.Diagnostics;
using Webkit = global::Android.Webkit;
using Microsoft.Extensions.Logging;
using Foreword.Infrastructure.Nyt;

namespace Foreword.Android;

public class WebViewPageFetcher(ILogger<WebViewPageFetcher> logger) : IArticlePageFetcher
{
    // The page may be a challenge for a while before it is the article; this is that allowance on top
    // of PageReadiness.Patience, which is the time the article itself gets to fill in.
    private static readonly TimeSpan ChallengeAllowance = TimeSpan.FromSeconds(35);
    private static readonly TimeSpan PollEvery = TimeSpan.FromSeconds(1);

    public async Task<string> FetchPageHtmlAsync(string url)
    {
        var cookie = CredentialStore.NytSessionCookie;
        if (!string.IsNullOrEmpty(cookie))
        {
            // Set against a real address: a bare ".nytimes.com" is not one the cookie jar can place it for.
            Webkit.CookieManager.Instance!.SetAcceptCookie(true);
            Webkit.CookieManager.Instance.SetCookie("https://www.nytimes.com",
                $"NYT-S={cookie}; Domain=.nytimes.com; Path=/; Secure");
            Webkit.CookieManager.Instance.Flush();
        }

        logger.LogInformation("Navigating to {Url}", url);

        var failed = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        Webkit.WebView? webView = null;

        MainThread.BeginInvokeOnMainThread(() =>
        {
            var context = global::Android.App.Application.Context;
            webView = new Webkit.WebView(context);
            webView.Settings.JavaScriptEnabled = true;
            webView.Settings.DomStorageEnabled = true;
            Webkit.CookieManager.Instance!.SetAcceptThirdPartyCookies(webView, true);
            webView.SetWebViewClient(new ArticleWebViewClient(failed, logger));
            webView.LoadUrl(url);
        });

        var clock = Stopwatch.StartNew();
        var deadline = PageReadiness.Patience + ChallengeAllowance;
        var waitsForArticle = PageReadiness.AwaitsHydration(url);

        try
        {
            // The first snapshot is the server's preview, so the page is read again until it is the
            // whole article: the preview ends in "verifying access" and the rest follows once the page's
            // own script has accepted the subscription.
            while (clock.Elapsed < deadline)
            {
                await Task.Delay(PollEvery);
                if (failed.Task.IsFaulted) await failed.Task;

                var html = await Snapshot(webView);
                if (html is null)
                {
                    // Cloudflare's challenge (title 'nytimes.com') or a page not yet there.
                    continue;
                }

                if (!waitsForArticle) return html;

                switch (PageReadiness.Decide(html, clock.Elapsed))
                {
                    case PageReadiness.Verdict.Ready:
                        logger.LogInformation("Page complete after {Seconds:0.0}s ({Length} chars)", clock.Elapsed.TotalSeconds, html.Length);
                        return html;
                    case PageReadiness.Verdict.GiveUp:
                        logger.LogWarning("Page still verifying access after {Seconds:0}s; taking it as it is: {Url}", clock.Elapsed.TotalSeconds, url);
                        return html;
                }
            }

            logger.LogWarning("Page load timed out for {Url}", url);
            throw new HttpRequestException($"NYT article fetch timed out for {url}");
        }
        finally
        {
            MainThread.BeginInvokeOnMainThread(() =>
            {
                webView?.Destroy();
                webView = null;
            });
        }
    }

    private static Task<string?> Snapshot(Webkit.WebView? view)
    {
        var tcs = new TaskCompletionSource<string?>(TaskCreationOptions.RunContinuationsAsynchronously);
        MainThread.BeginInvokeOnMainThread(() =>
        {
            if (view is null)
            {
                tcs.TrySetResult(null);
                return;
            }

            view.EvaluateJavascript(
                "(function() { " +
                "  if (document.title === 'nytimes.com') return null; " +
                "  return document.documentElement.outerHTML; " +
                "})()",
                new HtmlExtractCallback(tcs));
        });
        return tcs.Task;
    }

    private sealed class ArticleWebViewClient(TaskCompletionSource<bool> failed, ILogger logger)
        : Webkit.WebViewClient
    {
        public override void OnReceivedError(Webkit.WebView? view, Webkit.IWebResourceRequest? request,
            Webkit.WebResourceError? error)
        {
            if (request?.IsForMainFrame == true)
            {
                logger.LogWarning("WebView error for {Url}: {Error}", request.Url, error?.Description);
                failed.TrySetException(new HttpRequestException(
                    $"WebView navigation error: {error?.Description} for {request.Url}"));
            }
        }
    }

    private sealed class HtmlExtractCallback(TaskCompletionSource<string?> tcs) : Java.Lang.Object, Webkit.IValueCallback
    {
        public void OnReceiveValue(Java.Lang.Object? value)
        {
            var raw = value?.ToString();
            if (raw == null || raw == "null")
            {
                tcs.TrySetResult(null);
                return;
            }

            // evaluateJavascript returns a JSON-encoded string — unwrap it
            try
            {
                tcs.TrySetResult(System.Text.Json.JsonSerializer.Deserialize<string>(raw) ?? raw);
            }
            catch
            {
                tcs.TrySetResult(raw);
            }
        }
    }
}
