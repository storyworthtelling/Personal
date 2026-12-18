using Storyworthtelling.Diagnostics;
using Codex.Domain.Diagnostics;
using Codex.Domain.Credentials;
using Android.App;
using Android.Content;
using Android.OS;
using Android.Views;
using Android.Widget;
using Codex.Domain.Apps;
using Codex.Domain.Design;
using Codex.Domain.Unlock;
using Codex.Ui;
using Codex.Ui.Voice;
using Storyworthtelling.Voice.Health;
using Storyworthtelling.Voice.Secrets;

namespace Flyleaf;

/// <summary>
/// The escape hatch. Requesting admin access starts a 6-hour countdown that
/// is visible and cancellable; once it elapses, a 60-minute admin session can
/// be opened. Undo-first everywhere (DESIGN.md §7): even the irreversible
/// finalize-cutover runs as a visible 10-second inline countdown with Cancel —
/// it executes only from a live foreground countdown, and leaving the screen
/// cancels it.
/// </summary>
[Activity(
    Label = "Admin",
    Exported = false,
    Theme = "@style/Theme.FocusPhone.Paper")]
public class UnlockActivity : Activity
{
    private FrameLayout overlay = null!;

    private const int InstallApkRequestCode = 4210;

    private readonly Handler handler = new(Looper.MainLooper!);
    private UnlockStore? store;
    private UnlockStateMachine? machine;
    private InlineCountdown? cutover;
    private LinearLayout? content;
    private LinearLayout? actionBarHost;
    private string? inlineStatus;
    private bool refreshScheduled;
    private UnlockState? lastRenderedState;

