using Codex.Domain.Policy;
using Watch.Domain.Updates;
using Storyworthtelling.Updates;
using Codex.Domain.Diagnostics;
using Android.App;
using Android.App.Admin;
using Android.Bluetooth;
using Android.Content;
using Android.Content.PM;
using Android.Net.Wifi;
using Android.OS;
using Android.Telephony;
using Android.Views;
using Android.Widget;
using Codex.Domain.Apps;
using Codex.Domain.Design;
using Storyworthtelling.Time;
using Codex.Domain.Unlock;
using Codex.Ui;
using Codex.Ui.Voice;

namespace Flyleaf;

/// <summary>
/// The everyday, non-admin settings panel — reached by long-pressing the home
/// clock. It carries the quick device controls that shouldn't need the 6-hour
/// admin gate (radios, restart, install owner-app updates, the secrets-vault
/// passphrase), and an Admin row that leads into the gated UnlockActivity for
/// the escape-hatch controls.
///
/// Repainted to the Paper &amp; Ink kit (the approved P5 mockup): a Serif in-page
/// header with a <b>neutral Settings-gray</b> marker underline — Settings is the one
/// screen that looks the same in every app, so it wears the neutral mark rather than
/// Flyleaf's identity hue (DESIGN.md §9), exactly like Post and Score — Serif group
/// labels, and each group drawn as a hairline-ruled card of rows over the paper grain
/// (the theme's window background). A small mono build-number line sits at the foot so
/// an update is visible even when nothing else changed.
///
/// Built imperatively with PaperUi and rendered through a single Render() so the
/// power countdown and the force-close undo row can rebuild in place. Every
/// device action is best-effort: on a phone where this app isn't the device
/// owner (or a radio can't be toggled), the action fails into an inline status
/// sentence rather than throwing.
///
/// Beyond the On/Off radio toggles, Connectivity offers scoped deep-links into the
/// system panels for the actions with no first-party device-owner API — join a Wi-Fi
/// network, pair a Bluetooth device, and name a hotspot — each opened as a specific
/// Activity (which the lockdown permits) with an inline-status fallback when a panel
/// isn't resolvable. Mobile data is a direct On/Off toggle (replacing the old airplane
/// deep-link); like the other radios it is best-effort — on a device that doesn't grant
/// the call, it says so rather than pretend. This also carries the Shelves (#11) group:
/// create / rename / reorder / remove the tray category shelves, a new shelf getting an
/// AI-drawn bookend glyph (shared key) with a pencil-monogram fallback.
/// </summary>
[Activity(
    Label = "Settings",
    Exported = false,
    Theme = "@style/Theme.FocusPhone.Paper")]
public class LauncherSettingsActivity : Activity
{
    private FrameLayout overlay = null!;

    private readonly Handler handler = new(Looper.MainLooper!);

    // Used only to fetch a Google access token for the AI shelf-glyph (best-effort; degrades to the
    // pencil monogram when there's no sign-in or key).
    private readonly VoiceGoogleAccount voiceAccount = new();
    private EditText? newShelfField;

    private LinearLayout? content;
    private ScrollView? scrollHost;
    private EditText? passphraseField;
    private InlineCountdown? restart;
    private string? inlineStatus;
    private string? undoPackage;
    private bool refreshScheduled;
    private bool checkingGitHub;

    protected override void OnCreate(Bundle? savedInstanceState)
    {
        base.OnCreate(savedInstanceState);
        TapWatch.Attach(this);
        PaperTransitions.Apply(this);
        restart = new InlineCountdown(new SystemClockAdapter(),
            TimeSpan.FromSeconds(DesignTokens.Motion.CutoverCountdownSeconds));

        var root = new LinearLayout(this) { Orientation = Orientation.Vertical };

        var scroll = new ScrollView(this);
        scrollHost = scroll;
        content = new LinearLayout(this) { Orientation = Orientation.Vertical };
        var edge = Dp(DesignTokens.Shape.ScreenEdgeDp);
        content.SetPadding(edge, Dp(DesignTokens.Space.X12), edge, edge);
        scroll.AddView(content);
        root.AddView(scroll, new LinearLayout.LayoutParams(
            ViewGroup.LayoutParams.MatchParent, 0) { Weight = 1 });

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
    }

    protected override void OnPause()
    {
        base.OnPause();
        handler.RemoveCallbacksAndMessages(null);
        refreshScheduled = false;
        // An abandoned power countdown is cancelled, never resumed hidden (DESIGN.md §7).
        restart!.Cancel();
    }

