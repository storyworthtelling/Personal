using Hardcover.Domain.Policy;
using Android;
using Android.App;
using Android.Content;
using Android.Content.PM;
using Android.Graphics;
using Android.OS;
using Android.Views;
using Android.Webkit;
using Android.Widget;
using Codex.Domain.Design;
using Hardcover.Domain.Web;
using SuiteRedirect = Codex.Domain.Web.SuiteRedirect;
using WebPosture = Codex.Domain.Web.WebPosture;
using Codex.Ui;

namespace Hardcover;

/// <summary>
/// Moved from Flyleaf in release 2 of the Hardcover move (H6, H38): registered as a web handler now, pinned by the
/// policy from release 3, when the callers retarget to it. Its link rules are Hardcover.Domain's copy; the
/// posture and the suite-redirect hand-back stay Codex's, since Post and the kit read them (H40).
/// The only web surface on the device. Opens a single link (from a QR scan,
/// email, or text) and confines all navigation to the originating link's
/// registrable domain. No URL entry, no tabs. Downloads are the one thing
/// allowed off-domain: a saved file does not open another site, and release/
/// artifact links routinely redirect to a signed storage host on an unrelated
/// domain — so a link the same-domain gate blocks is handed to the system
/// download manager when it points at a file rather than a page.
/// </summary>
[Activity(
    Name = RestrictedBrowserHandoff.Activity,
    Label = "Web",
    Exported = true,
    Theme = "@style/Theme.FocusPhone.Paper")]
// market:// is the Play Store's own link scheme. It is claimed here, not left to the Play Store, so a
// market link from another app lands on this page's Blocked notice (LinkPolicy refuses non-web schemes).
[IntentFilter(
    [Intent.ActionView],
    Categories = [Intent.CategoryDefault, Intent.CategoryBrowsable],
    DataSchemes = ["http", "https", "market"])]
public class RestrictedBrowserActivity : Activity
{
    private const int CameraRequestCode = 4731;

    private WebView? webView;
    private TextView? addressDisplay;
    private string originHost = "the original site";
    private PermissionRequest? pendingCamera;

    protected override void OnCreate(Bundle? savedInstanceState)
    {
        base.OnCreate(savedInstanceState);
        TapWatch.Attach(this);
        PaperTransitions.Apply(this);

        var origin = Intent?.Data?.ToString() is { } raw && Uri.TryCreate(raw, UriKind.Absolute, out var parsed)
            ? parsed
            : null;
        if (origin is null)
        {
            Finish();
            return;
        }
        originHost = origin.Host;

        var layout = new LinearLayout(this) { Orientation = Orientation.Vertical };

        addressDisplay = PaperUi.Mono(this, "");
        addressDisplay.SetTextColor(PaperTheme.InkSoft);
        addressDisplay.SetSingleLine(true);
        addressDisplay.Ellipsize = Android.Text.TextUtils.TruncateAt.End;
        addressDisplay.SetPadding(
            PaperTheme.Dp(this, DesignTokens.Space.X4), PaperTheme.Dp(this, DesignTokens.Space.X3),
            PaperTheme.Dp(this, DesignTokens.Space.X4), PaperTheme.Dp(this, DesignTokens.Space.X3));
        layout.AddView(addressDisplay, new LinearLayout.LayoutParams(
            ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.WrapContent));

        var rule = new View(this);
        rule.SetBackgroundColor(PaperTheme.Hairline);
        layout.AddView(rule, new LinearLayout.LayoutParams(
            ViewGroup.LayoutParams.MatchParent, PaperTheme.Dp(this, DesignTokens.Shape.HairlineDp)));

        webView = new WebView(this);
        layout.AddView(webView, new LinearLayout.LayoutParams(
            ViewGroup.LayoutParams.MatchParent, 0) { Weight = 1 });
        // Pads itself down by the status-bar/display-cutout inset under enforced edge-to-edge
        // (API 35+), so the address bar isn't drawn partly behind the battery/clock icons.
        SetContentView(PaperUi.WrapForTopInset(this, layout));

        var policy = LinkPolicy.CreateDefault();
        ConfigureWebView(webView, origin, policy);
        // Gate the ARRIVAL url too, not just later navigations: ShouldOverrideUrlLoading fires only on
        // subsequent loads, so a link that lands straight on a blocked social/adult domain (e.g.
        // facebook.com) would otherwise load. Run it through the same gate first.
        if (policy.IsNavigationAllowed(origin, origin))
        {
            webView.LoadUrl(origin.ToString());
        }
        else
        {
            ShowBlockedPage(origin.ToString());
        }
    }

