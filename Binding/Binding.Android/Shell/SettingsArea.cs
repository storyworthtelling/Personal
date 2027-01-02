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
using Storyworthtelling.Things;
using Storyworthtelling.Updates;
using Storyworthtelling.Voice.Health;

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
    private (string Id, string Secret)? typed;
    private bool asking;
    private string? smartLifeDone;
    private string? smartLifeProblem;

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
            smartLifeDone = null;
        }
    }

    public void OpenThings()
    {
        while (GoBack())
        {
        }

        Open(new ThingsPage(Host, Overlay, Refresh, OpenFind, OpenMend), "Settings");
    }

    public void OpenFind() => Open(new FindPage(Host, Overlay, Refresh, OpenThings, OpenConnections), Page?.Title ?? "Settings");

    private void OpenConnections()
    {
        while (GoBack())
        {
        }

        accordion = new SettingsAccordion(Host, Invalidate, SettingsAnatomy.Connections);
        Invalidate();
    }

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
        PaperUi.CommitsAsTyped(passphrase, text => VaultPassphraseStore.Passphrase = text, BindingApplication.MeetVault);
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

        SmartLife(body);
    }

    // On the screen only while there is something to do, as every key is.
    private void SmartLife(LinearLayout body)
    {
        var smartLife = BindingApplication.SmartLife;
        if (smartLifeDone is not null)
        {
            body.AddView(PaperUi.Label(Host, "Smart Life"));
            body.AddView(PaperUi.StatusLine(Host, smartLifeDone));
            body.AddView(PaperUi.SecondaryButton(Host, "Find my things", OpenFind));
            return;
        }

        var refused = smartLife.LastAsk == TuyaKeysOutcome.WrongCodes;
        if (!CredentialFieldState.Decide(smartLife.SignedIn, refused
            ? CredentialHealth.Failing(string.Empty, DateTimeOffset.Now) : CredentialHealth.Unknown).Appears)
        {
            return;
        }

        var (id, secret) = typed ??= smartLife.Codes;
        body.AddView(PaperUi.Label(Host, "Smart Life"));
        body.AddView(PaperUi.Secondary(Host, SmartLifeWords.Hint));
        body.AddView(Code("Access ID", id, text => typed = (text, typed!.Value.Secret)));
        body.AddView(Code("Access Secret", secret, text => typed = (typed!.Value.Id, text)));
        KeyConsoleLink.AddTo(body, SmartLifeWords.CredentialId);
        if (asking)
        {
            body.AddView(PaperUi.StatusLine(Host, "Asking Tuya for your things."));
        }
        else
        {
            body.AddView(PaperUi.SecondaryButton(Host, "Connect", ConnectSmartLife));
        }

        if (smartLifeProblem is not null)
        {
            body.AddView(PaperUi.ProblemLine(Host, smartLifeProblem));
        }
    }

    private EditText Code(string name, string text, Action<string> store)
    {
        var field = PaperUi.MonoField(Host, name);
        field.InputType = Android.Text.InputTypes.ClassText | Android.Text.InputTypes.TextFlagNoSuggestions;
        field.ContentDescription = name;
        field.Text = text;
        PaperUi.CommitsAsTyped(field, one => store(one.Trim()));
        return field;
    }

    private async void ConnectSmartLife()
    {
        var (id, secret) = typed ?? default;
        if (string.IsNullOrEmpty(id) || string.IsNullOrEmpty(secret))
        {
            smartLifeProblem = "Binding needs both codes.";
            Refresh();
            return;
        }

        var watched = TapWatch.Action(BindingKeyActions.SmartLife, SignInWithin);
        (asking, smartLifeProblem) = (true, null);
        Refresh();
        try
        {
            var answer = await Task.Run(() => BindingApplication.SmartLife.AskAsync(id, secret, CancellationToken.None));
            smartLifeProblem = SmartLifeWords.Problem(answer.Outcome);
            smartLifeDone = smartLifeProblem is null ? SmartLifeWords.Done(answer.Keys.Count) : null;
            if (smartLifeProblem is null)
            {
                watched.Succeeded();
            }
            else
            {
                watched.Failed(answer.Outcome.ToString());
            }
        }
        catch (Exception e)
        {
            watched.Failed(e.GetType().Name);
            HeadLog.Quiet(BindingApplication.ThingsTag, "SMART LIFE connecting stopped", e);
            smartLifeProblem = Storyworthtelling.Diagnostics.PlainError.Describe(e, "Tuya");
        }

        asking = false;
        Refresh();
    }

    private async void SignIn()
    {
        var watched = TapWatch.Action(BindingKeyActions.SignIn, SignInWithin);
        try
        {
            await Host.Account.SignIn(Host);
            problem = null;
            watched.Succeeded();
            BindingApplication.MeetVault();
        }
        catch (Exception e)
        {
            watched.Failed(e.GetType().Name);
            problem = $"Couldn’t sign in: {Storyworthtelling.Diagnostics.PlainError.Describe(e, "Google")}";
        }

        Refresh();
    }
}