    private void Render()
    {
        // The power countdown fires only from a live, visible countdown (DESIGN.md §7).
        if (restart!.HasExpired)
        {
            restart.Cancel();
            try
            {
                PolicyManager.Reboot(this);
                inlineStatus = "Restarting…";
            }
            catch (Exception e)
            {
                inlineStatus = "Couldn’t restart: " + Storyworthtelling.Diagnostics.PlainError.Describe(e);
            }
        }

        content!.RemoveAllViews();

        // §7: every screen opens with the Serif title + a full-width marker underline.
        // Settings takes the neutral resolved mark (like Post/Score), not Flyleaf's amber.
        content.AddView(PaperUi.ScreenHeader(this, "Settings", PaperTheme.ResolvedMark), MatchWrap());

        // The suite's anatomy (audit W8.4b): the Vault, Flyleaf's own groups, Diagnostics, then the build line.
        // Flyleaf has no account to connect; the update token lives with the admin controls.
        accordion ??= new SettingsAccordion(this, Render);
        accordion.Draw(content,
        [
            Section(SettingsAnatomy.Vault, RenderVault),
            Section("Connectivity", RenderConnectivity),
            Section("Apps", RenderApps),
            Section("Hidden for now", RenderHiddenForNow, HiddenForNow.Meta(HiddenForNowWatch.Listed(this).Count)),
            Section("Shelves", RenderShelves),
            Section("Updates", RenderUpdates),
            Section("Power", RenderPower),
            Section("Advanced", RenderAdvanced),
            Section(SettingsAnatomy.Diagnostics, RenderDiagnostics),
        ]);

        if (undoPackage is not null)
        {
            RenderUndoRow(undoPackage);
        }
        else if (inlineStatus is not null)
        {
            var status = PaperUi.Secondary(this, inlineStatus);
            var statusParams = MatchWrap();
            statusParams.TopMargin = Dp(DesignTokens.Space.X4);
            content.AddView(status, statusParams);
        }

        // The build line is PaperUi's now, so every head shows the same one. It used to be a
        // private method here and nowhere else, which is why six of seven apps had none.
        var buildLine = PaperUi.BuildNumber(this, "Flyleaf");
        var buildParams = MatchWrap();
        buildParams.TopMargin = Dp(DesignTokens.Space.X8);
        content.AddView(buildLine, buildParams);

        if (restart!.IsRunning)
        {
            ScheduleRefresh();
        }

        // The status line is appended after every group, so an action on the Connectivity card
        // (the first group) would otherwise report its result off-screen, well below Apps /
        // Shelves / Updates / Power / Vault / Advanced — reading as "nothing happened" even
        // though the status is set correctly. Scroll it into view instead.
        if (inlineStatus is not null)
        {
            scrollHost?.Post(() => scrollHost.FullScroll(FocusSearchDirection.Down));
        }
    }

    // ---- Connectivity: Wi-Fi / mobile data / Bluetooth + scoped deep-links -----

    private void RenderConnectivity()
    {
        var card = StartGroup();

        var wifi = (WifiManager?)GetSystemService(WifiService);
        AddToggleRow(card, "Wi-Fi", null, wifi?.IsWifiEnabled ?? false, on =>
        {
            // SetWifiEnabled is deprecated for ordinary apps on Android 10+, but the device owner is
            // exempt from that block — this is the reliable device-owner path. Wrapped in try/catch
            // because a platform that declines can throw rather than just returning false.
            bool ok;
            try
            {
#pragma warning disable CA1422
                ok = wifi?.SetWifiEnabled(on) ?? false;
#pragma warning restore CA1422
            }
            catch (Exception)
            {
                ok = false;
            }
            if (!ok)
            {
                inlineStatus = "Couldn’t change Wi-Fi from here. Use Choose a network… below.";
                HeadLog.Warn("Connectivity", inlineStatus);
                Render();
            }
        });
        AddNavRow(card, "Choose a network…", null,
            () => OpenSystemPanel(Android.Provider.Settings.ActionWifiSettings, "Wi-Fi settings"));

        // Mobile data On/Off. There is no device-owner API for this, and toggling data needs
        // MODIFY_PHONE_STATE / carrier privileges the lockdown doesn't grant, so this is best-effort:
        // it attempts the call and, where the platform declines, says so instead of pretending.
        var telephony = (TelephonyManager?)GetSystemService(TelephonyService);
        var dataOn = false;
        if (Build.VERSION.SdkInt >= BuildVersionCodes.O)
        {
            // Java's isDataEnabled()/setDataEnabled() bind as one get/set property, DataEnabled.
#pragma warning disable CA1422, CS0618
            try { dataOn = telephony?.DataEnabled ?? false; } catch (Exception) { dataOn = false; }
#pragma warning restore CA1422, CS0618
        }
        var carrier = telephony?.NetworkOperatorName;
        AddToggleRow(card, "Mobile data", string.IsNullOrEmpty(carrier) ? null : carrier, dataOn, on =>
        {
            bool ok;
            try
            {
                if (Build.VERSION.SdkInt < BuildVersionCodes.O || telephony is null)
                {
                    throw new InvalidOperationException("needs Android 8+");
                }
#pragma warning disable CA1422, CS0618
                telephony.DataEnabled = on;
                // Unlike Wi-Fi's SetWifiEnabled/Bluetooth's Enable/Disable, DataEnabled's setter is
                // void — a platform that declines (no MODIFY_PHONE_STATE / carrier privilege) neither
                // throws nor changes anything, so a caught exception alone missed the silent-no-op
                // case: mobile data stayed on with nothing telling the owner why. Reading the state
                // back tells "changed" from "silently ignored" the same way the other two toggles do.
                ok = telephony.DataEnabled == on;
#pragma warning restore CA1422, CS0618
            }
            catch (Exception)
            {
                ok = false;
            }
            if (!ok)
            {
                inlineStatus = "Couldn’t change mobile data on this device. Try Choose a network for the mobile-data panel.";
                HeadLog.Warn("Connectivity", inlineStatus);
                Render();
            }
        });

        var bluetooth = ((BluetoothManager?)GetSystemService(BluetoothService))?.Adapter;
        AddToggleRow(card, "Bluetooth", null, bluetooth?.IsEnabled ?? false, on =>
        {
            // Enable/Disable is deprecated on recent Android and returns false when the platform declines;
            // surface that rather than pretend it worked. Also needs the runtime-granted BLUETOOTH_CONNECT
            // permission (Android 12+) — PolicyManager self-grants it on every policy pass, but wrap in
            // try/catch anyway: a SecurityException (e.g. before the first grant lands) must not crash the
            // launcher, only report the same "couldn't change" status as any other decline.
            bool ok;
            try
            {
#pragma warning disable CA1422
                ok = bluetooth is not null && (on ? bluetooth.Enable() : bluetooth.Disable());
#pragma warning restore CA1422
            }
            catch (Exception)
            {
                ok = false;
            }
            if (!ok)
            {
                inlineStatus = "Couldn’t change Bluetooth on this device.";
                HeadLog.Warn("Connectivity", inlineStatus);
                Render();
            }
        });
        AddNavRow(card, "Pair a device…", null,
            () => OpenSystemPanel(Android.Provider.Settings.ActionBluetoothSettings, "Bluetooth settings"));

        // Fully-editable hotspot SSID/password is system-privileged; the tether panel is the reachable
        // path (confirm on-device — it may show a read-only SSID under the lockdown). The line under it
        // says why the hotspot is unavailable while it is (HotspotGate), and nothing while it is not.
        AddNavRow(card, "Set up a hotspot (name + password)…", HotspotWords(),
            () => OpenSystemPanel("android.settings.TETHER_SETTINGS", "hotspot settings",
                fallback: Android.Provider.Settings.ActionWirelessSettings));
    }

