using Android.Content;
using Android.OS;
using Android.Webkit;
using Codex.Domain.Music;
using Codex.Domain.Web;
using Codex.Ui;

namespace Score;

/// <summary>
/// Score's page for Apple Music (<c>Assets/apple-music.html</c>) in a web view, and the one port it talks through. Apple
/// gives other apps whole songs only through its own script, so the page is where the player and the sign-in live.
///
/// <para>The page is Score's own file, answered at a secure address no one else can answer
/// (<see cref="AppleMusicSignIn.PageUrl"/>), since Apple's encrypted playback and sign-in both need one. It has no
/// JavaScript interface into the app: what it says is read by <see cref="AppleMusicWire"/>, which passes over anything
/// it doesn't know. Main thread only.</para>
/// </summary>
internal sealed class AppleMusicPage
{
    private const string Asset = "apple-music.html"; // not copy: an asset's name
    private const string Greeting = "score"; // not copy: the word the page takes its port on

    private readonly Action<AppleMusicEvent> heard;
    private readonly Action gone;
    private readonly List<string> waiting = [];
    private WebMessagePort? port;
    private bool closed;

    public AppleMusicPage(Context context, WebPosture posture, Action<AppleMusicEvent> heard, Action gone, WebChromeClient chrome)
    {
        this.heard = heard;
        this.gone = gone;
        View = new WebView(context);
        PaperWebView.Harden(View, posture, onLinkOut: _ => { });
        View.Settings.DomStorageEnabled = true; // MusicKit keeps what it knows there
        CookieManager.Instance?.SetAcceptThirdPartyCookies(View, true);
        View.SetWebViewClient(new Client(this));
        View.SetWebChromeClient(chrome);
        View.LoadUrl(AppleMusicSignIn.PageUrl);
    }

    public WebView View { get; }

    /// <summary>Says something to the page, once it is there to hear it.</summary>
    public void Say(string message)
    {
        if (closed)
        {
            return;
        }

        if (port is null)
        {
            waiting.Add(message);
            return;
        }

        port.PostMessage(new WebMessage(message));
    }

    public void Close()
    {
        if (closed)
        {
            return;
        }

        closed = true;
        port?.Close();
        View.StopLoading();
        View.Destroy();
    }

    private void Greet()
    {
        if (closed || port is not null || View.CreateWebMessageChannel() is not { Length: 2 } ends)
        {
            return;
        }

        port = ends[0];
        port.SetWebMessageCallback(new Ear(this));
        View.PostWebMessage(new WebMessage(Greeting, [ends[1]]), Android.Net.Uri.Parse(AppleMusicSignIn.PageOrigin)!);
        foreach (var message in waiting)
        {
            port.PostMessage(new WebMessage(message));
        }
        waiting.Clear();
    }

    private sealed class Ear(AppleMusicPage page) : WebMessagePort.WebMessageCallback
    {
        public override void OnMessage(WebMessagePort? port, WebMessage? message)
        {
            if (!page.closed && AppleMusicWire.Read(message?.Data) is { } said)
            {
                page.heard(said);
            }
        }
    }

    private sealed class Client(AppleMusicPage page) : WebViewClient
    {
        // The page goes nowhere.
        public override bool ShouldOverrideUrlLoading(WebView? view, IWebResourceRequest? request) => request?.IsForMainFrame != false;

        // Off the main thread. Only Score's own page is answered here; Apple's script and its songs come from Apple.
        public override WebResourceResponse? ShouldInterceptRequest(WebView? view, IWebResourceRequest? request)
        {
            if (request?.Url?.ToString() is not { } url || !url.StartsWith(AppleMusicSignIn.PageOrigin, StringComparison.Ordinal))
            {
                return base.ShouldInterceptRequest(view, request);
            }

            return url == AppleMusicSignIn.PageUrl
                ? new("text/html", "utf-8", Android.App.Application.Context.Assets!.Open(Asset))
                : new("text/plain", "utf-8", 404, "Not Found", null, new MemoryStream());
        }

        public override void OnPageFinished(WebView? view, string? url)
        {
            base.OnPageFinished(view, url);
            page.Greet();
        }

        // Android may end the page's own process for memory. Left alone, that ends Score too.
        public override bool OnRenderProcessGone(WebView? view, RenderProcessGoneDetail? detail)
        {
            page.Close();
            page.gone();
            return true;
        }
    }

    /// <summary>
    /// Lets the page play Apple's encrypted songs, and nothing else it might ask for. Refused, Apple plays half-minute
    /// clips instead.
    /// </summary>
    internal class Chrome : WebChromeClient
    {
        public override void OnPermissionRequest(PermissionRequest? request)
        {
            if (request is null)
            {
                return;
            }

            var asks = request.GetResources() ?? [];
            if (request.Origin?.ToString()?.TrimEnd('/') == AppleMusicSignIn.PageOrigin
                && asks.Contains(PermissionRequest.ResourceProtectedMediaId))
            {
                request.Grant([PermissionRequest.ResourceProtectedMediaId]);
                return;
            }

            request.Deny();
        }
    }
}
