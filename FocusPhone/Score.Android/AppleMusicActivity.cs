using Android.App;
using Android.Content;
using Android.OS;
using Android.Views;
using Android.Webkit;
using Codex.Domain.Credentials;
using Codex.Domain.Design;
using Codex.Domain.Diagnostics;
using Codex.Domain.Music;
using Codex.Domain.Web;
using Codex.Infrastructure.Music;
using Codex.Ui;
using Codex.Ui.Http;
using Codex.Ui.Voice;
using Storyworthtelling.Diagnostics;
using Storyworthtelling.Voice.Health;
using Storyworthtelling.Voice.Secrets;

namespace Score;

/// <summary>
/// Setting up Apple Music and signing in to it. Two steps, and most phones only ever see the second.
///
/// <para><b>The key</b> is the household's: a MusicKit key from the owner's Apple Developer membership, entered once, on one
/// phone. Score signs its developer token with it, checks that Apple takes it, and keeps the key in the vault, where any
/// other phone or a reset one finds it. <b>The sign-in</b> is a person's own, on Apple's own page in a window over this
/// one; the window may go to Apple and nowhere else.</para>
///
/// <para>One status sentence carries both (§6: no spinners).</para>
/// </summary>
[Activity(Label = "Apple Music", Theme = "@style/Theme.FocusPhone.Paper")]
public class AppleMusicActivity : Activity
{
    private const int PickKeyCode = 7411;

    // Apple's key files are a few hundred characters; anything far past that isn't one.
    private const int LongestKeyFile = 8 * 1024;
    private const long ListenEveryMs = 500;

    private readonly ICredentialHealthSink health = HeadCredentialHealth.Store();

    private AppleMusicStore store = null!;
    private AppleMusicAccess access = null!;
    private Handler handler = null!;
    private LinearLayout said = null!;
    private ScrollView scroll = null!;
    private LinearLayout body = null!;
    private FrameLayout windowHost = null!;
    private View framed = null!;

    private string status = string.Empty;
    private string problem = string.Empty;
    private bool working;
    private string teamId = string.Empty;
    private string keyId = string.Empty;
    private string? keyText;

    private AppleMusicPage? page;
    private WebView? window;

    // The sign-in's trail and key action (LOG-LOOP-PLAN.md §4.1, §4.2): every way it ends, with a reason.
    private SignInTrail? trail;
    private KeyAction? signingIn;

    protected override void OnCreate(Bundle? savedInstanceState)
    {
        base.OnCreate(savedInstanceState);
        TapWatch.Attach(this);
        PaperTransitions.Apply(this);
        store = new AppleMusicStore(this);
        access = new AppleMusicAccess(this);
        handler = new Handler(Looper.MainLooper!);
        SetContentView(BuildLayout());
        Render();
        if (store.DeveloperToken is null && !KeyRefused)
        {
            _ = LookInTheVaultAsync();
        }
    }

    protected override void OnDestroy()
    {
        EndSignIn(trail?.ConsentDenied(DateTimeOffset.Now, "the screen was closed"), failure: null);
        base.OnDestroy();
    }

    protected override void OnActivityResult(int requestCode, Result resultCode, Intent? data)
    {
        base.OnActivityResult(requestCode, resultCode, data);
        if (requestCode == PickKeyCode && resultCode == Result.Ok && data?.Data is { } picked)
        {
            ReadKeyFile(picked);
        }
    }

    private bool KeyRefused => HeadCredentialHealth.Store().Load().Get(CredentialIds.AppleMusic).Status == CredentialStatus.Failing;

    private bool NeedsKey => store.DeveloperToken is null || KeyRefused;

    private bool SignedIn => store.UserToken is not null;

    private View BuildLayout()
    {
        var root = new LinearLayout(this) { Orientation = Orientation.Vertical };
        var page = new LinearLayout(this) { Orientation = Orientation.Vertical };

        said = new LinearLayout(this) { Orientation = Orientation.Vertical };
        said.SetPadding(0, PaperTheme.Dp(this, DesignTokens.Space.X4), 0, 0);
        page.AddView(said);

        scroll = new ScrollView(this);
        body = new LinearLayout(this) { Orientation = Orientation.Vertical };
        scroll.AddView(body);
        page.AddView(scroll, new LinearLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, 0) { Weight = 1 });