    // Opens a specific system settings panel by action; on a device where it isn't resolvable, tries an
    // optional fallback action, then surfaces an inline status rather than throwing.
    private void OpenSystemPanel(string action, string label, string? fallback = null)
    {
        try
        {
            StartActivity(new Intent(action).AddFlags(ActivityFlags.NewTask));
        }
        catch (Exception)
        {
            if (fallback is not null)
            {
                try { StartActivity(new Intent(fallback).AddFlags(ActivityFlags.NewTask)); return; }
                catch (Exception) { /* fall through to the status */ }
            }
            inlineStatus = $"Couldn’t open {label} on this device.";
            Render();
        }
    }

    // ---- Apps: force-close ----------------------------------------------------

    private void RenderApps()
    {
        var card = StartGroup();
        AddNavRow(card, "Force-close an app", "Stop one that’s misbehaving", ShowForceClosePicker);
    }

    private void ShowForceClosePicker()
    {
        var launcherIntent = new Intent(Intent.ActionMain);
        launcherIntent.AddCategory(Intent.CategoryLauncher);
        var apps = PackageManager!
            .QueryIntentActivities(launcherIntent, (PackageInfoFlags)0)
            .Where(resolveInfo => resolveInfo.ActivityInfo!.PackageName != PackageName)
            .GroupBy(resolveInfo => resolveInfo.ActivityInfo!.PackageName!)
            .Select(group => group.First())
            .OrderBy(resolveInfo => resolveInfo.LoadLabel(PackageManager).ToString())
            .ToList();

        if (apps.Count == 0)
        {
            inlineStatus = "No apps to close.";
            Render();
            return;
        }

        var labels = apps.Select(resolveInfo => resolveInfo.LoadLabel(PackageManager!).ToString()).ToArray();
        ActionCard.Show(this, overlay, "Force-close which app?", null,
            [.. apps.Select((app, index) => new CardAction(labels[index],
                () => ForceClose(app.ActivityInfo!.PackageName!, labels[index])))]);
    }

    private void ForceClose(string package, string label)
    {
        try
        {
            var activityManager = (ActivityManager?)GetSystemService(ActivityService);
            activityManager?.KillBackgroundProcesses(package);
        }
        catch (Exception e)
        {
            inlineStatus = $"Couldn’t close {label}: " + Storyworthtelling.Diagnostics.PlainError.Describe(e);
            Render();
            return;
        }

        // Undo-first (DESIGN.md §7): the app is closed immediately, then an undo row offers to relaunch it.
        inlineStatus = null;
        undoPackage = package;
        Render();
        // The undo row dismisses itself after the standard window (DESIGN.md §7) if nothing taps it.
        handler.RemoveCallbacksAndMessages(null);
        handler.PostDelayed(() =>
        {
            if (undoPackage == package)
            {
                undoPackage = null;
                Render();
            }
        }, (long)DogEar.UndoWindow(this).TotalMilliseconds);
    }

