using Android.Content;
using Android.Views;
using Android.Webkit;
using Android.Widget;
using Codex.Domain.Design;
using Codex.Domain.Web;
using Codex.Ui;
using Constitution.Domain.Recipes.Links;

namespace Constitution.MealsTab;

/// <summary>
/// NYT's own sign-in, in the suite's hardened web view, so the session is the web view's cookie jar and the recipe fetch reads the same
/// one. The owner signs in the way they do on nytimes.com; no password is typed into or kept by Constitution. The area holds the web view
/// between redraws, since the page is rebuilt on every render and a new view would lose a half-finished sign-in.
/// </summary>
internal sealed class NytSignInPage : LinearLayout
{
    public const string LoginAddress = "https://myaccount.nytimes.com/auth/login";
    public const string SiteAddress = "https://www.nytimes.com";

    public NytSignInPage(Context context, WebView web) : base(context)
    {
        Orientation = Orientation.Vertical;
        AddView(PaperUi.Heading(context, RecipePasteText.SignInHeading));
        AddView(PaperUi.BodyMuted(context, RecipePasteText.SignInNote));

        (web.Parent as ViewGroup)?.RemoveView(web);
        var margin = PaperTheme.Dp(context, DesignTokens.Space.X8);
        AddView(web, new LayoutParams(ViewGroup.LayoutParams.MatchParent, 0, 1f) { TopMargin = margin });
    }

    /// <summary>A hardened web view on NYT's sign-in, which stays in its own window for redirects.</summary>
    public static WebView Open(Context context)
    {
        var web = new WebView(context);
        PaperWebView.Harden(web, WebPosture.Browsing, _ => { });
        web.SetWebViewClient(new NytContainedClient("Sign-in"));
        web.Settings.DomStorageEnabled = true;
        CookieManager.Instance!.SetAcceptCookie(true);
        CookieManager.Instance.SetAcceptThirdPartyCookies(web, true);
        web.LoadUrl(LoginAddress);
        return web;
    }

    /// <summary>Whether the cookie jar now holds an NYT session.</summary>
    public static bool IsSignedIn()
    {
        var signedIn = NytSession.IsSignedIn(CookieManager.Instance?.GetCookie(SiteAddress));
        HeadLog.Info("RecipeLink", "Sign-in: asked whether signed in, " + (signedIn ? "yes" : "no"));
        return signedIn;
    }
}
