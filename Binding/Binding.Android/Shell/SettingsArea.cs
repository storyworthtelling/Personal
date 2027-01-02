using Android.Views;
using Android.Widget;
using Binding.Domain.Diagnostics;
using Binding.Domain.Things;
using Binding.Things;
using Codex.Domain.Design;
using Codex.Ui;
using Codex.Ui.Voice;
using Storyworthtelling.Google.Android;
using Storyworthtelling.Materials;
using Storyworthtelling.Updates;

namespace Binding.Shell;

/// <summary>
/// Settings, exactly as every app's (owner's ruling), and the pages its Things group opens: the list, finding, and mending one.
/// Connections is here for the vault and the weekly logs.
/// </summary>
public sealed class SettingsArea(MainActivity host) : BindingArea(host)
{
    private const string ThingsGroup = "Things";
    private static readonly TimeSpan SignInWithin = TimeSpan.FromMinutes(2);

    private readonly Stack<(ThingPage Page, string Back)> pages = new();
    private SettingsAccordion? accordion;
    private string? problem;
    private bool showing;

    public override BinderArea Tab => new("Settings", TabGlyphs.Settings, PaperTheme.ResolvedMark, PaperTheme.ResolvedFill);

    private ThingPage? Page => pages.TryPeek(out var top) ? top.Page : null;

    public override string Title => Page?.Title ?? base.Title;

    public override string? HeaderBack => pages.TryPeek(out var top) ? top.Back : null;

    public override string? HeaderLine => Page?.Line;

    public override View? BuildBottomBar() => Page?.BuildBottomBar();

    public override View BuildView() => Page?.BuildView() ?? Groups();

    public override bool GoBack()
    {
        if (!pages.TryPop(out var left))
        {
            return false;
        }

        left.Page.Hide();
        Page?.Show();
        return true;
    }

    public override void OnShown(bool showing)
    {
        this.showing = showing;
        if (showing)
        {
            Page?.Show();
        }
        else
        {
            Page?.Hide();
        }
    }

    public void OpenThings()
    {
        while (GoBack())
        {
        }

        Open(new ThingsPage(Host, Overlay, Refresh, OpenFind, OpenMend), "Settings");
    }

    public void OpenFind() => Open(new FindPage(Host, Overlay, Refresh, OpenThings), Page?.Title ?? "Settings");

    private void OpenMend(string key) => Open(new MendPageView(Host, Overlay, Refresh, key, Back), Page?.Title ?? "Settings");

    private void Back()
    {
        GoBack();
        Invalidate();
    }

    private void Open(ThingPage page, string back)
    {
        Page?.Hide();
        pages.Push((page, back));
        Invalidate();
        if (showing)
        {
            page.Show();
        }
    }

    // Work that finishes after the screen has gone has nothing to draw on.
    private void Refresh()
    {
        if (!Host.IsFinishing && !Host.IsDestroyed)
        {
            Invalidate();
        }
    }

    private View Groups()
    {
        var scroll = new ScrollView(Host);
        var column = new LinearLayout(Host) { Orientation = Orientation.Vertical };
        scroll.AddView(column);
        var desk = BindingApplication.Things;
        accordion ??= new SettingsAccordion(Host, Invalidate, VoiceGoogleAccount.IsSignedIn ? ThingsGroup : SettingsAnatomy.Connections);
        accordion.Draw(column,
        [
            new SettingsSection(SettingsAnatomy.Connections, null, Connections),
            new SettingsSection(SettingsAnatomy.Vault, null, Vault),
            new SettingsSection(ThingsGroup, ThingWords.Count(desk.Book, desk.Now), body =>
            {
                body.AddView(Row("See them all", OpenThings));
                body.AddView(Row("Add something new", OpenFind));
            }),
            new SettingsSection(SettingsAnatomy.Diagnostics, null, body =>
                body.AddView(PaperUi.SecondaryButton(Host, "Open diagnostics", () => LoopDiagnosticsActivity.Open(Host)))),
        ]);

        column.AddView(PaperUi.BuildNumber(Host, "Binding"), new LinearLayout.LayoutParams(
            ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.WrapContent)
        {
            TopMargin = PaperTheme.Dp(Host, DesignTokens.Space.X8),
        });
        return scroll;
    }

    private TextView Row(string words, Action open)
    {
        var row = PaperUi.Body(Host, words);
        row.Gravity = GravityFlags.CenterVertical;
        row.SetMinimumHeight(PaperTheme.Dp(Host, DesignTokens.Shape.TouchTargetDp));
        row.SetPadding(PaperTheme.Dp(Host, DesignTokens.Space.X3), 0, 0, 0);
        row.Clickable = true;
        row.Focusable = true;
        row.Click += (_, _) => open();
        return row;
    }

    private void Vault(LinearLayout body)
    {
        body.AddView(PaperUi.Label(Host, "Vault passphrase"));
        var passphrase = PaperUi.MonoField(Host, "the same words in every app");
        passphrase.Text = VaultPassphraseStore.Passphrase;
        PaperUi.CommitsAsTyped(passphrase, text => VaultPassphraseStore.Passphrase = text);
        body.AddView(passphrase);
        body.AddView(PaperUi.Secondary(Host, "Shown in the clear on purpose: it’s the one secret the vault can’t hold."));
    }

    private void Connections(LinearLayout body)
    {
        body.AddView(PaperUi.Label(Host, "Google account"));
        body.AddView(PaperUi.Body(Host, !VoiceGoogleAccount.IsSignedIn ? "Not signed in."
            : GoogleSignInHealth.NeedsSignIn() ? $"{VoiceGoogleAccount.Email}. Google turned the sign-in away."
            : VoiceGoogleAccount.Email));
        body.AddView(PaperUi.SecondaryButton(Host,
            VoiceGoogleAccount.IsSignedIn ? GoogleSignInHealth.ButtonLabel("Use another account") : "Sign in", SignIn));
        body.AddView(PaperUi.Secondary(Host,
            "For your vault and the weekly logs. Finding and switching your things needs no account, and the list of them stays on this phone."));
        if (!VoiceGoogleAccount.IsSignedIn)
        {
            body.AddView(PaperUi.Secondary(Host,
                "If Google sign-in fails, this build isn’t registered with Google yet. Register it in the Google Cloud project with:\n\n"
                + $"Package: {AppSigningInfo.PackageName}\nSigning fingerprint: {AppSigningInfo.Sha1Fingerprint()}"));
        }

        if (problem is not null)
        {
            body.AddView(PaperUi.ProblemLine(Host, problem));
        }
    }

    private async void SignIn()
    {
        var watched = TapWatch.Action(BindingKeyActions.SignIn, SignInWithin);
        try
        {
            await Host.Account.SignIn(Host);
            problem = null;
            watched.Succeeded();
        }
        catch (Exception e)
        {
            watched.Failed(e.GetType().Name);
            problem = $"Couldn’t sign in: {Storyworthtelling.Diagnostics.PlainError.Describe(e, "Google")}";
        }

        Refresh();
    }
}
