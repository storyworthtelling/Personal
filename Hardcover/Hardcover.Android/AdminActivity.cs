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
using Hardcover.Domain.Policy;
using Hardcover.Domain.Unlock;
using Hardcover.Infrastructure.Lockdown;
using Storyworthtelling.Diagnostics;
using Storyworthtelling.Updates;
using Storyworthtelling.Voice.Secrets;

namespace Hardcover;

/// <summary>
/// Admin mode's screen, opened only from Flyleaf (H30: guarded by <see cref="HardcoverContract.OpenAdminPermission"/>,
/// so nothing else can start it). Before the transfer it is read-only: whether Flyleaf has handed over the passphrase
/// and what Hardcover read from the lockdown file. Once Hardcover is the owner (release 3) it is Flyleaf's old Admin
/// mode: the visible, cancellable delay, then a 60-minute session whose acts edit the lockdown Hardcover holds
/// (<see cref="LockdownKeeper"/>), so each reaches Drive and survives a reset. Debugging is always locked (H45), so
/// there is no cutover to finalize.
/// </summary>
[Activity(
    Name = HardcoverIdentity.AdminActivityName,
    Label = "Hardcover",
    Exported = true,
    Permission = HardcoverContract.OpenAdminPermission,
    Theme = "@style/Theme.FocusPhone.Paper")]
public class AdminActivity : Activity
{
    private const int InstallApkRequestCode = 4210;

    private readonly VoiceGoogleAccount account = new();
    private readonly Handler handler = new(Looper.MainLooper!);
    private FrameLayout overlay = null!;
    private LinearLayout? content;
    private LinearLayout? actionBarHost;
    private UnlockStore? store;
    private UnlockStateMachine? machine;
    private UnlockState? lastRenderedState;
    private string? status;
    private bool refreshScheduled;
    private KeyAction? pendingApkInstall;