    private void ConfigureWebView(WebView view, Uri origin, LinkPolicy policy)
    {
        // The hardening itself lives in Codex.Ui's PaperWebView, shared with Post's mail
        // reader. Two WebViews configured separately is two places to get wrong, and the
        // one that gets forgotten is the one that gets exploited. What differs here is only
        // the posture: this is a browser, so script runs and a link may navigate in place —
        // which is why this keeps its own client rather than taking the leave-always one.
        PaperWebView.Harden(view, WebPosture.Browsing, onLinkOut: _ => { });

        view.SetDownloadListener(new DownloadStartListener(this));
        view.SetWebViewClient(new SameDomainWebViewClient(this, policy, origin));
        // Without a chrome client the WebView refuses every camera request outright.
        view.SetWebChromeClient(new PermissionChromeClient(this, policy, origin));
    }

    /// <summary>
    /// A page asked for a device permission. <see cref="WebPermissionPlan"/> decides what may be
    /// granted; when the app does not yet hold the camera, the phone's own prompt is shown here and
    /// the page's request is answered once the owner has replied.
    /// </summary>
    public void AnswerPermissionRequest(PermissionRequest request, LinkPolicy policy, Uri origin)
    {
        var originAllowed = request.Origin?.ToString() is { } pageOrigin
            && Uri.TryCreate(pageOrigin, UriKind.Absolute, out var requester)
            && policy.IsNavigationAllowed(origin, requester);
        var cameraGranted = CheckSelfPermission(Manifest.Permission.Camera) == Permission.Granted;
        var verdict = WebPermissionPlan.Decide(request.GetResources() ?? [], cameraGranted, originAllowed);

        if (verdict.NeedsCameraPrompt)
        {
            // Only one page asks at a time; a request waiting behind another is refused rather than queued.
            pendingCamera?.Deny();
            pendingCamera = request;
            RequestPermissions([Manifest.Permission.Camera], CameraRequestCode);
            return;
        }

        if (verdict.Grant.Count > 0)
        {
            request.Grant(verdict.Grant.ToArray());
        }
        else
        {
            request.Deny();
        }
    }

    public override void OnRequestPermissionsResult(int requestCode, string[] permissions, Permission[] grantResults)
    {
        if (requestCode == CameraRequestCode && pendingCamera is { } request)
        {
            pendingCamera = null;
            var granted = grantResults.Length > 0 && grantResults[0] == Permission.Granted;
            if (granted)
            {
                request.Grant([WebPermissionPlan.VideoCapture]);
            }
            else
            {
                request.Deny();
            }
        }

        base.OnRequestPermissionsResult(requestCode, permissions, grantResults);
    }

    protected override void OnDestroy()
    {
        // A page still waiting on the owner's answer when the browser closes is refused, not left hanging.
        pendingCamera?.Deny();
        pendingCamera = null;
        base.OnDestroy();
    }

    public void ShowAddress(string url)
    {
        addressDisplay!.Text = url;
        // A one-line text change need not lay anything out, so the tap watch is told the page moved.
        TapWatch.Status();
    }

    private void ShowStatus(string message) => addressDisplay!.Text = message;