    private void RenderUndoRow(string package)
    {
        var label = LabelFor(package);
        var row = new LinearLayout(this) { Orientation = Orientation.Horizontal };
        row.SetGravity(GravityFlags.CenterVertical);
        row.AddView(PaperUi.Secondary(this, $"Closed {label}."),
            new LinearLayout.LayoutParams(0, ViewGroup.LayoutParams.WrapContent) { Weight = 1 });
        row.AddView(PaperUi.QuietButton(this, "Undo", () =>
        {
            var relaunch = PackageManager!.GetLaunchIntentForPackage(package);
            if (relaunch is not null)
            {
                StartActivity(relaunch);
            }
            undoPackage = null;
            Render();
        }));
        var rowParams = MatchWrap();
        rowParams.TopMargin = Dp(DesignTokens.Space.X4);
        content!.AddView(row, rowParams);
    }

    private string LabelFor(string package)
    {
        try
        {
            return PackageManager!.GetApplicationLabel(
                PackageManager.GetApplicationInfo(package, (PackageInfoFlags)0)).ToString();
        }
        catch (PackageManager.NameNotFoundException)
        {
            return package;
        }
    }

    // ---- Hidden for now: apps opened and closed within ten seconds --------------

    private void RenderHiddenForNow()
    {
        AddCardCaption("An app you open and close within ten seconds hides for an hour. A second time that day hides it until morning.");
        var card = StartGroup();
        if (!HiddenForNowWatch.HasAccess(this))
        {
            AddNavRow(card, "Allow usage access…", "Until you do, no app is hidden.", () => HiddenForNowWatch.OpenAccessSettings(this));
        }

        var hidden = HiddenForNowWatch.Listed(this);
        if (hidden.Count == 0)
        {
            AddCardRow(card, "Nothing is hidden.", null);
            return;
        }

        var now = DateTimeOffset.UtcNow;
        foreach (var app in hidden)
        {
            var coming = app.BroughtBackAt is not null;
            var row = BeginRow(card);
            var words = new LinearLayout(this) { Orientation = Orientation.Vertical };
            words.AddView(PaperUi.Body(this, LabelFor(app.Package)), MatchWrap());
            var line = PaperUi.Secondary(this, HiddenForNow.Line(app, now, TimeZoneInfo.Local));
            line.TextSize = DesignTokens.TypeSp.Label;
            if (coming)
            {
                line.SetTextColor(PaperTheme.ProgressText);
            }

            words.AddView(line, MatchWrap());
            row.AddView(words, new LinearLayout.LayoutParams(0, ViewGroup.LayoutParams.WrapContent) { Weight = 1 });
            row.AddView(PaperUi.SecondaryButton(this, coming ? "Keep hidden" : "Bring back", () =>
            {
                if (coming)
                {
                    HiddenForNowWatch.KeepHidden(this, app.Package);
                }
                else
                {
                    HiddenForNowWatch.BringBack(this, app.Package);
                }

                Render();
            }));
        }

        // The wait counts down while the page is open; it runs all the same once the page is left.
        if (accordion!.IsOpen("Hidden for now") && hidden.Any(app => app.BroughtBackAt is not null))
        {
            ScheduleRefresh();
        }
    }

    // ---- Updates: install owner-app updates now (out of the admin gate) --------

    private void RenderUpdates()
    {
        var card = StartGroup();
        // While a check is running the row is a status line, not a row that leads somewhere: no chevron and no tap. The
        // caption below updates too, but that alone read as "nothing happening" below an unchanged-looking button.
        if (checkingGitHub)
        {
            BeginRow(card).AddView(PaperUi.StatusLine(this, "Checking…"), MatchWrap());
        }
        else
        {
            AddNavRow(card, "Install from GitHub now", null, InstallFromGitHubNow);
        }

        // Show whether the 6-hour channel is actually running and what it last did,
        // so a silent failure (rejected token, signature-mismatched install) is visible.
        var statusStore = new UpdateStatusStore(this);
        var lastRun = statusStore.LastRunUtc;
        if (lastRun is { } runUtc && statusStore.LastSummary is { } summary)
        {
            var when = RelativeTime.Format(runUtc.ToLocalTime(), DateTime.Now);
            AddCardCaption($"Last checked {when}: {summary}", progress: true);
        }
        else
        {
            AddCardCaption("The channel checks every 6 hours. It hasn’t run yet on this phone.");
        }

        // How the watch's last run went, in one sentence; nothing at all when no watch is paired (P14 W-3.1.3).
        if (WatchUpdateLine.Say(new WatchUpdateStore(this).LastRun, DateTimeOffset.UtcNow, TimeZoneInfo.Local) is { } watchLine)
        {
            AddCardCaption(watchLine, progress: true);
        }
    }

