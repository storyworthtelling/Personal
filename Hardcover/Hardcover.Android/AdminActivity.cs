using Android.App;
using Android.Content;
using Android.OS;
using Android.Views;
using Android.Widget;
using Codex.Domain.Design;
using Codex.Ui;
using Codex.Ui.Voice;
using Hardcover.Domain;
using Hardcover.Domain.Diagnostics;
using Storyworthtelling.Updates;

namespace Hardcover;

/// <summary>
/// Admin mode's screen, opened only from Flyleaf (H30: guarded by <see cref="HardcoverContract.OpenAdminPermission"/>,
/// so nothing else can start it). In release 2 it is read-only (plan §5.4): whether Hardcover holds the lockdown,
/// whether Flyleaf has handed over the passphrase, and what Hardcover read from the lockdown file, so the owner can
/// see the data arrived before the transfer. The Admin session and its acts arrive with the transfer (release 3).
/// </summary>
[Activity(
    Name = HardcoverIdentity.AdminActivityName,
    Label = "Hardcover",
    Exported = true,
    Permission = HardcoverContract.OpenAdminPermission,
    Theme = "@style/Theme.FocusPhone.Paper")]
public class AdminActivity : Activity
{
    private readonly VoiceGoogleAccount account = new();
    private LinearLayout? column;
    private string? status;

    protected override void OnCreate(Bundle? savedInstanceState)
    {
        base.OnCreate(savedInstanceState);
        TapWatch.Attach(this, "Admin");
        PaperTransitions.Apply(this);
        Render();
    }

    private void Render()
    {
        var root = new LinearLayout(this) { Orientation = Orientation.Vertical };
        root.SetBackgroundColor(PaperTheme.Paper);
        root.AddView(PaperUi.ScreenHeader(this, "Hardcover", PaperTheme.ResolvedMark));

        var scroll = new ScrollView(this);
        column = new LinearLayout(this) { Orientation = Orientation.Vertical };
        var pad = PaperTheme.Dp(this, DesignTokens.Space.X4);
        column.SetPadding(pad, 0, pad, pad);
        scroll.AddView(column);
        root.AddView(scroll, new LinearLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, 0) { Weight = 1 });

        var state = new HardcoverState(this);
        Add(PaperUi.Body(this, PolicyManager.IsDeviceOwner(this)
            ? "Hardcover holds the lockdown."
            : "Flyleaf holds the lockdown until it hands it to Hardcover. Nothing here changes the phone yet."));
        Add(PaperUi.Secondary(this, state.VaultKept && VaultPassphraseStore.IsSet
            ? "Flyleaf has handed over the vault passphrase."
            : "Waiting for Flyleaf to hand over the vault passphrase."));
        Add(PaperUi.Secondary(this, VoiceGoogleAccount.IsSignedIn && !GoogleSignInHealth.NeedsSignIn()
            ? "Signed in to Google, for the lockdown file in Drive."
            : "Sign in to Google so Hardcover can read the lockdown file in Drive."));
        Add(PaperUi.Heading(this, "The lockdown file"));
        Add(PaperUi.Body(this, state.FileRead
            ? state.FileReadSummary ?? "Read."
            : state.FileReadSummary ?? "Not read yet."));
        if (status is not null)
        {
            Add(PaperUi.StatusLine(this, status));
        }
        Add(PaperUi.BuildNumber(this, "Hardcover"));

        var actions = new List<View>();
        if (!VoiceGoogleAccount.IsSignedIn || GoogleSignInHealth.NeedsSignIn())
        {
            actions.Add(PaperUi.SecondaryButton(this, GoogleSignInHealth.ButtonLabel("Sign in to Google"), SignIn));
        }
        actions.Add(PaperUi.QuietButton(this, "Diagnostics", () => LoopDiagnosticsActivity.Open(this)));
        actions.Add(PaperUi.PrimaryButton(this, "Read the file now", ReadNow));
        root.AddView(PaperUi.BottomBar(this, actions.ToArray()));
        SetContentView(root);
    }

    private void Add(View view)
    {
        var lp = new LinearLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.WrapContent)
        {
            TopMargin = PaperTheme.Dp(this, DesignTokens.Space.X3),
        };
        column!.AddView(view, lp);
    }

    private void ReadNow()
    {
        status = "Reading the lockdown file from Drive…";
        Render();
        var action = TapWatch.Action(HardcoverKeyActions.ReadLockdown, TimeSpan.FromMinutes(2));
        Task.Run(async () =>
        {
            var said = await LockdownReader.ReadAsync(this, CancellationToken.None);
            if (new HardcoverState(this).FileRead)
            {
                action.Succeeded();
            }
            else
            {
                action.Failed("not read");
            }
            RunOnUiThread(() =>
            {
                status = null;
                Render();
            });
            _ = said; // the screen shows the stored words, which the read just wrote
        });
    }

    private async void SignIn()
    {
        var action = TapWatch.Action(HardcoverKeyActions.SignIn, TimeSpan.FromMinutes(5));
        try
        {
            await account.SignIn(this);
            action.Succeeded();
            Render();
        }
        catch (Exception e)
        {
            action.Failed(e.GetType().Name);
            status = "Google sign-in didn’t finish. Try again.";
            Render();
        }
    }

    protected override void OnActivityResult(int requestCode, Result resultCode, Intent? data)
    {
        base.OnActivityResult(requestCode, resultCode, data);
        if (requestCode == VoiceGoogleAccount.RequestCode)
        {
            VoiceGoogleAccount.HandleChooserResult(resultCode, data);
        }
    }
}