    protected override void OnCreate(Bundle? savedInstanceState)
    {
        base.OnCreate(savedInstanceState);
        TapWatch.Attach(this, "Admin");
        PaperTransitions.Apply(this);
        store = new UnlockStore(this);
        machine = store.LoadMachine(new SystemClockAdapter(), LockdownKeeper.Current(this).UnlockDelay);

        var root = new LinearLayout(this) { Orientation = Orientation.Vertical };
        root.SetBackgroundColor(PaperTheme.Paper);
        var scroll = new ScrollView(this);
        content = new LinearLayout(this) { Orientation = Orientation.Vertical };
        var edge = PaperTheme.Dp(this, DesignTokens.Shape.ScreenEdgeDp);
        content.SetPadding(edge, PaperTheme.Dp(this, DesignTokens.Space.X12), edge, edge);
        scroll.AddView(content);
        root.AddView(scroll, new LinearLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, 0) { Weight = 1 });
        actionBarHost = new LinearLayout(this) { Orientation = Orientation.Vertical };
        root.AddView(actionBarHost, MatchWrap());
        overlay = PaperUi.WrapForTopInset(this, root);
        SetContentView(overlay);
    }

    protected override void OnResume()
    {
        base.OnResume();
        Render();
        ScheduleRefresh();
    }

    protected override void OnPause()
    {
        base.OnPause();
        handler.RemoveCallbacksAndMessages(null);
        refreshScheduled = false;
        store!.Save(machine!);
    }

    private void ScheduleRefresh()
    {
        if (refreshScheduled)
        {
            return;
        }
        refreshScheduled = true;
        handler.PostDelayed(() =>
        {
            refreshScheduled = false;
            if (PolicyManager.IsDeviceOwner(this) && (machine!.CurrentState != lastRenderedState || machine.CurrentState == UnlockState.Pending))
            {
                Render();
            }
            ScheduleRefresh();
        }, 1000);
    }

    private void Render()
    {
        content!.RemoveAllViews();
        actionBarHost!.RemoveAllViews();
        if (!PolicyManager.IsDeviceOwner(this))
        {
            RenderWaiting();
            return;
        }

        var current = machine!.CurrentState;
        // A session that ran out while the screen sat open re-suspends Chrome at once, not at the next unrelated pass.
        if (lastRenderedState == UnlockState.AdminActive && current != UnlockState.AdminActive)
        {
            ApplyPolicyInBackground();
        }
        lastRenderedState = current;
        switch (current)
        {
            case UnlockState.Locked:
                AddHeader("Locked");
                AddBody($"Admin mode needs a {UnlockDelayText.Format(machine.UnlockDelay)} delay. The countdown is visible and can be canceled at any time.");
                Pin(PaperUi.PrimaryButton(this, "Ask for admin mode", () => KeyActs.Run(
                    TapWatch.Action(HardcoverKeyActions.AdminUnlock, KeyActs.Local), () => Transition(machine.RequestUnlock))));
                break;

            case UnlockState.Pending:
                AddHeader("Unlock pending");
                AddBody("Admin mode opens in");
                var remaining = machine.RemainingDelay ?? TimeSpan.Zero;
                var countdown = PaperUi.Countdown(this);
                countdown.Text = $"{(int)remaining.TotalHours:D2}:{remaining.Minutes:D2}:{remaining.Seconds:D2}";
                countdown.Gravity = GravityFlags.CenterHorizontal;
                content.AddView(countdown, MatchWrap());
                Pin(PaperUi.SecondaryButton(this, "Cancel request", () => Transition(machine.CancelRequest)));
                break;

            case UnlockState.Ready:
                AddHeader("Ready");
                AddBody("The delay has elapsed. Admin mode lasts 60 minutes and re-locks automatically.");
                Pin(PaperUi.PrimaryButton(this, "Enter admin mode", () => KeyActs.Run(
                    TapWatch.Action(HardcoverKeyActions.AdminEnter, KeyActs.Local), () => TransitionAndApply(machine.EnterAdminMode))));
                break;

            case UnlockState.AdminActive:
                RenderSession();
                break;
        }
        AddStatus();
        content.AddView(PaperUi.BuildNumber(this, "Hardcover"), MatchWrap());
    }

    // Before the transfer: what has arrived, so the owner sees the data is here (release 2's screen).
    private void RenderWaiting()
    {
        var state = new HardcoverState(this);
        AddHeader("Hardcover");
        AddBody("Flyleaf holds the lockdown until it hands it to Hardcover. Nothing here changes the phone yet.");
        AddBody(state.VaultKept && VaultPassphraseStore.IsSet
            ? "Flyleaf has handed over the vault passphrase."
            : "Waiting for Flyleaf to hand over the vault passphrase.");
        AddBody(VoiceGoogleAccount.IsSignedIn && !GoogleSignInHealth.NeedsSignIn()
            ? "Signed in to Google, for the lockdown file in Drive."
            : "Sign in to Google so Hardcover can read the lockdown file in Drive.");
        content!.AddView(PaperUi.Heading(this, "The lockdown file"), MatchWrap());
        AddBody(state.FileReadSummary ?? (state.FileRead ? "Read." : "Not read yet."));
        AddStatus();
        content.AddView(PaperUi.BuildNumber(this, "Hardcover"), MatchWrap());

        var actions = new List<View>();
        if (!VoiceGoogleAccount.IsSignedIn || GoogleSignInHealth.NeedsSignIn())
        {
            actions.Add(PaperUi.SecondaryButton(this, GoogleSignInHealth.ButtonLabel("Sign in to Google"), SignIn));
        }
        actions.Add(PaperUi.QuietButton(this, "Diagnostics", () => LoopDiagnosticsActivity.Open(this)));
        actions.Add(PaperUi.PrimaryButton(this, "Read the file now", ReadNow));
        Pin(actions.ToArray());
    }

    private void RenderSession()
    {
        AddHeader("Admin mode");
        AddBody("Session ends automatically after 60 minutes.");
        content!.AddView(DelayRow(), MatchWrap());
        AddButton("Unsuspend apps…", ShowSuspended);
        AddButton("Approve apps…", ShowApprove);
        AddButton("Reset protection…", ShowResetProtection);
        AddButton("Sign-in sites…", ShowSignInSites);
        AddButton("Review policy log…", ShowPolicyLog);
        AddButton("Set update token…", ShowUpdateToken);
        AddButton("Install APK from Downloads…", PickApk);
        AddButton("Diagnostics", () => LoopDiagnosticsActivity.Open(this));
        Pin(PaperUi.SecondaryButton(this, "Re-lock now", () => KeyActs.Run(
            TapWatch.Action(HardcoverKeyActions.Relock, KeyActs.Local), () => TransitionAndApply(machine!.Relock))));
    }

    // The delay is changed only in a session: a request in flight refuses a change (UnlockStateMachine.SetDelay).
    private LinearLayout DelayRow()
    {
        var (amount, unit) = UnlockDelayText.Largest(machine!.UnlockDelay);
        var amountInput = PaperUi.MonoField(this, "Amount");
        amountInput.InputType = Android.Text.InputTypes.ClassNumber;
        amountInput.Text = amount.ToString();
        var units = new[] { "hours", "days", "weeks", "months" };
        var unitSpinner = new Spinner(this)
        {
            Adapter = new ArrayAdapter<string>(this, Android.Resource.Layout.SimpleSpinnerItem, units),
        };
        unitSpinner.SetSelection(Array.IndexOf(units, unit));

        var entry = new LinearLayout(this) { Orientation = Orientation.Horizontal };
        entry.SetGravity(GravityFlags.CenterVertical);
        entry.AddView(amountInput, new LinearLayout.LayoutParams(0, ViewGroup.LayoutParams.WrapContent) { Weight = 1 });
        entry.AddView(unitSpinner);
        entry.AddView(PaperUi.SecondaryButton(this, "Set", () => SaveDelay($"{amountInput.Text} {units[unitSpinner.SelectedItemPosition]}")));

        var row = new LinearLayout(this) { Orientation = Orientation.Vertical };
        row.AddView(PaperUi.Secondary(this, "Admin mode delay"));
        row.AddView(entry, MatchWrap());
        var lp = MatchWrap();
        lp.BottomMargin = PaperTheme.Dp(this, DesignTokens.Space.X3);
        row.LayoutParameters = lp;
        return row;
    }

    private void SaveDelay(string? text)
    {
        if (!UnlockDelayText.TryParse(text, out var delay))
        {
            Say("Enter a whole number and a unit, such as 1 hour, 10 days, 2 weeks or 25 months.");
            return;
        }
        try
        {
            machine!.SetDelay(delay);
        }
        catch (Exception e) when (e is ArgumentOutOfRangeException or InvalidOperationException)
        {
            Say(PlainError.Describe(e));
            return;
        }
        store!.Save(machine);
        Edit(snapshot => LockdownEdits.UnlockDelay(snapshot, delay, DateTimeOffset.UtcNow),
            $"Admin mode delay set to {UnlockDelayText.Format(delay)}. It applies to the next request.");
    }

    // Only an app from Play can be approved: its rating is read from its Play listing, which a sideloaded app lacks.
    private void ShowApprove()
    {
        var waiting = PolicyManager.WaitingForApproval(this);
        if (waiting.Count == 0)
        {
            Say("No apps are waiting for approval.");
            return;
        }
        ActionCard.Show(this, overlay, "Approve which app?", null,
            [.. waiting.Select(package => new CardAction(package, () => KeyActs.Run(
                TapWatch.Action(HardcoverKeyActions.ApproveApp, KeyActs.Local),
                () => Edit(snapshot => LockdownEdits.Approve(snapshot, package, DateTimeOffset.UtcNow), $"Approved {package}."))))]);
    }

    private void ShowSuspended()
    {
        var suspended = LockdownKeeper.Current(this).SuspendedApps;
        if (suspended.Count == 0)
        {
            Say("No suspended apps.");
            return;
        }
        ActionCard.Show(this, overlay, "Let which app run again?", null,
            [.. suspended.Select(package => new CardAction(package, () => KeyActs.Run(
                TapWatch.Action(HardcoverKeyActions.Unsuspend, KeyActs.Local), () =>
                {
                    new PolicyAuditStore(this).Record(PolicyEventKind.AppUnblocked, $"Unsuspended {package}");
                    Edit(snapshot => LockdownEdits.Unsuspend(snapshot, package, DateTimeOffset.UtcNow), $"{package} can run again.");
                })))]);
    }

    private void ShowResetProtection()
    {
        ActionCard.AskText(this, overlay, "Reset protection",
            "The numeric Google account id that must sign in after a reset. Leave it blank to turn this off.",
            "Account id", string.Join(", ", LockdownKeeper.Current(this).ResetProtectionAccounts), "Save", text =>
            {
                var ids = FactoryResetGuard.Accounts(text.Split(',', ';', ' '));
                if (ids.Any(id => !FactoryResetGuard.IsGoogleId(id)))
                {
                    return "An account id is only digits.";
                }
                KeyActs.Run(TapWatch.Action(HardcoverKeyActions.ResetProtection, KeyActs.Local), () =>
                    Edit(snapshot => LockdownEdits.ResetProtection(snapshot, ids, DateTimeOffset.UtcNow),
                        ids.Count == 0 ? "Reset protection is off." : "Reset protection is on."));
                return null;
            });
    }

    // Sites Chrome may open in Admin mode besides the built-in sign-in list: a bank's own sign-in page, say.
    private void ShowSignInSites()
    {
        ActionCard.AskText(this, overlay, "Sign-in sites",
            "Sites Chrome may open in Admin mode, such as a bank’s sign-in page. Separate them with commas. Leave it blank to remove them all.",
            "Sites", string.Join(", ", LockdownKeeper.Current(this).SignInSites), "Save", text =>
            {
                var read = Hardcover.Domain.Policy.SignInSites.Read(text);
                if (read.Problem is not null)
                {
                    return read.Problem;
                }
                KeyActs.Run(TapWatch.Action(HardcoverKeyActions.SignInSites, KeyActs.Local), () =>
                    Edit(snapshot => LockdownEdits.SignInSites(snapshot, read.Sites, DateTimeOffset.UtcNow),
                        read.Sites.Count == 0 ? "No sign-in sites added." : "Chrome can open the sign-in sites now."));
                return null;
            });
    }

    private void ShowPolicyLog()
    {
        var text = new PolicyAuditStore(this).Load().Format();
        ActionCard.ShowText(this, overlay, "Policy log", text,
            new CardButton("Close", () => { }),
            new CardButton("Export", () => KeyActs.Run(
                TapWatch.Action(HardcoverKeyActions.ExportLog, KeyActs.Local), () => ExportPolicyLog(text)), Primary: true));
    }

    private void ExportPolicyLog(string text)
    {
        var intent = new Intent(Intent.ActionSend);
        intent.SetType("text/plain");
        intent.PutExtra(Intent.ExtraSubject, "Hardcover policy log");
        intent.PutExtra(Intent.ExtraText, text);
        try
        {
            StartActivity(Intent.CreateChooser(intent, "Export policy log"));
        }
        catch (ActivityNotFoundException)
        {
            Say("No app is available to export the log.");
        }
    }

    private void ShowUpdateToken()
    {
        ActionCard.AskText(this, overlay, "Update channel token",
            "A GitHub token with read access to the repository’s contents. It’s kept in the vault too.",
            "GitHub token", string.Empty, "Save", text =>
            {
                var token = text.Trim();
                if (token.Length == 0)
                {
                    return "Enter the token, or close the card.";
                }
                new UpdateSettingsStore(this).GitHubToken = token;
                PublishTokenToVault(token);
                Say("Update token set.");
                return null;
            });
    }

    private async void PublishTokenToVault(string token)
    {
        try
        {
            var access = new SecretsVaultAccess(account.GetAccessToken, "Hardcover");
            await access.Service.PublishAsync(v => v with { GitHubUpdateToken = token }, CancellationToken.None);
        }
        catch (Exception e)
        {
            HeadLog.Quiet(LogSources.Vault, "Update token backup didn’t complete", e);
        }
    }

    // The owner's own APKs dropped into Downloads: a device-owner silent install, never Hardcover itself
    // (allowSelf: false, R6). The picker hands back a readable content URI, so no storage permission is needed.
    private void PickApk()
    {
        pendingApkInstall = TapWatch.Action(HardcoverKeyActions.InstallApk, TimeSpan.FromMinutes(15));
        var intent = new Intent(Intent.ActionOpenDocument);
        intent.AddCategory(Intent.CategoryOpenable!);
        intent.SetType("application/vnd.android.package-archive");
        intent.PutExtra(Intent.ExtraMimeTypes, new[] { "application/vnd.android.package-archive", "application/octet-stream" });
        try
        {
            StartActivityForResult(intent, InstallApkRequestCode);
        }
        catch (ActivityNotFoundException)
        {
            pendingApkInstall?.Failed("no file picker is available");
            Say("No file picker is available to choose an APK.");
        }
    }

    protected override void OnActivityResult(int requestCode, Result resultCode, Intent? data)
    {
        base.OnActivityResult(requestCode, resultCode, data);
        if (requestCode != InstallApkRequestCode)
        {
            return;
        }
        if (resultCode == Result.Ok && data?.Data is { } uri)
        {
            InstallFrom(uri);
        }
        else
        {
            pendingApkInstall?.Succeeded(); // backed out of the picker: a choice, not a failure
        }
    }

    private async void InstallFrom(Android.Net.Uri uri)
    {
        Say("Installing… the app appears when it finishes.");
        try
        {
            using var input = ContentResolver!.OpenInputStream(uri);
            if (input is null)
            {
                pendingApkInstall?.Failed("the selected file couldn’t be read");
                Say("Couldn’t read the selected file.");
                return;
            }
            await ApkInstaller.InstallAsync(this, input, allowSelf: false);
            pendingApkInstall?.Succeeded();
        }
        catch (Exception e)
        {
            pendingApkInstall?.Failed(e.GetType().Name);
            HeadLog.Warn("Install", "Installing an APK from Downloads failed", e);
            Say("That app didn’t install: " + PlainError.Describe(e) + " Pick the file again to retry.");
        }
    }

    private void ReadNow()
    {
        Say("Reading the lockdown file from Drive…");
        var action = TapWatch.Action(HardcoverKeyActions.ReadLockdown, TimeSpan.FromMinutes(2));
        Task.Run(async () =>
        {
            await LockdownReader.ReadAsync(this, CancellationToken.None);
            if (new HardcoverState(this).FileRead)
            {
                action.Succeeded();
            }
            else
            {
                action.Failed("not read");
            }
            RunOnUiThread(() => Say(null));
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
            Say("Google didn’t sign in: " + PlainError.Describe(e, "Google"));
        }
    }

    // One Admin act: kept in the lockdown Hardcover holds, then applied and written to Drive off the main thread.
    private void Edit(Func<Storyworthtelling.Lockdown.LockdownSnapshot, Storyworthtelling.Lockdown.LockdownSnapshot> change, string done)
    {
        var app = ApplicationContext!;
        Say(done);
        Task.Run(() =>
        {
            try
            {
                LockdownKeeper.Edit(app, change);
            }
            catch (Exception e)
            {
                HeadLog.Warn("HardcoverAdmin", "An Admin change was kept but the policy pass after it failed", e);
            }
        });
    }

    private void ApplyPolicyInBackground()
    {
        var app = ApplicationContext!;
        Task.Run(() => PolicyManager.ApplyCurrentPolicy(app));
    }

    private void Transition(Action action)
    {
        action();
        store!.Save(machine!);
        status = null;
        Render();
    }

    // Entering or leaving a session decides whether Chrome may run, so the policy is applied at once.
    private void TransitionAndApply(Action action)
    {
        Transition(action);
        ApplyPolicyInBackground();
    }

    private void Say(string? words)
    {
        status = words;
        Render();
    }

    private void AddStatus()
    {
        if (status is not null)
        {
            var lp = MatchWrap();
            lp.TopMargin = PaperTheme.Dp(this, DesignTokens.Space.X4);
            content!.AddView(PaperUi.StatusLine(this, status), lp);
        }
    }

    private void AddHeader(string text) => content!.AddView(PaperUi.ScreenHeader(this, text, PaperTheme.ResolvedMark));

    private void AddBody(string text)
    {
        var view = PaperUi.Secondary(this, text);
        view.SetPadding(0, 0, 0, PaperTheme.Dp(this, DesignTokens.Space.X6));
        content!.AddView(view);
    }

    private void AddButton(string words, Action tapped)
    {
        var lp = MatchWrap();
        lp.BottomMargin = PaperTheme.Dp(this, DesignTokens.Space.X3);
        content!.AddView(PaperUi.SecondaryButton(this, words, tapped), lp);
    }

    private void Pin(params View[] actions) => actionBarHost!.AddView(PaperUi.BottomBar(this, actions));

    private static LinearLayout.LayoutParams MatchWrap() =>
        new(ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.WrapContent);
}