    // On-demand run of the owner-app update channel: pull the latest release now and install every
    // com.storyworthtelling app that's new or newer, instead of waiting for the 6-hour worker. force
    // re-checks every asset so it also doubles as a manual retry.
    private async void InstallFromGitHubNow()
    {
        // One deadline for the whole tap, as the worker has one from its start: the watch half starts nothing past it
        // (release A fix round).
        var deadline = RunDeadline.From(DateTimeOffset.UtcNow);
        var installing = TapWatch.Action(FlyleafKeyActions.InstallFromGitHub, TimeSpan.FromMinutes(15));
        inlineStatus = "Checking GitHub… new or updated apps install and appear in Apps.";
        undoPackage = null;
        checkingGitHub = true;
        Render();
        try
        {
            var result = await UpdateService.CheckAndInstallAsync(this, force: true);
            inlineStatus = result.Summarize();
            if (result.AnyFailed || result.State is not Storyworthtelling.Updates.UpdateRunState.Ran)
            {
                installing.Failed(result.Summarize());
            }
            else
            {
                installing.Succeeded();
            }
        }
        catch (Exception e)
        {
            inlineStatus = "Couldn’t install from GitHub: " + Storyworthtelling.Diagnostics.PlainError.Describe(e, "GitHub") + " Tap Install from GitHub now to try again.";
            installing.Failed($"{e.GetType().Name}: {e.Message}");
        }
        checkingGitHub = false;
        Render();

        // Then the watch's turn, once the phone's line is on screen and off this thread; the watch's own line follows
        // when it is done.
        await UpdateService.SendToWatchAsync(this, force: true, deadline);
        if (!IsDestroyed)
        {
            Render();
        }
    }

    // ---- Power: Restart (device-owner reboot) ---------------------------------

    private void RenderPower()
    {
        var card = StartGroup();

        if (restart!.IsRunning)
        {
            var row = BeginRow(card);
            var seconds = (int)Math.Ceiling(restart.Remaining.TotalSeconds);
            var timer = PaperUi.Countdown(this);
            timer.Text = $"0:{seconds:D2}";
            row.AddView(timer, new LinearLayout.LayoutParams(0, ViewGroup.LayoutParams.WrapContent) { Weight = 1 });
            row.AddView(PaperUi.QuietButton(this, "Cancel", () =>
            {
                restart.Cancel();
                Render();
            }));
            AddCardCaption("Restarting when the countdown ends.");
        }
        else
        {
            AddNavRow(card, "Restart", "Counts down in place — no dialog", () =>
            {
                restart!.Start();
                Render();
            });
        }
    }

    // ---- Secrets vault passphrase ---------------------------------------------

    private void RenderVault()
    {
        var card = StartGroup();

        var block = new LinearLayout(this) { Orientation = Orientation.Vertical };
        block.SetPadding(Dp(DesignTokens.Space.X4), Dp(DesignTokens.Space.X3),
            Dp(DesignTokens.Space.X4), Dp(DesignTokens.Space.X4));

        block.AddView(PaperUi.Body(this, "Vault passphrase"), MatchWrap());

        // Shown in the clear (not a password field): it is the one secret NOT kept in the vault, so being
        // able to read and copy it is exactly what lets the owner set the same passphrase in every app.
        passphraseField = PaperUi.MonoField(this, "Choose a passphrase");
        passphraseField.Text = VaultPassphraseStore.Passphrase;
        // There is no Save (§5): the passphrase is the one secret not in the vault, so it is only
        // ever stored here, as it is typed. The update token is set in the admin token card.
        PaperUi.CommitsAsTyped(passphraseField, text => VaultPassphraseStore.Passphrase = text);
        var fieldParams = MatchWrap();
        fieldParams.TopMargin = Dp(DesignTokens.Space.X2);
        block.AddView(passphraseField, fieldParams);

        var helper = PaperUi.Secondary(this,
            "Encrypts the shared Drive backup of this phone’s keys so a reset can restore them. " +
            "Shown in the clear so you can copy it into your other apps.");
        helper.TextSize = DesignTokens.TypeSp.Label;
        var helperParams = MatchWrap();
        helperParams.TopMargin = Dp(DesignTokens.Space.X2);
        block.AddView(helper, helperParams);

        card.AddView(block, MatchWrap());
    }

    // The hotspot's reason is whoever holds the lockdown's: Hardcover's words once it does (release 3).
    private string? HotspotWords()
    {
        if (PolicyManager.IsDeviceOwner(this) || !HardcoverLink.HoldsTheLockdown(this))
        {
            return HotspotWatch.Words(this);
        }
        return HardcoverLink.Read(this)?.HotspotReason is { Length: > 0 } words ? words : null;
    }

    // ---- Advanced: the gated admin escape hatch -------------------------------