    protected override void OnCreate(Bundle? savedInstanceState)
    {
        base.OnCreate(savedInstanceState);
        TapWatch.Attach(this);
        PaperTransitions.Apply(this);
        store = new UnlockStore(this);
        var clock = new SystemClockAdapter();
        machine = store.LoadMachine(clock);
        cutover = new InlineCountdown(clock, TimeSpan.FromSeconds(DesignTokens.Motion.CutoverCountdownSeconds));

        var root = new LinearLayout(this) { Orientation = Orientation.Vertical };

        var scroll = new ScrollView(this);
        content = new LinearLayout(this) { Orientation = Orientation.Vertical };
        var edge = PaperTheme.Dp(this, DesignTokens.Shape.ScreenEdgeDp);
        content.SetPadding(edge, PaperTheme.Dp(this, DesignTokens.Space.X12), edge, edge);
        scroll.AddView(content);
        root.AddView(scroll, new LinearLayout.LayoutParams(
            ViewGroup.LayoutParams.MatchParent, 0) { Weight = 1 });

        actionBarHost = new LinearLayout(this) { Orientation = Orientation.Vertical };
        root.AddView(actionBarHost, new LinearLayout.LayoutParams(
            ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.WrapContent));

        // Pads itself down by the status-bar/display-cutout inset under enforced edge-to-edge
        // (API 35+), so the page isn't drawn partly behind the battery/clock icons.
        // The inset frame doubles as the page's overlay, where its cards open (audit W8.2).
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
        // An abandoned cutover countdown is cancelled, never resumed hidden.
        cutover!.Cancel();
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
            // Redraw only when something on screen is moving, or the state changed. Rebuilding the admin
            // page every second would dismiss an open delay dropdown; state changes still redraw here.
            if (NeedsTickRedraw())
            {
                Render();
            }
            ScheduleRefresh();
        }, 1000);
    }

    private bool NeedsTickRedraw()
    {
        var state = machine!.CurrentState;
        return state != lastRenderedState
            || state == UnlockState.Pending
            || cutover!.IsRunning
            || cutover.HasExpired;
    }

    private void Render()
    {
        if (cutover!.HasExpired)
        {
            cutover.Cancel();
            PolicyManager.LockDownDebugging(this);
            inlineStatus = "Debugging is now disabled for good.";
        }

        var currentState = machine!.CurrentState;
        // The 60-minute admin session also expires passively (UnlockStateMachine.Touch, recomputed
        // from wall-clock time on every observation) while this screen happens to be sitting open —
        // catch that transition here too, not just the explicit Re-lock button, so Chrome is
        // re-suspended the moment the session actually ends rather than at some later unrelated
        // policy-reapply trigger.
        if (lastRenderedState == UnlockState.AdminActive && currentState != UnlockState.AdminActive)
        {
            PolicyManager.ApplyCurrentPolicy(this);
        }
        lastRenderedState = currentState;

        content!.RemoveAllViews();
        actionBarHost!.RemoveAllViews();
        switch (currentState)
        {
            case UnlockState.Locked:
                AddHeader("Locked");
                AddBody($"Admin mode needs a {UnlockDelayText.Format(machine.UnlockDelay)} delay. The countdown is visible and can be canceled at any time.");
                PinActions(PaperUi.PrimaryButton(this, "Ask for admin mode", () => KeyActs.Run(
                    TapWatch.Action(FlyleafKeyActions.AdminUnlock, KeyActs.Local), () => Transition(machine.RequestUnlock))));
                break;

            case UnlockState.Pending:
                AddHeader("Unlock pending");
                AddBody("Admin mode opens in");
                var remaining = machine.RemainingDelay ?? TimeSpan.Zero;
                var countdown = PaperUi.Countdown(this);
                countdown.Text = $"{(int)remaining.TotalHours:D2}:{remaining.Minutes:D2}:{remaining.Seconds:D2}";
                countdown.Gravity = GravityFlags.CenterHorizontal;
                content!.AddView(countdown, MatchWrap());
                PinActions(PaperUi.SecondaryButton(this, "Cancel request", () => Transition(machine.CancelRequest)));
                break;

            case UnlockState.Ready:
                AddHeader("Ready");
                AddBody("The delay has elapsed. Admin mode lasts 60 minutes and re-locks automatically.");
                // Entering admin mode is what un-suspends the login browser (Chrome) for OAuth
                // Custom Tabs — reapply policy immediately rather than waiting for the next
                // unrelated trigger (a reboot, an app install) to pick the change up.
                PinActions(PaperUi.PrimaryButton(this, "Enter admin mode", () => TransitionAndReapplyPolicy(machine.EnterAdminMode)));
                break;

            case UnlockState.AdminActive:
                RenderAdminSession();
                break;
        }
    }

    private void RenderAdminSession()
    {
        AddHeader("Admin mode");
        AddBody("Session ends automatically after 60 minutes.");
        var delayParams = MatchWrap();
        delayParams.BottomMargin = PaperTheme.Dp(this, DesignTokens.Space.X3);
        content!.AddView(DelayRow(), delayParams);
        AddContentButton(PaperUi.SecondaryButton(this, "Unblock apps…", ShowBlockedApps));
        AddContentButton(PaperUi.SecondaryButton(this, "Approve apps…", ShowApproveApps));
        AddContentButton(PaperUi.SecondaryButton(this, "Reset protection…", ShowResetProtection));
        AddContentButton(PaperUi.SecondaryButton(this, "Sign-in sites…", ShowSignInSites));
        AddContentButton(PaperUi.SecondaryButton(this, "Review policy log…", ShowPolicyLog));
        AddContentButton(PaperUi.SecondaryButton(this, "Set update token…", ShowUpdateTokenPrompt));
        // "Install from GitHub now" moved to the non-admin Settings panel (LauncherSettingsActivity) —
        // installing the owner's own app updates shouldn't require the 6-hour admin gate.
        AddContentButton(PaperUi.SecondaryButton(this, "Install APK from Downloads…", PickApkToInstall));

        // The finalize-cutover control appears only while there's still work to do. Its one job is to
        // disable debugging permanently, so once that's done the button retires for a done-state line
        // (the flag the enforcement itself reads is the source of truth).
        var lockedDown = new BlocklistStore(this).DebuggingLockedDown;
        switch (CutoverStatus.Decide(lockedDown, cutover!.IsRunning))
        {
            case CutoverPrompt.Countdown:
                // The live cutover countdown: Cascadia seconds + Cancel beside it.
                var row = new LinearLayout(this) { Orientation = Orientation.Horizontal };
                row.SetGravity(GravityFlags.CenterVertical);
                var seconds = (int)Math.Ceiling(cutover.Remaining.TotalSeconds);
                var timer = PaperUi.Countdown(this);
                timer.Text = $"0:{seconds:D2}";
                row.AddView(timer, new LinearLayout.LayoutParams(0, ViewGroup.LayoutParams.WrapContent) { Weight = 1 });
                row.AddView(PaperUi.SecondaryButton(this, "Cancel", () =>
                {
                    cutover.Cancel();
                    Render();
                }));
                var rowParams = MatchWrap();
                rowParams.TopMargin = PaperTheme.Dp(this, DesignTokens.Space.X4);
                content!.AddView(row, rowParams);
                AddBody("Disabling debugging when the countdown ends. ADB access becomes impossible; only a recovery-mode factory reset undoes the lockdown.");
                break;

            case CutoverPrompt.Finalize:
                AddContentButton(PaperUi.SecondaryButton(this, "Finalize cutover: disable debugging permanently", () =>
                {
                    cutover.Start();
                    Render();
                }));
                break;

            case CutoverPrompt.Complete:
                // Fully cut over: nothing left to finalize, so no button — just a quiet done-state line.
                AddBody("Cutover complete — debugging is permanently disabled.");
                break;
        }

        if (inlineStatus is not null)
        {
            var status = PaperUi.Secondary(this, inlineStatus);
            var statusParams = MatchWrap();
            statusParams.TopMargin = PaperTheme.Dp(this, DesignTokens.Space.X4);
            content!.AddView(status, statusParams);
        }

        // Re-locking is what re-suspends Chrome; reapply immediately rather than leaving it
        // runnable until some unrelated trigger reapplies policy.
        PinActions(PaperUi.SecondaryButton(this, "Re-lock now", () => TransitionAndReapplyPolicy(machine!.Relock)));
    }

    // The delay is entered on the admin page, not while Locked: a request in flight (Pending or Ready)
    // refuses a change (UnlockStateMachine.SetDelay), and admin mode is the only state that can see it.
    // An amount box and a unit dropdown, so any whole number works: 1 hours, 10 days, 25 months.
    private LinearLayout DelayRow()
    {
        var (amount, unit) = UnlockDelayText.Largest(machine!.UnlockDelay);
        var amountInput = PaperUi.MonoField(this, "Amount");
        amountInput.InputType = Android.Text.InputTypes.ClassNumber;
        amountInput.Text = amount.ToString();

        var units = new[] { "hours", "days", "weeks", "months" };
        var unitSpinner = new Spinner(this);
        unitSpinner.Adapter = new ArrayAdapter<string>(this, Android.Resource.Layout.SimpleSpinnerItem, units);
        unitSpinner.SetSelection(Array.IndexOf(units, unit));

        var entry = new LinearLayout(this) { Orientation = Orientation.Horizontal };
        entry.SetGravity(GravityFlags.CenterVertical);
        entry.AddView(amountInput, new LinearLayout.LayoutParams(0, ViewGroup.LayoutParams.WrapContent) { Weight = 1 });
        entry.AddView(unitSpinner, new LinearLayout.LayoutParams(ViewGroup.LayoutParams.WrapContent, ViewGroup.LayoutParams.WrapContent));
        entry.AddView(PaperUi.SecondaryButton(this, "Set", () => SaveDelay($"{amountInput.Text} {units[unitSpinner.SelectedItemPosition]}")));

        var row = new LinearLayout(this) { Orientation = Orientation.Vertical };
        row.AddView(PaperUi.Secondary(this, "Admin mode delay"));
        row.AddView(entry, MatchWrap());
        return row;
    }

    private void SaveDelay(string? text)
    {
        if (!UnlockDelayText.TryParse(text, out var delay))
        {
            inlineStatus = "Enter a whole number and a unit, such as 1 hour, 10 days, 2 weeks or 25 months.";
            Render();
            return;
        }
        try
        {
            machine!.SetDelay(delay);
        }
        catch (Exception e) when (e is ArgumentOutOfRangeException or InvalidOperationException)
        {
            inlineStatus = e.Message;
            Render();
            return;
        }
        store!.Save(machine);
        LockdownBackup.AfterPolicyPass(this);
        inlineStatus = $"Admin mode delay set to {UnlockDelayText.Format(delay)}. It applies to the next request.";
        Render();
    }

    // An app the owner added waits here until it is approved. Only an app from Play can be approved: its rating
    // is read from its Play listing, which a sideloaded app does not have.
    private void ShowApproveApps()
    {
        var pm = PackageManager!;
        var waiting = PolicyManager.QueryUnapprovedPackages(this)
            .Where(p => PolicyManager.SourceOf(pm, p) == Codex.Domain.Policy.InstallSource.Play)
            .OrderBy(p => p)
            .ToArray();
        if (waiting.Length == 0)
        {
            inlineStatus = "No apps are waiting for approval.";
            Render();
            return;
        }

        var store = new ApprovedAppsStore(this);
        ActionCard.Show(this, overlay, "Approve which app?", null,
            [.. waiting.Select(package => new CardAction(package, () =>
            {
                store.Approve(package);
                PolicyManager.ApplyCurrentPolicy(this);
                inlineStatus = $"Approved {package}.";
                Render();
            }))]);
    }

    // The numeric Google account id of the person whose account must sign in after any reset. Blank clears it.
    private void ShowResetProtection()
    {
        var store = new BlocklistStore(this);
        ActionCard.AskText(this, overlay, "Reset protection", "The numeric Google account id that must sign in after a reset. Leave it blank to turn this off.",
            "Account id", string.Join(", ", store.ResetProtectionAccounts), "Save", text =>
            {
                var ids = Codex.Domain.Policy.FactoryResetGuard.Accounts(text.Split(',', ';', ' '));
                if (ids.Any(id => !Codex.Domain.Policy.FactoryResetGuard.IsGoogleId(id)))
                {
                    return "An account id is only digits.";
                }

                store.ResetProtectionAccounts = ids;
                PolicyManager.ApplyCurrentPolicy(this);
                inlineStatus = ids.Count == 0 ? "Reset protection is off." : "Reset protection is on.";
                Render();
                return null;
            });
    }

    // Sites Chrome may open in Admin mode besides the built-in sign-in list: a bank's own sign-in page, which
    // Plaid sends Chrome to when Index connects it. Blank clears the list.
    private void ShowSignInSites()
    {
        var store = new BlocklistStore(this);
        ActionCard.AskText(this, overlay, "Sign-in sites", "Sites Chrome may open in Admin mode, such as a bank’s sign-in page. Separate them with commas. Leave it blank to remove them all.",
            "Sites", string.Join(", ", store.SignInSites), "Save", text =>
            {
                var read = Codex.Domain.Policy.SignInSites.Read(text);
                if (read.Problem is not null)
                {
                    return read.Problem;
                }

                store.SignInSites = read.Sites;
                PolicyManager.ApplyCurrentPolicy(this);
                inlineStatus = read.Sites.Count == 0 ? "No sign-in sites added." : "Chrome can open the sign-in sites now.";
                Render();
                return null;
            });
    }

    private void ShowBlockedApps()
    {
        var blocklistStore = new BlocklistStore(this);
        var data = blocklistStore.Load();
        var blocked = data.BlockedPackages.OrderBy(p => p).ToArray();
        if (blocked.Length == 0)
        {
            inlineStatus = "No blocked apps.";
            Render();
            return;
        }

        ActionCard.Show(this, overlay, "Unblock which app?", null,
            [.. blocked.Select(package => new CardAction(package, () =>
            {
                var categorizer = new AppCategorizer(data);
                categorizer.Unblock(package);
                blocklistStore.Save(categorizer.Export());
                // Unblocking puts the book back on the shelf too: the two were one act before Unshelf.
                var shelf = new UnshelvedStore(this);
                shelf.Save(shelf.Load().PutBack(package));
                new PolicyAuditStore(this).Record(
                    Codex.Domain.Policy.PolicyEventKind.AppUnblocked, $"Unblocked {package}");
                PolicyManager.ApplyCurrentPolicy(this);
                inlineStatus = $"Unblocked {package}.";
                Render();
            }))]);
    }

    // The reviewable/exportable policy audit log: what the device-owner policy did and any failures,
    // so a silent block (like Gemini being quarantined) is diagnosable instead of a mystery. The
    // rolling record + newest-first format are the unit-tested PolicyAuditLog; this only shows it and
    // hands the plain text to the system share sheet for export.
    private void ShowPolicyLog()
    {
        var text = new PolicyAuditStore(this).Load().Format();
        ActionCard.ShowText(this, overlay, "Policy log", text,
            new CardButton("Close", () => { }),
            new CardButton("Export", () => ExportPolicyLog(text), Primary: true));
    }

    private void ExportPolicyLog(string text)
    {
        var intent = new Intent(Intent.ActionSend);
        intent.SetType("text/plain");
        intent.PutExtra(Intent.ExtraSubject, "Flyleaf policy log");
        intent.PutExtra(Intent.ExtraText, text);
        try
        {
            StartActivity(Intent.CreateChooser(intent, "Export policy log"));
        }
        catch (Android.Content.ActivityNotFoundException)
        {
            inlineStatus = "No app is available to export the log.";
            Render();
        }
    }

    // Manual install path for the owner's own APKs (the sibling repo apps and the
    // FocusPhone heads) dropped into Downloads — the replacement for the adb
    // sideload once debugging is locked down. NoInstallUnknownSources stays on:
    // this is a first-party, admin-gated, device-owner silent install, not the
    // open system installer. A Storage Access Framework picker hands back a
    // readable content URI, so no storage permission is needed under scoped
    // storage.
    // The pick-and-install's key action, answered when the install settles (or the picker is backed out of).
    private Storyworthtelling.Diagnostics.KeyAction? pendingApkInstall;

    private void PickApkToInstall()
    {
        pendingApkInstall = TapWatch.Action(FlyleafKeyActions.InstallApk, TimeSpan.FromMinutes(15));
        var intent = new Intent(Intent.ActionOpenDocument);
        intent.AddCategory(Intent.CategoryOpenable!);
        intent.SetType("application/vnd.android.package-archive");
        // Some document providers report a saved .apk as a generic octet-stream;
        // accept both so the file the restricted browser downloaded is selectable.
        intent.PutExtra(Intent.ExtraMimeTypes, new[]
        {
            "application/vnd.android.package-archive",
            "application/octet-stream",
        });
        try
        {
            StartActivityForResult(intent, InstallApkRequestCode);
        }
        catch (Android.Content.ActivityNotFoundException)
        {
            pendingApkInstall?.Failed("no file picker is available");
            inlineStatus = "No file picker is available to choose an APK.";
            Render();
        }
    }

    protected override void OnActivityResult(int requestCode, Result resultCode, Android.Content.Intent? data)
    {
        base.OnActivityResult(requestCode, resultCode, data);
        if (requestCode == InstallApkRequestCode && resultCode == Result.Ok && data?.Data is { } uri)
        {
            InstallApkFromUri(uri);
        }
        else if (requestCode == InstallApkRequestCode)
        {
            // Backed out of the picker: the owner chose not to, which is not a failure of the tap.
            pendingApkInstall?.Succeeded();
        }
    }

    private async void InstallApkFromUri(Android.Net.Uri uri)
    {
        // Success is a quiet state change (DESIGN.md §5): the app simply appears
        // in the tray. Failures surface inline.
        inlineStatus = "Installing… the app appears in Apps when it finishes.";
        Render();
        try
        {
            using var input = ContentResolver!.OpenInputStream(uri);
            if (input is null)
            {
                pendingApkInstall?.Failed("the selected file couldn’t be read");
                inlineStatus = "Couldn’t read the selected file.";
                Render();
                return;
            }
            await ApkInstaller.InstallAsync(this, input, allowSelf: false);
            pendingApkInstall?.Succeeded();
        }
        catch (Exception e)
        {
            pendingApkInstall?.Failed($"{e.GetType().Name}: {e.Message}");
            HeadLog.Warn("Install", "Installing an APK from Downloads failed", e);
            inlineStatus = "That app didn’t install: " + Storyworthtelling.Diagnostics.PlainError.Describe(e) + " Pick the file again to retry.";
            Render();
        }
    }

    private void ShowUpdateTokenPrompt()
    {
        var input = PaperUi.MonoField(this, "GitHub token with repo read access");
        input.Text = new UpdateSettingsStore(this).GitHubToken;

        // The token field appears only when the token is missing or GitHub just rejected it; a working token is not
        // on the card at all (owner's ruling, audit W8.4b) — the vault backs it up and restores it. Save reads
        // input.Text either way, and a blank never overwrites the stored token.
        var tokenState = CredentialFieldState.Decide(
            !string.IsNullOrEmpty(input.Text),
            HeadCredentialHealth.Store().Load().Get(CredentialIds.GitHubUpdateToken));
        // Where the token is made, shown with the field: a fine-grained token with read access to the repository's contents.
        var tokenConsole = KeyConsoleLink.For(this, CredentialIds.GitHubUpdateToken);
        if (tokenState.IsWarning)
        {
            input.Hint = tokenState.StatusText;
        }

        // The secrets-vault passphrase lives with the other admin secret: it encrypts the shared Drive file
        // that backs up the update token (and every app's keys) so a factory reset can restore them.
        // Shown in the clear (not a password field) so it can be read back and copied — it's the one secret
        // that isn't kept in the vault, so being able to see it is what lets the owner set the same one everywhere.
        var passphrase = PaperUi.MonoField(this, "Vault passphrase");
        passphrase.Text = VaultPassphraseStore.Passphrase;

        var fields = new LinearLayout(this) { Orientation = Orientation.Vertical };
        if (tokenState.Appears)
        {
            fields.AddView(input);
            if (tokenConsole is not null)
            {
                fields.AddView(tokenConsole);
            }
        }

        fields.AddView(passphrase);

        ActionCard.ShowBody(this, overlay, "Update channel token", null, fields,
            new CardButton("Cancel", () => { }),
            new CardButton("Save", () =>
            {
                var token = input.Text?.Trim() ?? string.Empty;
                VaultPassphraseStore.Passphrase = passphrase.Text ?? string.Empty;
                if (token.Length > 0)
                {
                    new UpdateSettingsStore(this).GitHubToken = token;
                    PublishTokenToVault(token);
                }

                inlineStatus = token.Length > 0 ? "Update token set." : null;
                Render();
            }, Primary: true));
    }

    // Backs the GitHub update token up to the owner's encrypted secrets vault (needs Google signed in for the
    // greeting/vault and a passphrase set). Best-effort and off the UI thread.
    private async void PublishTokenToVault(string? token)
    {
        try
        {
            var access = new SecretsVaultAccess(new VoiceGoogleAccount().GetAccessToken, "Flyleaf");
            await access.Service.PublishAsync(
                v => v with { GitHubUpdateToken = token ?? string.Empty },
                System.Threading.CancellationToken.None);
        }
        catch (Exception e)
        {
            // Best-effort: the vault picks the token up on the next successful save.
            // Kept by its shape, never its message (audit 08 §6, §28).
            HeadLog.Quiet(LogSources.Vault, "Update token backup didn’t complete", e);
        }
    }

    private void Transition(Action action)
    {
        action();
        store!.Save(machine!);
        inlineStatus = null;
        Render();
    }

    // For a transition that flips AdminModeActive (entering or leaving admin mode): the login
    // browser's suspended/runnable state is decided from that flag on every policy pass, so the
    // change has to be applied here rather than waiting for some unrelated trigger to reapply it.
    private void TransitionAndReapplyPolicy(Action action)
    {
        Transition(action);
        PolicyManager.ApplyCurrentPolicy(this);
    }

    private void AddHeader(string text) => content!.AddView(PaperUi.ScreenHeader(this, text, PaperTheme.FlyleafMark));

    private void AddBody(string text)
    {
        var view = PaperUi.Secondary(this, text);
        view.SetPadding(0, 0, 0, PaperTheme.Dp(this, DesignTokens.Space.X6));
        content!.AddView(view);
    }

    private void AddContentButton(Button button)
    {
        var layoutParams = MatchWrap();
        layoutParams.BottomMargin = PaperTheme.Dp(this, DesignTokens.Space.X3);
        content!.AddView(button, layoutParams);
    }

    private void PinActions(params View[] actions) =>
        actionBarHost!.AddView(PaperUi.BottomBar(this, actions));

    private static LinearLayout.LayoutParams MatchWrap() =>
        new(ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.WrapContent);
}