    /// <summary>
    /// Hands a URL to the system download manager, saving it to the public
    /// Downloads folder. Called for links the browser recognises as files —
    /// including cross-domain ones the same-domain navigation gate rejects.
    /// </summary>
    public void StartDownload(string url, string? userAgent, string? contentDisposition, string? mimeType)
    {
        var target = Android.Net.Uri.Parse(url);
        if (target is null)
        {
            return;
        }

        var fileName = URLUtil.GuessFileName(url, contentDisposition, mimeType);
        var request = new DownloadManager.Request(target);
        request.SetTitle(fileName);
        request.SetDescription(originHost);
        request.SetNotificationVisibility(DownloadVisibility.VisibleNotifyCompleted);
        request.SetDestinationInExternalPublicDir(Android.OS.Environment.DirectoryDownloads, fileName);
        if (!string.IsNullOrEmpty(mimeType))
        {
            request.SetMimeType(mimeType);
        }

        // The signed URL self-authenticates, but carry the session cookies and
        // user agent so same-origin downloads behind a login work too.
        var cookies = CookieManager.Instance?.GetCookie(url);
        if (!string.IsNullOrEmpty(cookies))
        {
            request.AddRequestHeader("Cookie", cookies);
        }
        if (!string.IsNullOrEmpty(userAgent))
        {
            request.AddRequestHeader("User-Agent", userAgent);
        }

        ((DownloadManager)GetSystemService(DownloadService)!).Enqueue(request);
        ShowStatus($"Saving {fileName} to Downloads…");
    }

    /// <summary>
    /// Hands a suite app's OAuth redirect to that app and closes, the way a Custom Tab does:
    /// the sign-in is finished, and this page has nothing left to show.
    /// </summary>
    public void HandBack(string redirect, string? targetPackage = null)
    {
        try
        {
            var intent = new Intent(Intent.ActionView, Android.Net.Uri.Parse(redirect));
            if (targetPackage is not null)
            {
                intent.SetPackage(targetPackage);
            }

            StartActivity(intent);
            Finish();
        }
        catch (ActivityNotFoundException)
        {
            // The app that asked for the sign-in is not installed to receive it.
            if (Uri.TryCreate(redirect, UriKind.Absolute, out var redirectUri))
            {
                HeadDiagnostics.Current?.SignIn(RedirectHop.Blocked(redirectUri, "no app installed to receive it", DateTimeOffset.Now));
            }
            ShowBlockedPage(redirect);
        }
    }

    public void ShowBlockedPage(string blockedUrl)
    {
        // Styled entirely from DesignTokens; fonts come from the shared assets
        // via the android_asset base URL, with system fallbacks.
        webView!.LoadDataWithBaseURL("file:///android_asset/", $$"""
            <html><head><style>
            @font-face { font-family: 'Source Serif 4'; src: url('{{DesignTokens.FontAssets.SerifSemibold}}'); }
            @font-face { font-family: 'Source Sans 3'; src: url('{{DesignTokens.FontAssets.SansRegular}}'); }
            @font-face { font-family: 'Cascadia Code'; src: url('{{DesignTokens.FontAssets.Mono}}'); }
            body { background: {{DesignTokens.Paper}}; color: {{DesignTokens.Ink}};
                   font-family: 'Source Sans 3', sans-serif; padding: 2em 1.5em; }
            h2 { font-family: 'Source Serif 4', serif; font-weight: 600; }
            .card { background: {{DesignTokens.PaperDeep}}; border-left: 3px solid {{DesignTokens.Accent}};
                    border-radius: 6px; padding: 1em 1.25em; }
            .url { word-break: break-all; color: {{DesignTokens.InkMuted}};
                   font-family: 'Cascadia Code', monospace; font-size: 0.85em; }
            </style></head><body>
            <h2>Blocked</h2>
            <div class="card">This page stays on <b>{{originHost}}</b>. The link below leads elsewhere and was not opened.</div>
            <p class="url">{{WebUtility.HtmlEncode(blockedUrl)}}</p>
            </body></html>
            """, "text/html", "utf-8", null);
    }

    public override void OnBackPressed()
    {
        if (webView?.CanGoBack() == true)
        {
            webView.GoBack();
        }
        else
        {
            base.OnBackPressed();
        }
    }

    private static class WebUtility
    {
        public static string HtmlEncode(string s) => System.Net.WebUtility.HtmlEncode(s);
    }

    private class SameDomainWebViewClient : WebViewClient
    {
        private readonly RestrictedBrowserActivity activity;
        private readonly LinkPolicy policy;
        private readonly Uri origin;