    private void RenderAdvanced()
    {
        var card = StartGroup();
        // Once Hardcover holds the lockdown (release 3), Admin is its screen (H30); with neither app the owner, Flyleaf
        // is a plain launcher and draws no Admin row (H31).
        switch (LockdownRole.Admin(HardcoverLink.Role(this)))
        {
            case AdminRow.Hardcovers:
                AddNavRow(card, "Admin (device-owner controls)…", null, OpenHardcoverAdmin);
                return;
            case AdminRow.None:
                return;
        }
        AddNavRow(card, "Admin (device-owner controls)…", null,
            () => StartActivity(new Intent(this, typeof(UnlockActivity))));
        // Hardcover, once installed (release 2): its screen shows the passphrase arrived and what it read from the
        // lockdown file, until it takes the lockdown over (release 3).
        if (HardcoverInstalled())
        {
            AddNavRow(card, "Hardcover…", null, () => StartActivity(new Intent().SetComponent(
                new ComponentName(HardcoverContract.Package, HardcoverContract.AdminActivity))));
        }
    }

    private void OpenHardcoverAdmin()
    {
        HardcoverNotices.Seen(this);
        StartActivity(new Intent().SetComponent(new ComponentName(HardcoverContract.Package, HardcoverContract.AdminActivity)));
    }

    private bool HardcoverInstalled()
    {
        try
        {
            PackageManager!.GetPackageInfo(HardcoverContract.Package, (Android.Content.PM.PackageInfoFlags)0);
            return true;
        }
        catch (Android.Content.PM.PackageManager.NameNotFoundException)
        {
            return false;
        }
    }

    private void RenderDiagnostics()
    {
        var card = StartGroup();
        // The log loop's screen: what went wrong since the logs last went to Drive, and Send logs now.
        AddNavRow(card, "Diagnostics", null, () => LoopDiagnosticsActivity.Open(this));
    }

    private SettingsAccordion? accordion;

    // The group each Render* method is filling while the accordion draws it.
    private LinearLayout? groupBody;

    private LinearLayout GroupBody => groupBody ?? content!;

    private SettingsSection Section(string title, Action render, string? meta = null) => new(title, meta, body =>
    {
        groupBody = body;
        try
        {
            render();
        }
        finally
        {
            groupBody = null;
        }
    });

    // ---- Shelves (#11): create / rename / reorder / remove the tray categories -

    private void RenderShelves()
    {
        var card = StartGroup();

        var catalog = new CategoryStore(this).Load();
        var ids = catalog.Categories.Select(c => c.Id).ToList();
        foreach (var category in catalog.Categories)
        {
            AddShelfRow(card, category, ids);
        }
        AddShelfAddRow(card);

        AddCardCaption("The category shelves your apps sort onto. A new shelf gets a bronze bookend painted " +
            "from its name when you’re signed in with Google, and a pencil monogram until then. Redraw paints it again.");

        // The AI glyph reads the shared Claude key from the encrypted vault on Drive, which needs a Google
        // sign-in. Without it there was no path to sign in, so the glyph stayed a monogram (P5-27).
        if (VoiceGoogleAccount.IsSignedIn && !GoogleSignInHealth.NeedsSignIn())
        {
            AddCardCaption($"Signed in with Google as {VoiceGoogleAccount.Email}, so bookends can be painted.");
        }
        else
        {
            var signIn = PaperUi.SecondaryButton(this, GoogleSignInHealth.ButtonLabel("Sign in with Google to paint bookends"), SignInWithGoogle);
            var lp = MatchWrap();
            lp.TopMargin = Dp(DesignTokens.Space.X2);
            GroupBody.AddView(signIn, lp);
        }
    }

    private void AddShelfRow(LinearLayout card, Category category, List<string> orderedIds)
    {
        var row = BeginRow(card);

        // The actual bookend the shelf carries in the tray, drawn at settings scale — the same
        // upright wall + bronze glyph statue, not a stand-in monogram label.
        var glyph = new BookendChipView(this, category.Glyph);
        var glyphParams = new LinearLayout.LayoutParams(Dp(40), Dp(44)) { MarginEnd = Dp(DesignTokens.Space.X3) };
        row.AddView(glyph, glyphParams);

        var name = PaperUi.Body(this, category.Name);
        name.Clickable = true;
        name.Click += (_, _) => RenameShelf(category);
        row.AddView(name, new LinearLayout.LayoutParams(0, ViewGroup.LayoutParams.WrapContent) { Weight = 1 });

        var index = orderedIds.IndexOf(category.Id);
        if (index > 0)
        {
            row.AddView(PaperUi.IconButton(this, "↑", $"Move {category.Name} up", () => MoveShelf(category.Id, -1)));
        }
        if (index < orderedIds.Count - 1)
        {
            row.AddView(PaperUi.IconButton(this, "↓", $"Move {category.Name} down", () => MoveShelf(category.Id, +1)));
        }
        row.AddView(PaperUi.QuietButton(this, "Redraw", () => RegenerateShelfGlyph(category.Id, category.Name)));
        row.AddView(PaperUi.QuietButton(this, "Remove", () => RemoveShelf(category.Id)));
    }

