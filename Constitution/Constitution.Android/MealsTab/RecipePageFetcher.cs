using Android.App;
using Android.Webkit;
using Codex.Domain.Web;
using Codex.Ui;
using Constitution.Domain.Recipes.Links;

namespace Constitution.MealsTab;

/// <summary>
/// Loads one recipe page the way a reader would, in a web view that holds the owner's NYT sign-in, and hands back the page's HTML for
/// <see cref="RecipePageReader"/>. The page is read again each second until it holds the recipe (<see cref="RecipePageWait"/>), because the
/// recipe's data may only fill in after the page has checked the account. The web view is the suite's hardened one and is gone when
/// the read is.
/// </summary>
internal sealed class RecipePageFetcher(Activity host)
{
    private static readonly TimeSpan PollEvery = TimeSpan.FromSeconds(1);
    private static readonly TimeSpan ChallengeAllowance = TimeSpan.FromSeconds(30);

    public async Task<string> FetchAsync(string address)
    {
        WebView? view = null;
        host.RunOnUiThread(() =>
        {
            view = new WebView(host);
            PaperWebView.Harden(view, WebPosture.Browsing, _ => { });
            // The posture leaves navigation to the caller: NYT's own pages are followed, everything else is refused.
            view.SetWebViewClient(new NytContainedClient("Read"));
            view.Settings.DomStorageEnabled = true;
            CookieManager.Instance!.SetAcceptCookie(true);
            CookieManager.Instance.SetAcceptThirdPartyCookies(view, true);
            view.LoadUrl(address);
        });

        HeadLog.Info("RecipeLink", $"Read: started on {NytContainedClient.HostOf(address)}");
        var clock = System.Diagnostics.Stopwatch.StartNew();
        var polls = 0;
        var checks = 0;
        var deadline = RecipePageWait.Patience + ChallengeAllowance;
        string? last = null;
        try
        {
            while (clock.Elapsed < deadline)
            {
                await Task.Delay(PollEvery).ConfigureAwait(false);
                var html = await Snapshot(view).ConfigureAwait(false);
                polls++;
                if (html is null)
                {
                    checks++;
                    // Cloudflare's check (the page is titled "nytimes.com") or a page not yet there.
                    continue;
                }

                last = html;
                var verdict = RecipePageWait.Decide(html, clock.Elapsed);
                if (verdict != RecipePageWait.Verdict.Wait)
                {
                    HeadLog.Info("RecipeLink", $"Read: {verdict} after {clock.Elapsed.TotalSeconds:0.#}s, {polls} looks, {checks} on a check page, {html.Length} characters");
                    return html;
                }
            }

            HeadLog.Warn("RecipeLink", $"Read: out of time after {clock.Elapsed.TotalSeconds:0.#}s, {polls} looks, {checks} on a check page, " +
                (last is null ? "never got a page" : $"last page {last.Length} characters"));
            return last ?? throw new HttpRequestException("NYT Cooking didn’t answer in time.");
        }
        finally
        {
            host.RunOnUiThread(() =>
            {
                view?.Destroy();
                view = null;
            });
        }
    }

    private Task<string?> Snapshot(WebView? view)
    {
        var result = new TaskCompletionSource<string?>(TaskCreationOptions.RunContinuationsAsynchronously);
        host.RunOnUiThread(() =>
        {
            if (view is null)
            {
                result.TrySetResult(null);
                return;
            }

            view.EvaluateJavascript(
                "(function() { if (document.title === 'nytimes.com') return null; return document.documentElement.outerHTML; })()",
                new HtmlCallback(result));
        });
        return result.Task;
    }

    private sealed class HtmlCallback(TaskCompletionSource<string?> result) : Java.Lang.Object, IValueCallback
    {
        public void OnReceiveValue(Java.Lang.Object? value)
        {
            var raw = value?.ToString();
            if (raw is null or "null")
            {
                result.TrySetResult(null);
                return;
            }

            // evaluateJavascript hands back a JSON-encoded string.
            try
            {
                result.TrySetResult(System.Text.Json.JsonSerializer.Deserialize<string>(raw) ?? raw);
            }
            catch (System.Text.Json.JsonException)
            {
                result.TrySetResult(raw);
            }
        }
    }
}