        public SameDomainWebViewClient(RestrictedBrowserActivity activity, LinkPolicy policy, Uri origin)
        {
            this.activity = activity;
            this.policy = policy;
            this.origin = origin;
        }

        public override bool ShouldOverrideUrlLoading(WebView? view, IWebResourceRequest? request)
        {
            var target = request?.Url?.ToString();
            if (target is not null && Uri.TryCreate(target, UriKind.Absolute, out var targetUri)
                && policy.IsNavigationAllowed(origin, targetUri))
            {
                return false;
            }

            // A suite app's own sign-in redirect (Score's TIDAL code coming back) goes to that
            // app rather than to the Blocked page — the one non-web scheme handed on.
            if (target is not null && Uri.TryCreate(target, UriKind.Absolute, out var redirectUri)
                && SuiteRedirect.IsSuiteRedirect(redirectUri))
            {
                // §4.2: the hop, keyed by the redirect's state so the app's own trail joins it.
                HeadLog.Info("SignIn", RedirectHop.Handed(redirectUri, redirectUri.Scheme, DateTimeOffset.Now).ToLogText());
                activity.HandBack(target);
                return true;
            }

            // A third-party app's sign-in callback (Chick-fil-A's cfa://) goes to that app's package only.
            if (target is not null && Uri.TryCreate(target, UriKind.Absolute, out var appUri)
                && SuiteRedirect.AppRedirectPackage(appUri) is { } appPackage)
            {
                HeadLog.Info("SignIn", RedirectHop.Handed(appUri, appPackage, DateTimeOffset.Now).ToLogText());
                activity.HandBack(target, appPackage);
                return true;
            }

            // A same-domain page loads above; anything else is off-limits — unless
            // it is a file to save, which crosses domains without opening a site.
            if (target is not null && Uri.TryCreate(target, UriKind.Absolute, out var downloadUri)
                && DownloadHeuristics.IsDownloadUrl(downloadUri))
            {
                activity.StartDownload(target, null, DownloadHeuristics.ReadContentDisposition(downloadUri), null);
            }
            else
            {
                if (target is not null && Uri.TryCreate(target, UriKind.Absolute, out var blockedUri)
                    && RedirectHop.IsSignInAnswer(blockedUri))
                {
                    HeadDiagnostics.Current?.SignIn(RedirectHop.Blocked(blockedUri, "not an allowed host or a suite redirect", DateTimeOffset.Now));
                }
                activity.ShowBlockedPage(target ?? "(unparseable URL)");
            }
            return true;
        }

        // Said when the navigation begins, not only once it has loaded: the tap that started it was answered.
        public override void OnPageStarted(WebView? view, string? url, Android.Graphics.Bitmap? favicon)
        {
            base.OnPageStarted(view, url, favicon);
            if (url is not null)
            {
                activity.ShowAddress(url);
            }
        }

        public override void OnPageFinished(WebView? view, string? url)
        {
            base.OnPageFinished(view, url);
            if (url is not null)
            {
                activity.ShowAddress(url);
            }
        }
    }

    private class PermissionChromeClient(RestrictedBrowserActivity activity, LinkPolicy policy, Uri origin) : WebChromeClient
    {
        public override void OnPermissionRequest(PermissionRequest? request)
        {
            if (request is not null)
            {
                activity.AnswerPermissionRequest(request, policy, origin);
            }
        }
    }

    private class DownloadStartListener : Java.Lang.Object, IDownloadListener
    {
        private readonly RestrictedBrowserActivity activity;

        public DownloadStartListener(RestrictedBrowserActivity activity)
        {
            this.activity = activity;
        }

        // Fires when the WebView itself resolves a load to a file (an allowed
        // same-domain link, or a redirect it followed internally). Cross-domain
        // links the navigation gate intercepts are downloaded from there instead.
        public void OnDownloadStart(string? url, string? userAgent, string? contentDisposition,
            string? mimetype, long contentLength)
        {
            if (url is not null)
            {
                activity.StartDownload(url, userAgent, contentDisposition, mimetype);
            }
        }
    }
}