    // A shelf's painted bookend is a first attempt, not a final answer — the owner should be able to
    // ask again for one that isn't great, rather than living with it or deleting and recreating the
    // whole shelf just to get a fresh painting.
    private void RegenerateShelfGlyph(string id, string name)
    {
        inlineStatus = $"Painting a bookend for {name}…";
        Render();
        UpgradeShelfGlyphAsync(id, name);
    }

    private void AddShelfAddRow(LinearLayout card)
    {
        var row = BeginRow(card);
        newShelfField = new EditText(this) { Hint = "New shelf name" };
        newShelfField.SetTextColor(PaperTheme.Ink);
        newShelfField.SetHintTextColor(PaperTheme.InkSoft);
        newShelfField.Typeface = PaperTheme.SerifRegular(this);
        row.AddView(newShelfField, new LinearLayout.LayoutParams(0, ViewGroup.LayoutParams.WrapContent) { Weight = 1 });
        row.AddView(PaperUi.QuietButton(this, "Add", () => AddShelf(newShelfField.Text)));
    }

    private async void SignInWithGoogle()
    {
        try
        {
            await voiceAccount.SignIn(this);
            Recreate(); // rebuild the screen so the status updates and new glyphs can upgrade
        }
        catch (Exception)
        {
            // Best-effort: a cancelled or failed sign-in leaves the monogram fallback in place.
        }
    }

    protected override void OnActivityResult(int requestCode, Result resultCode, Android.Content.Intent? data)
    {
        base.OnActivityResult(requestCode, resultCode, data);
        if (requestCode == VoiceGoogleAccount.RequestCode)
        {
            VoiceGoogleAccount.HandleChooserResult(resultCode, data);
        }
    }

    private void AddShelf(string? name)
    {
        var trimmed = (name ?? string.Empty).Trim();
        if (trimmed.Length == 0)
        {
            inlineStatus = "Name the shelf first.";
            Render();
            return;
        }
        var store = new CategoryStore(this);
        var catalog = store.Load().WithAdded(trimmed, ShelfGlyphMaker.Monogram(trimmed));
        store.Save(catalog);
        inlineStatus = null;
        Render();
        // The shelf shows immediately with its monogram; quietly upgrade to the AI glyph if one lands.
        UpgradeShelfGlyphAsync(catalog.Categories[^1].Id, trimmed);
    }

    // The vector first (it is what the shelf draws until a painting lands, and after one is lost), then the
    // painted bookend (Phase 2, release 1). The painting is kept even if this screen has gone by the time it
    // lands, since the owner asked for it; only the status line needs the screen.
    private async void UpgradeShelfGlyphAsync(string id, string name)
    {
        var app = ApplicationContext!;
        var maker = new ShelfGlyphMaker(voiceAccount.GetAccessToken);
        var fallback = PaintedGlyph.Fallback(new CategoryStore(app).Load().ById(id)?.Glyph) ?? ShelfGlyphMaker.Monogram(name);
        if (fallback.StartsWith("mono:", StringComparison.Ordinal)
            && await maker.AiGlyphAsync(name, CancellationToken.None) is { } vector)
        {
            fallback = vector;
            SaveShelfGlyph(app, id, fallback);
            if (!IsFinishing)
            {
                Render();
            }
        }

        var painted = await maker.PaintAsync(app, id, name, fallback, CancellationToken.None);
        if (painted is not null)
        {
            SaveShelfGlyph(app, id, painted);
        }
        if (IsFinishing)
        {
            return;
        }
        // Reachable both from creation and from an explicit Redraw tap; say something either way, rather
        // than leaving a "Painting…" status on screen forever.
        inlineStatus = painted is not null
            ? null
            : VoiceGoogleAccount.IsSignedIn
                ? $"Couldn’t paint a bookend for {name}. Kept the current one."
                : $"Sign in with Google to paint a bookend for {name}.";
        Render();
    }

    private static void SaveShelfGlyph(Context app, string id, string glyph)
    {
        var store = new CategoryStore(app);
        var catalog = store.Load();
        if (!catalog.Contains(id))
        {
            return; // the shelf was removed before the glyph arrived
        }
        var updated = catalog.WithGlyph(id, glyph);
        store.Save(updated);
        BookendFiles.ForgetOthers(app, id, glyph);
    }

    private void RenameShelf(Category category)
    {
        ActionCard.AskText(this, overlay, $"Rename {category.Name}", null, "Shelf name", category.Name, "Rename", text =>
        {
            var name = text.Trim();
            if (name.Length == 0)
            {
                return "A shelf needs a name.";
            }

            var store = new CategoryStore(this);
            store.Save(store.Load().WithRenamed(category.Id, name));
            Render();
            return null;
        });
    }

    private void RemoveShelf(string id)
    {
        var store = new CategoryStore(this);
        var catalog = store.Load().WithRemoved(id);
        store.Save(catalog);
        BookendFiles.ForgetOthers(this, id, keep: null);
        // Apps on the removed shelf fall loose in the tray automatically.
        Render();
    }