        windowHost = new FrameLayout(this) { Visibility = ViewStates.Gone };
        page.AddView(windowHost, new LinearLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, 0) { Weight = 1 });

        framed = BinderFrame.Wrap(
            this, "Apple Music", ScoreShellAreas.All[ScoreShellAreas.Settings].Hue, page,
            ScoreShellAreas.All, ScoreShellAreas.Settings, SwitchArea);
        root.AddView(framed, new LinearLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, 0) { Weight = 1 });
        return root;
    }

    private void SwitchArea(int index)
    {
        ScoreActivity.PendingArea = index;
        var intent = new Intent(this, typeof(ScoreActivity));
        intent.AddFlags(ActivityFlags.ReorderToFront);
        StartActivity(intent);
        Finish();
    }

    private void Render()
    {
        if (IsDestroyed)
        {
            return;
        }

        said.RemoveAllViews();
        if (status.Length > 0)
        {
            said.AddView(PaperUi.StatusLine(this, status));
        }

        if (problem.Length > 0)
        {
            said.AddView(PaperUi.ProblemLine(this, problem));
        }

        body.RemoveAllViews();
        if (NeedsKey)
        {
            RenderKey();
        }
        else if (SignedIn)
        {
            body.AddView(PaperUi.Body(this, "Signed in to Apple Music."));
            SetBar(PaperUi.SecondaryButton(this, "Sign out", () => _ = SignOutAsync()));
        }
        else
        {
            body.AddView(PaperUi.Secondary(this,
                "Apple’s own page opens here. Sign in with the Apple Account that has the Apple Music subscription, then allow Score."));
            SetBar(working ? null : PaperUi.PrimaryButton(this, "Sign in to Apple Music", BeginSignIn));
        }
    }

    private void RenderKey()
    {
        body.AddView(PaperUi.Secondary(this,
            "Score needs a MusicKit key from your Apple Developer membership. You enter it once: it’s kept in the vault, " +
            "and your other phone finds it there."));
        body.AddView(Entry("Team ID", teamId, text => teamId = text));
        body.AddView(Entry("Key ID", keyId, text => keyId = text));
        body.AddView(PaperUi.SecondaryButton(this, keyText is null ? "Choose the key file" : "Choose another key file", PickKeyFile));
        body.AddView(PaperUi.Secondary(this, keyText is null ? "It’s named AuthKey and ends in .p8." : "Key file chosen."));
        if (KeyConsoleLink.For(this, CredentialIds.AppleMusic) is { } console)
        {
            body.AddView(console);
        }

        SetBar(working ? null : PaperUi.PrimaryButton(this, "Connect", () => _ = ConnectAsync()));
    }

    private EditText Entry(string hint, string text, Action<string> store)
    {
        var field = PaperUi.MonoField(this, hint);
        field.InputType = Android.Text.InputTypes.ClassText | Android.Text.InputTypes.TextFlagCapCharacters | Android.Text.InputTypes.TextFlagNoSuggestions;
        field.ContentDescription = hint;
        field.Text = text;
        PaperUi.CommitsAsTyped(field, store);
        return field;
    }

    private void SetBar(View? act)
    {
        var close = PaperUi.QuietButton(this, "Close", Finish);
        BinderFrame.SetBar(framed, act is null ? PaperUi.BottomBar(this, close) : PaperUi.BottomBar(this, close, act));
    }

    private void Say(string status, string problem = "", bool working = false)
    {
        this.status = status;
        this.problem = problem;
        this.working = working;
        Render();
    }

    // ---- The key ----

    private async Task LookInTheVaultAsync()
    {
        Say("Looking in the vault…", working: true);
        await access.DeveloperTokenAsync(CancellationToken.None);
        Say(string.Empty);
    }

    private void PickKeyFile()
    {
        var intent = new Intent(Intent.ActionOpenDocument);
        intent.AddCategory(Intent.CategoryOpenable!);
        intent.SetType("*/*"); // Android knows no kind for a .p8
        StartActivityForResult(intent, PickKeyCode);
    }

    private void ReadKeyFile(Android.Net.Uri picked)
    {
        try
        {
            using var stream = ContentResolver!.OpenInputStream(picked);
            var buffer = new byte[LongestKeyFile + 1];
            var read = stream is null ? 0 : stream.ReadAtLeast(buffer, buffer.Length, throwOnEndOfStream: false);
            if (read is 0 or > LongestKeyFile)
            {
                Say(string.Empty, "That file isn’t a MusicKit key. It’s the one Apple named AuthKey, ending in .p8.");
                return;
            }

            keyText = System.Text.Encoding.UTF8.GetString(buffer, 0, read);
            Say(string.Empty);
        }
        catch (Exception e) when (e is IOException or Java.Lang.Exception or UnauthorizedAccessException)
        {
            Say(string.Empty, "Couldn’t read that file: " + PlainError.Describe(e, "the phone"));
        }
    }

    private async Task ConnectAsync()
    {
        var action = TapWatch.Action(ScoreKeyActions.AppleMusicConnect, TimeSpan.FromMinutes(2));
        var key = AppleMusicKey.From(teamId, keyId, keyText ?? string.Empty);
        if ((keyText is null ? "Choose the key file first." : key.Problem()) is { } wrong)
        {
            action.Failed("the key isn’t complete"); // not copy: a log line
            Say(string.Empty, wrong);
            return;
        }

        Say("Asking Apple…", working: true);
        try
        {
            var token = AppleDeveloperToken.Sign(key, DateTimeOffset.UtcNow);
            var check = await new AppleMusicCatalogClient(HeadHttp.Shared, token.Value, AppleMusicCatalogClient.DefaultStorefront)
                .CheckAsync(CancellationToken.None);
            if (check != AppleKeyCheck.Works)
            {
                action.Failed($"Apple’s answer: {check}"); // not copy: a log line
                Say(string.Empty, check == AppleKeyCheck.Refused
                    ? "Apple turned that key away. Check both IDs, and that the key has Media Services on."
                    : "Couldn’t reach Apple. Check you’re online, then try again.");
                return;
            }

            Say("Keeping the key in the vault…", working: true);
            var kept = await access.KeepKeyAsync(key, token, CancellationToken.None);
            health.MarkOk(CredentialIds.AppleMusic);
            action.Succeeded();
            keyText = null;
            Say(kept.Succeeded ? "Connected." : "Connected on this phone.", NotKept(kept));
        }
        catch (Exception e)
        {
            // Its shape only: a message could quote the key.
            HeadLog.Quiet("AppleMusic", "APPLE MUSIC connect failed", e); // not copy: a log line
            action.Failed(e.GetType().Name);
            Say(string.Empty, "Couldn’t connect: " + PlainError.Describe(e, "Apple Music"));
        }
    }

    // The phone works either way. What is at stake is the next reset, and the other phone.
    private static string NotKept(SecretsVaultPublishResult kept) => kept.Status switch
    {
        SecretsVaultPublishStatus.Published => string.Empty,
        SecretsVaultPublishStatus.NoPassphrase =>
            "The key isn’t in the vault, because this phone has no vault passphrase. Keep the key file until it is.",
        SecretsVaultPublishStatus.ReadOnly =>
            "The key isn’t in the vault: this phone can read the household’s vault and can’t change it. Connect on the other phone too.",
        SecretsVaultPublishStatus.VaultUnreadable =>
            "The key isn’t in the vault, because the vault didn’t open. Check the vault passphrase, and keep the key file.",
        _ => "The key isn’t in the vault. " + (kept.Error ?? "Drive couldn’t be reached.") + " Keep the key file.",
    };

    // ---- The sign-in ----

    private void BeginSignIn()
    {
        if (store.DeveloperToken is not { } token)
        {
            Render();
            return;
        }

        signingIn = TapWatch.Action(ScoreKeyActions.AppleMusicSignIn, TimeSpan.FromMinutes(15));
        trail = SignInTrail.Start(
            SignInFlowKinds.AppleMusic, SignInTrail.NewFlowId(), DateTimeOffset.Now,
            clientId: null, redirectUri: null, scopes: [], SignInBrowserPaths.InApp);
        Say("Opening Apple’s sign-in…", working: true);
        page = new AppleMusicPage(this, WebPosture.MusicSignIn, Heard, () => Failed("PAGE_GONE"), new Windows(this)); // not copy: a log word
        page.Say(AppleMusicWire.Configure(token.Value, userToken: null));
        page.Say(AppleMusicWire.SignIn());
    }

    private void Heard(AppleMusicEvent heard)
    {
        switch (heard)
        {
            case AppleMusicEvent.SignedIn signedIn:
                _ = FinishSignInAsync(signedIn.UserToken);
                break;
            case AppleMusicEvent.SignInFailed failed:
                Failed(failed.Code);
                break;
            case AppleMusicEvent.Failed failed:
                if (failed.Failure == StreamFailure.KeyRefused)
                {
                    access.KeyRefused();
                }
                Failed(failed.Code);
                break;
        }
    }

    private void Failed(string code)
    {
        if (trail is null)
        {
            return; // already over: Apple's page also says so when its window closes after a sign-in
        }

        EndSignIn(trail.ProviderError(DateTimeOffset.Now, code, null), code);
        Say(string.Empty, AppleMusicWire.Failure(code) switch
        {
            StreamFailure.Network => "Couldn’t reach Apple. Check you’re online, then try again.",
            StreamFailure.KeyRefused => "Apple turned Score’s key away. Enter it again.",
            _ => "Apple didn’t finish the sign-in. Try again.",
        });
    }

    private async Task FinishSignInAsync(string userToken)
    {
        if (trail is not { } finished)
        {
            return;
        }

        EndSignIn(finished.TokenReceived(DateTimeOffset.Now, [], null, "music-user"), failure: null); // not copy: a log word
        Say("Finishing sign-in…", working: true);
        try
        {
            var token = await access.DeveloperTokenAsync(CancellationToken.None) ?? string.Empty;
            var storefront = await new AppleMusicCatalogClient(HeadHttp.Shared, token, AppleMusicCatalogClient.DefaultStorefront)
                .StorefrontOfAsync(userToken, CancellationToken.None);
            await access.SignedInAsync(userToken, storefront, CancellationToken.None);
        }
        catch (Exception e)
        {
            HeadLog.Quiet("AppleMusic", "APPLE MUSIC sign-in not backed up", e); // not copy: a log line
        }

        // Kept on the phone before anything that could fail; a vault that didn't take the copy has said so in the log.
        Say(string.Empty);
    }

    private async Task SignOutAsync()
    {
        store.SignOut();
        WebStorage.Instance?.DeleteAllData();
        CookieManager.Instance?.RemoveAllCookies(null);
        Say(string.Empty);
        try
        {
            await access.SignOutAsync(CancellationToken.None);
        }
        catch (Exception e)
        {
            HeadLog.Quiet("AppleMusic", "APPLE MUSIC sign-out didn’t reach the vault", e); // not copy: a log line
        }
    }

    // Once per sign-in, however it ends: the trail is written, the tap answered, and Apple's window and Score's page go.
    private void EndSignIn(SignInTrail? finished, string? failure)
    {
        if (finished is null)
        {
            return;
        }

        HeadDiagnostics.Current?.SignIn(finished);
        trail = null;
        if (failure is null)
        {
            signingIn?.Succeeded();
        }
        else
        {
            signingIn?.Failed(failure);
        }

        signingIn = null;
        CloseWindow();
        // A moment later, since this is often the page's own word being heard.
        if (page is { } closing)
        {
            page = null;
            handler.Post(closing.Close);
        }
    }

    // ---- Apple's window ----

    private WebView OpenWindow()
    {
        CloseWindow();
        var opened = new WebView(this);
        PaperWebView.Harden(opened, WebPosture.Browsing, _ => { });
        opened.Settings.DomStorageEnabled = true;
        CookieManager.Instance?.SetAcceptThirdPartyCookies(opened, true);
        opened.SetWebViewClient(new AppleOnly());
        opened.SetWebChromeClient(new Windows(this));
        window = opened;
        windowHost.AddView(opened);
        scroll.Visibility = ViewStates.Gone;
        windowHost.Visibility = ViewStates.Visible;
        opened.RequestFocus();
        Say(string.Empty, working: true);
        handler.PostDelayed(() => Listen(opened), ListenEveryMs);
        return opened;
    }

    // Apple hands the token to the page that opened its window; where the web view lost that link, it is heard here.
    private void Listen(WebView listened)
    {
        if (window != listened)
        {
            return;
        }

        if (AppleMusicSignIn.Allows(listened.Url))
        {
            listened.EvaluateJavascript(AppleMusicSignIn.ListenAtWindow, new Returned(returned =>
            {
                if (window == listened && AppleMusicSignIn.TokenHeard(returned) is { } token)
                {
                    _ = FinishSignInAsync(token);
                }
            }));
        }

        handler.PostDelayed(() => Listen(listened), ListenEveryMs);
    }

    private void CloseWindow()
    {
        if (window is not { } closing)
        {
            return;
        }

        window = null;
        windowHost.RemoveView(closing);
        windowHost.Visibility = ViewStates.Gone;
        scroll.Visibility = ViewStates.Visible;
        handler.Post(closing.Destroy);
    }

    private sealed class Windows(AppleMusicActivity host) : AppleMusicPage.Chrome
    {
        public override bool OnCreateWindow(WebView? view, bool isDialog, bool isUserGesture, Message? resultMsg)
        {
            if (host.trail is null || resultMsg?.Obj is not WebView.WebViewTransport transport)
            {
                return false;
            }

            transport.WebView = host.OpenWindow();
            resultMsg.SendToTarget();
            return true;
        }

        public override void OnCloseWindow(WebView? window)
        {
            if (window == host.window)
            {
                host.CloseWindow();
            }
        }
    }

    private sealed class AppleOnly : WebViewClient
    {
        public override bool ShouldOverrideUrlLoading(WebView? view, IWebResourceRequest? request) =>
            request?.IsForMainFrame != false && !AppleMusicSignIn.Allows(request?.Url?.ToString());
    }

    private sealed class Returned(Action<string?> hear) : Java.Lang.Object, IValueCallback
    {
        public void OnReceiveValue(Java.Lang.Object? value) => hear(value?.ToString());
    }
}