    private void MoveShelf(string id, int delta)
    {
        var store = new CategoryStore(this);
        var catalog = store.Load();
        var ids = catalog.Categories.Select(c => c.Id).ToList();
        var index = ids.IndexOf(id);
        var target = index + delta;
        if (index < 0 || target < 0 || target >= ids.Count)
        {
            return;
        }
        (ids[index], ids[target]) = (ids[target], ids[index]);
        store.Save(catalog.Reordered(ids));
        Render();
    }

    // ---- Card building blocks -------------------------------------------------

    // Opens a group: a Serif group label, then an empty hairline-ruled card (paper-bright over the
    // paper grain) that the Render* methods fill with rows.
    // The rows of one group, flat under the accordion's heading (Pulp's ruled rows, audit W8.4b): no card
    // around them, hairlines between them. The label is the accordion's, so it is not drawn twice.
    private LinearLayout StartGroup()
    {
        var card = new LinearLayout(this) { Orientation = Orientation.Vertical };
        GroupBody.AddView(card, MatchWrap());
        return card;
    }

    // A padded horizontal row inside a card, with a hairline divider above it when it isn't the first.
    private LinearLayout BeginRow(LinearLayout card)
    {
        if (card.ChildCount > 0)
        {
            var divider = new View(this);
            divider.SetBackgroundColor(PaperTheme.Hairline);
            card.AddView(divider, new LinearLayout.LayoutParams(
                ViewGroup.LayoutParams.MatchParent, Dp(DesignTokens.Shape.HairlineDp)));
        }
        var row = new LinearLayout(this) { Orientation = Orientation.Horizontal };
        row.SetGravity(GravityFlags.CenterVertical);
        row.SetPadding(Dp(DesignTokens.Space.X4), Dp(DesignTokens.Space.X3),
            Dp(DesignTokens.Space.X4), Dp(DesignTokens.Space.X3));
        card.AddView(row, new LinearLayout.LayoutParams(
            ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.WrapContent));
        return row;
    }

    // A card row with a title (and optional description), returned so the caller can append a trailing
    // control. The text column takes the leftover width.
    private LinearLayout AddCardRow(LinearLayout card, string title, string? desc)
    {
        var row = BeginRow(card);
        var column = new LinearLayout(this) { Orientation = Orientation.Vertical };
        column.AddView(PaperUi.Body(this, title), MatchWrap());
        if (!string.IsNullOrEmpty(desc))
        {
            var descView = PaperUi.Secondary(this, desc!);
            descView.TextSize = DesignTokens.TypeSp.Label;
            var descParams = MatchWrap();
            descParams.TopMargin = Dp(DesignTokens.Space.X1);
            column.AddView(descView, descParams);
        }
        row.AddView(column, new LinearLayout.LayoutParams(0, ViewGroup.LayoutParams.WrapContent) { Weight = 1 });
        return row;
    }

    // A tappable row that leads somewhere: a chevron on the right and the whole row acts as the tap.
    private void AddNavRow(LinearLayout card, string title, string? desc, Action onClick)
    {
        var row = AddCardRow(card, title, desc);
        var chevron = PaperUi.Secondary(this, "›");
        chevron.SetTextColor(PaperTheme.InkSoft);
        row.AddView(chevron, new LinearLayout.LayoutParams(
            ViewGroup.LayoutParams.WrapContent, ViewGroup.LayoutParams.WrapContent));
        row.Clickable = true;
        row.Click += (_, _) => onClick();
    }

    // A row with an On/Off segmented control (the kit's toggle, §8 highlighter wash — not an iOS switch).
    private void AddToggleRow(LinearLayout card, string title, string? desc, bool isOn, Action<bool> onChange)
    {
        var row = AddCardRow(card, title, desc);
        var toggle = PaperUi.Segmented(this, ["On", "Off"], index => KeyActs.Run(
            TapWatch.Action(FlyleafKeyActions.Connectivity, KeyActs.Local), () => onChange(index == 0)), isOn ? 0 : 1, PaperTheme.Accent);
        // The segmented cells are equal-weight, so the control needs a bounded width to lay out.
        row.AddView(toggle, new LinearLayout.LayoutParams(Dp(128), ViewGroup.LayoutParams.WrapContent));
    }

    // A quiet caption beneath a card — a status sentence (DESIGN.md §7), optionally in the
    // In-progress hue for "last checked …" style lines.
    private void AddCardCaption(string text, bool progress = false)
    {
        var view = PaperUi.Secondary(this, text);
        view.TextSize = DesignTokens.TypeSp.Label;
        if (progress)
        {
            view.SetTextColor(PaperTheme.ProgressText);
        }
        var lp = MatchWrap();
        lp.TopMargin = Dp(DesignTokens.Space.X2);
        GroupBody.AddView(view, lp);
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
            Render();
        }, 1000);
    }

    private int Dp(int value) => PaperTheme.Dp(this, value);

    private static LinearLayout.LayoutParams MatchWrap() =>
        new(ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.WrapContent);
}
