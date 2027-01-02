using Codex.Ui.Voice;
using Storyworthtelling.Diagnostics;
using Codex.Domain.Diagnostics;
using Android.App;
using Android.Content;
using Android.Content.PM;
using Android.Graphics.Drawables;
using Android.OS;
using Android.Views;
using Android.Widget;
using Codex.Domain.Apps;
using Codex.Domain.Calls;
using Codex.Domain.Design;
using Codex.Domain.Policy;
using Codex.Ui;
using Storyworthtelling.Voice.Secrets;

namespace Flyleaf;

/// <summary>
/// The Flyleaf home: one continuous realistic bookcase (a scoped DESIGN.md §1/§5 exception).
/// The top is the mantel-clock shelf over the six cover-out home books; scrolling down reveals
/// the tray on the same shelf — the owner's sibling apps (cover-out), the category shelves
/// (spine-out, bronze bookends), and the loose apps. Tap a book to open it; long-press for the
/// Paper action card (Move to shelf / Feature on home / Unshelf / Uninstall); long-press the clock
/// for Settings. A book with a notification flies a bookmark tab. Fully immersive — no bars.
/// </summary>
[Activity(
    Label = "Flyleaf",
    MainLauncher = true,
    Exported = true,
    LaunchMode = Android.Content.PM.LaunchMode.SingleTask,
    StateNotNeeded = true,
    Theme = "@style/Theme.FocusPhone.Paper")]
[IntentFilter(
    [Intent.ActionMain],
    Categories = [Intent.CategoryHome, Intent.CategoryDefault])]
public class HomeActivity : Activity
{
    private BookshelfView? shelf;
    private ShelfArt? art;
    private FrameLayout? root;
    private Button? setDefaultLauncherButton;
    private Button? setDefaultBrowserButton;
    private LinearLayout? callBar;
    private Button? callButton;
    private const int RequestBrowserRoleCode = 4200;
    private const int RequestUninstallCode = 4201;

    // The Google account is used for the vault-backed update-token restore and the cover-load
    // voiced hello. Best-effort: both no-op until a Google account is signed in.
    private readonly Codex.Ui.Voice.VoiceGoogleAccount voiceAccount = new();
    private Codex.Ui.Voice.VoiceGreeting? greeting;

    // The cover-load overlay is a cold-start moment only — shown once per process, not on every
    // Home press (a launcher should return you to the shelf instantly).
    private static bool coverShownThisProcess;

    private TimeTickReceiver? timeTickReceiver;
    private NotificationsChangedReceiver? notificationsReceiver;
    private UninstallResultReceiver? uninstallReceiver;

    // Asks the listener to re-broadcast the bookmarks on resume and every BookmarkRefresh.IntervalMs while
    // Home is in front; stopped on pause, so an unseen change is picked up within one interval.
    private Handler? bookmarkTimer;

    private const string UninstallResultAction = "com.storyworthtelling.focusphone.launcher.UNINSTALL_RESULT";
    private const string UninstallNoticeKey = "uninstall";

    // Keyed by package; the value is the normalized urgency TileNotificationListener broadcast
    // (0/1/2 — see its Urgency method), which ShelfArt.NotificationHue maps to a role hue. A key's
    // mere presence is still "has a notification" for HasNotification.
    private readonly Dictionary<string, BookmarkRole> notificationPriorities = [];

    protected override void OnCreate(Bundle? savedInstanceState)
    {
        base.OnCreate(savedInstanceState);
        TapWatch.Attach(this);
        PaperTransitions.Apply(this);
        GoImmersive();
        RestoreUpdateTokenFromVault();
        SetContentView(BuildLayout());
        PolicyManager.ApplyCurrentPolicy(this);
        CrashReporter.ShowPendingCrash(this);
        if (!coverShownThisProcess)
        {
            coverShownThisProcess = true;
            ShowCoverLoad();
        }
    }

    // The frameless cover-load moment: the Flyleaf cover full-bleed over the shelf with a
    // time-aware voiced hello (hidden when there's no profile/key), then a gentle fade to the shelf.
    private void ShowCoverLoad()
    {
        var overlay = new FrameLayout(this);
        overlay.AddView(new CoverView(this), new FrameLayout.LayoutParams(
            ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.MatchParent));

        // §4, §14: a voiced line is the owner's hand, Italianno in ink-blue, and it sits on a slip of
        // paper laid on the cover, since ink-blue on the warm identity ground would not read.
        var hello = PaperUi.Voice(this, string.Empty);
        hello.Gravity = GravityFlags.Center;
        hello.Visibility = ViewStates.Invisible;
        hello.Background = PaperUi.Fill(this, PaperTheme.Paper, DesignTokens.Shape.RadiusCard);
        var padX = PaperTheme.Dp(this, DesignTokens.Space.X6);
        var padY = PaperTheme.Dp(this, DesignTokens.Space.X3);
        hello.SetPadding(padX, padY, padX, padY);
        var margin = PaperTheme.Dp(this, DesignTokens.Space.X8);
        overlay.AddView(hello, new FrameLayout.LayoutParams(
            ViewGroup.LayoutParams.WrapContent, ViewGroup.LayoutParams.WrapContent)
        {
            Gravity = GravityFlags.Bottom | GravityFlags.CenterHorizontal,
            BottomMargin = margin,
            LeftMargin = margin,
            RightMargin = margin,
        });

        root!.AddView(overlay, new FrameLayout.LayoutParams(
            ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.MatchParent));

        greeting ??= new Codex.Ui.Voice.VoiceGreeting(
            voiceAccount.GetAccessToken, "Flyleaf", Path.Combine(FilesDir!.AbsolutePath, "voice-seats.json"));
        ComposeHelloThenFade(overlay, hello);
    }

    private async void ComposeHelloThenFade(FrameLayout overlay, TextView hello)
    {
        // The part of the day rather than the minute, so the line is kept and reused until the next part (efficiency §4).
        var timeContext = $"the owner just opened Flyleaf; it is {Codex.Domain.Voice.PartOfDay.Of(DateTime.Now)}";
        var compose = greeting!.ComposeAsync(
            Storyworthtelling.CallSheet.CallSheet.For("Flyleaf", "welcome"), timeContext, CancellationToken.None);
        var finished = await Task.WhenAny(compose, Task.Delay(DesignTokens.Motion.CoverHelloWaitMs));
        var message = ReferenceEquals(finished, compose) && compose.IsCompletedSuccessfully ? compose.Result : string.Empty;
        if (!string.IsNullOrWhiteSpace(message))
        {
            hello.Text = message;
            hello.Visibility = ViewStates.Visible;
            // A beat to read it, or the longer one the person asked Android for (audit W9.3).
            await Task.Delay(PaperMotion.ReadingTime(this, DesignTokens.Motion.CoverReadBeatMs));
        }
        else
        {
            await Task.Delay(DesignTokens.Motion.CoverBeatMs); // a brief cover beat, then reveal the shelf
        }
        if (IsFinishing)
        {
            return;
        }
        overlay.Animate()!.Alpha(0f)!.SetDuration(PaperMotion.Reduced ? 0 : DesignTokens.Motion.InkMs)!
            .WithEndAction(new Java.Lang.Runnable(() => (overlay.Parent as ViewGroup)?.RemoveView(overlay)))!.Start();
    }

    private void GoImmersive()
    {
        Window!.DecorView.SystemUiFlags =
            SystemUiFlags.LayoutStable | SystemUiFlags.LayoutHideNavigation | SystemUiFlags.LayoutFullscreen |
            SystemUiFlags.HideNavigation | SystemUiFlags.Fullscreen | SystemUiFlags.ImmersiveSticky;
    }

    private View BuildLayout()
    {
        art = new ShelfArt(this, () => notificationPriorities);
        shelf = new BookshelfView(this, art)
        {
            ItemTapped = OnItemTapped,
            ItemLongPressed = OnItemLongPressed,
        };

        var scroller = new ScrollView(this) { FillViewport = true };
        scroller.SetBackgroundColor(PaperTheme.WalnutDeep);
        scroller.AddView(shelf, new ViewGroup.LayoutParams(
            ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.WrapContent));

        root = new FrameLayout(this);
        root.AddView(scroller, new FrameLayout.LayoutParams(
            ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.MatchParent));

        // A quiet paper prompt over the shelf until Flyleaf holds the home role (ROLE_HOME can't be
        // force-granted, so it opens the system Home-app picker). Vanishes once we're the default.
        setDefaultLauncherButton = PaperUi.SecondaryButton(this, "Set Flyleaf as your home app", () =>
            StartActivity(new Intent(Android.Provider.Settings.ActionHomeSettings)));
        setDefaultLauncherButton.Visibility = ViewStates.Gone;
        root.AddView(setDefaultLauncherButton, new FrameLayout.LayoutParams(
            ViewGroup.LayoutParams.WrapContent, ViewGroup.LayoutParams.WrapContent)
        {
            Gravity = GravityFlags.Center,
        });

        // Same idea, for the restricted browser. Unlike ROLE_HOME, ROLE_BROWSER is directly
        // requestable, so this asks outright rather than only deep-linking to Settings — the owner
        // previously had to find the default-apps screen themselves (via a workaround) to make
        // links open in Flyleaf's contained browser instead of full Chrome.
        setDefaultBrowserButton = PaperUi.SecondaryButton(this, "Set Flyleaf as your browser", RequestBrowserRole);
        setDefaultBrowserButton.Visibility = ViewStates.Gone;
        root.AddView(setDefaultBrowserButton, new FrameLayout.LayoutParams(
            ViewGroup.LayoutParams.WrapContent, ViewGroup.LayoutParams.WrapContent)
        {
            Gravity = GravityFlags.Center,
            TopMargin = PaperTheme.Dp(this, DesignTokens.Space.X12),
        });

        // The way back into a phone call. The lockdown's disabled status bar takes the ongoing-call
        // chip and the shade with it, so leaving the call screen (or pressing Home while it rang)
        // left the call with nowhere to return to. Pinned while a call lasts, gone the moment it ends.
        callButton = PaperUi.PrimaryButton(this, string.Empty, OpenCurrentCall);
        callBar = PaperUi.BottomBar(this, callButton);
        callBar.SetBackgroundColor(PaperTheme.Paper);
        callBar.Visibility = ViewStates.Gone;
        root.AddView(callBar, new FrameLayout.LayoutParams(
            ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.WrapContent)
        {
            Gravity = GravityFlags.Bottom,
        });
        return root;
    }

    protected override void OnResume()
    {
        base.OnResume();
        // Home coming to the front while a locked hand-off runs is Home pressed: the way out (D288).
        LockedSessionController.OnHome(this);
        if (!PolicyManager.IsDeviceOwner(this) && HardcoverLink.HoldsTheLockdown(this))
        {
            HardcoverLink.Home(this); // the locked session is Hardcover's once it holds the lockdown
        }
        // Before the scene is drawn: what was left within ten seconds is worked out behind it and redraws the shelf.
        HiddenForNowWatch.Changed += OnHiddenForNowChanged;
        HiddenForNowWatch.Look(this);
        UpdateUsageAccessNotice();
        HardcoverNotices.Show(this, root!, () =>
        {
            HardcoverNotices.Seen(this);
            StartActivity(new Intent().SetComponent(new ComponentName(
                Storyworthtelling.Updates.HardcoverContract.Package, Storyworthtelling.Updates.HardcoverContract.AdminActivity)));
        });
        ReloadScene();
        UpdateClock();
        // Google turned the background sign-in away: say so behind the fold (audit 11 §4).
        GoogleSignInHealth.ShowNotice(this, root!);
        UpdateSetDefaultLauncherButton();
        UpdateSetDefaultBrowserButton();
        UpdateCallBar();
        timeTickReceiver = new TimeTickReceiver(UpdateClock);
        RegisterReceiver(timeTickReceiver, new IntentFilter(Intent.ActionTimeTick));
        notificationsReceiver = new NotificationsChangedReceiver(OnNotificationsChanged);
        RegisterReceiver(notificationsReceiver,
            new IntentFilter(TileNotificationListener.ActionNotificationsChanged), ReceiverFlags.NotExported);
        uninstallReceiver = new UninstallResultReceiver(this);
        RegisterReceiver(uninstallReceiver, new IntentFilter(UninstallResultAction), ReceiverFlags.NotExported);
        bookmarkTimer ??= new Handler(Looper.MainLooper!);
        RequestBookmarkRefresh();
    }

    private void RequestBookmarkRefresh()
    {
        var request = new Intent(TileNotificationListener.ActionRefreshNotifications);
        request.SetPackage(PackageName);
        SendBroadcast(request);
        bookmarkTimer?.PostDelayed(() => RequestBookmarkRefresh(), BookmarkRefresh.IntervalMs);
    }

    protected override void OnPause()
    {
        base.OnPause();
        HiddenForNowWatch.Changed -= OnHiddenForNowChanged;
        UnregisterReceiver(timeTickReceiver);
        UnregisterReceiver(notificationsReceiver);
        UnregisterReceiver(uninstallReceiver);
        bookmarkTimer?.RemoveCallbacksAndMessages(null);
    }

    // Receives the device-owner uninstall result: on success/failure it rebuilds the shelf (so a removed
    // app disappears immediately); if the platform needs a user confirm (the silent path was refused), it
    // launches the confirm intent the installer handed back.
    private sealed class UninstallResultReceiver(HomeActivity activity) : BroadcastReceiver
    {
        private const int StatusPendingUserAction = -1; // PackageInstaller.STATUS_PENDING_USER_ACTION

        public override void OnReceive(Context? context, Intent? intent)
        {
            var status = intent?.GetIntExtra(PackageInstaller.ExtraStatus, (int)PackageInstallStatus.Failure)
                ?? (int)PackageInstallStatus.Failure;
            if (status == StatusPendingUserAction
                && intent?.GetParcelableExtra(Intent.ExtraIntent) is Intent confirm)
            {
                confirm.SetFlags(ActivityFlags.NewTask);
                activity.StartActivity(confirm);
                return;
            }
            var succeeded = status == (int)PackageInstallStatus.Success;
            var reason = intent?.GetStringExtra(PackageInstaller.ExtraStatusMessage) ?? $"status {status}";
            var package = intent?.GetStringExtra(PackageInstaller.ExtraPackageName) ?? "an app";
            if (PendingUninstalls.TryRemove(package, out var action))
            {
                if (succeeded)
                {
                    action.Succeeded();
                }
                else
                {
                    action.Failed($"refused by the platform ({reason})");
                }
            }
            if (!succeeded)
            {
                // A refused uninstall used to clear the notice and reload an unchanged shelf — exactly
                // "nothing happened". Record why, and say so on the dog-ear.
                new PolicyAuditStore(activity).Record(PolicyEventKind.UninstallFailed,
                    $"Uninstall of {package} was refused by the platform ({reason}).");
            }
            activity.RunOnUiThread(() =>
            {
                DogEar.SetNotice(activity, activity.root!, UninstallNoticeKey, succeeded
                    ? null
                    : new DogEar.Notice("Couldn’t uninstall", reason, PaperTheme.ProblemMark));
                activity.ReloadScene();
            });
        }
    }

    public override void OnWindowFocusChanged(bool hasFocus)
    {
        base.OnWindowFocusChanged(hasFocus);
        if (hasFocus)
        {
            GoImmersive(); // re-hide the bars after a transient system UI reveal
        }
    }

    private void ReloadScene()
    {
        var catalog = new CategoryStore(this).Load();
        var home = new HomeFeatureStore(this).Load();
        var scene = new ShelfSceneBuilder(this).Build(catalog, home);
        shelf!.SetScene(scene);
    }

    private void OnHiddenForNowChanged() => RunOnUiThread(() =>
    {
        if (!IsFinishing)
        {
            ReloadScene();
        }
    });

    // Without usage access nothing is ever hidden, and nothing else would say so.
    private void UpdateUsageAccessNotice() => DogEar.SetNotice(this, root!, UsageAccessNotice, HiddenForNowWatch.HasAccess(this)
        ? null
        : new DogEar.Notice(
            "Flyleaf needs usage access.",
            "It’s how Flyleaf sees that an app was opened and closed within ten seconds. Until you allow it, no app is hidden.",
            DogEar.Hues.Caution,
            "Allow",
            () => HiddenForNowWatch.OpenAccessSettings(this)));

    private const string UsageAccessNotice = "usage-access";

    private void UpdateClock() => shelf?.SetTime(DateTime.Now.TimeOfDay);

    private void OnNotificationsChanged(IReadOnlyDictionary<string, BookmarkRole> priorities)
    {
        notificationPriorities.Clear();
        foreach (var (package, priority) in priorities)
        {
            notificationPriorities[package] = priority;
        }
        shelf?.RefreshBookmarks();
        UpdateCallBar();
    }

    private void UpdateCallBar()
    {
        var (kind, target) = CallScreen.Current;
        var label = CallNotice.ActionLabel(kind);
        if (label is null || target is null)
        {
            callBar!.Visibility = ViewStates.Gone;
            return;
        }
        callButton!.Text = label;
        callBar!.Visibility = ViewStates.Visible;
    }

    private void OpenCurrentCall()
    {
        var answering = TapWatch.Action(FlyleafKeyActions.AnswerCall, KeyActs.Local);
        var (kind, target) = CallScreen.Current;
        var opened = kind == CallNoticeKind.Incoming
            ? CallScreen.Ring(this, target)
            : target is not null && CallScreen.Open(target);
        if (!opened)
        {
            // The call ended between the bar being drawn and the tap.
            answering.Failed("the call screen didn’t open");
            callBar!.Visibility = ViewStates.Gone;
            return;
        }
        answering.Succeeded();
    }

    // ---- Interactions ----

    private void OnItemTapped(PlacedItem item)
    {
        if (item.Key == BookshelfLayout.ClockKey)
        {
            return; // the clock is glanced, not tapped; long-press opens Settings
        }
        var intent = PackageManager!.GetLaunchIntentForPackage(item.Key);
        if (intent is not null)
        {
            StartActivity(intent);
        }
        else
        {
            // Behind the fold, not a toast (audit W8.2): the update channel may still be installing it.
            DogEar.SetNotice(this, root, NotInstalledNotice, new DogEar.Notice(
                $"{art!.Label(item.Key)} isn’t installed.",
                "Its book is still on the shelf, but the app isn’t on this phone. If it is one of the suite’s, Flyleaf installs it on its next update check.",
                DogEar.Hues.Caution));
        }
    }

    private const string NotInstalledNotice = "not-installed";

    private void OnItemLongPressed(PlacedItem item)
    {
        if (item.Key == BookshelfLayout.ClockKey)
        {
            StartActivity(new Intent(this, typeof(LauncherSettingsActivity)));
            return;
        }
        ShowAppMenu(item.Key);
    }

    private void ShowAppMenu(string package)
    {
        var label = art!.Label(package);
        var actions = new List<(string Label, Action OnClick)>();
        if (!AppTrayLayout.IsRepoApp(package))
        {
            actions.Add(("Move to shelf…", () => ShowShelfPicker(package, label)));
        }
        actions.Add(("Feature on home", () => ShowFeaturePicker(package, label)));
        actions.Add(("Unshelf", () => UnshelveWithUndo(package, label)));
        // Suspend too (H12): drawn only while Hardcover holds the lockdown, and never for an app it would refuse.
        if (LockdownRole.OffersSuspendToo(HardcoverLink.Role(this)) && !HardBlock.IsFirstParty(package))
        {
            actions.Add(("Unshelf and suspend", () => UnshelveAndSuspendWithUndo(package, label)));
        }
        if (package != PackageName)
        {
            // Every app can be removed except Flyleaf itself, the device owner holding the lockdown.
            actions.Add(("Uninstall", () => UninstallApp(package, label)));
        }
        ShowPaperMenu(label, actions);
    }

    // Device-owner SILENT uninstall (owner's call): as device owner, Flyleaf can remove an app outright via
    // the PackageInstaller, no system dialog. The long-press action card is the deliberate confirmation. The
    // result broadcast rebuilds the shelf so the app disappears at once; if the platform can't do it silently
    // (not device owner for this app), it hands back a confirm intent we launch instead of failing.
    //
    // An "Uninstalling…" dog-ear notice goes up the moment this is invoked and is cleared by the result
    // receiver: the silent path is asynchronous with nothing else on screen changing meanwhile, so without
    // it a tap reads as "nothing happened" for however long the broadcast takes to arrive — or forever, if
    // it never does.
    // The uninstall's key action, until the platform's result broadcast answers it (by package).
    private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, Storyworthtelling.Diagnostics.KeyAction> PendingUninstalls = new();

    private void UninstallApp(string package, string label)
    {
        PendingUninstalls[package] = TapWatch.Action(FlyleafKeyActions.Uninstall, TimeSpan.FromMinutes(2));
        DogEar.SetNotice(this, root!, UninstallNoticeKey,
            new DogEar.Notice("Uninstalling…", label, PaperTheme.ProgressMark));

        if (!PolicyManager.IsDeviceOwner(this))
        {
            // Not device owner (e.g. a dev build) — the silent path is refused outright, so go
            // straight to the visible system uninstaller rather than a call that will quietly fail.
            LaunchVisibleUninstaller(package);
            return;
        }

        try
        {
            var installer = PackageManager!.PackageInstaller;
            var intent = new Intent(UninstallResultAction).SetPackage(PackageName);
            var pending = PendingIntent.GetBroadcast(this, package.GetHashCode(), intent,
                PendingIntentFlags.UpdateCurrent | PendingIntentFlags.Mutable)!;
            installer.Uninstall(package, pending.IntentSender);
            return;
        }
        catch (Java.Lang.Exception e)
        {
            // Silent path unavailable — fall back to Android's own uninstaller UI. Unlike every
            // other PolicyManager failure path, this one used to be swallowed with no trace, so a
            // failure here and a silently-dropped fallback (Intent.ActionUninstallPackage without
            // REQUEST_DELETE_PACKAGES, per ManifestPermissions.cs) looked identical on-device: an
            // uninstall tap that did nothing. Logging which branch actually ran distinguishes them.
            new PolicyAuditStore(this).Record(PolicyEventKind.UninstallFailed,
                $"Silent uninstall of {package} failed ({e.GetType().Name}: {e.Message}); falling back to the visible uninstaller.");
        }

        LaunchVisibleUninstaller(package);
    }

    // The package handed to the system uninstaller, until its activity result answers (one at a time).
    private static string? visibleUninstallPackage;

    // Started for a result, in this task: the uninstaller's answer is what settles the key action and the notice.
    private void LaunchVisibleUninstaller(string package)
    {
        var uri = Android.Net.Uri.Parse("package:" + package);
        visibleUninstallPackage = package;
        try
        {
            StartActivityForResult(
                new Intent(Intent.ActionUninstallPackage, uri).PutExtra(Intent.ExtraReturnResult, true), RequestUninstallCode);
        }
        catch (Android.Content.ActivityNotFoundException)
        {
            try
            {
                StartActivityForResult(
                    new Intent(Intent.ActionDelete, uri).PutExtra(Intent.ExtraReturnResult, true), RequestUninstallCode);
            }
            catch (Android.Content.ActivityNotFoundException)
            {
                // No uninstaller available (unusual); nothing more we can do from the launcher.
                visibleUninstallPackage = null;
                SettleVisibleUninstall(package, VisibleUninstall.Unavailable);
            }
        }
    }

    private void SettleVisibleUninstall(string package, UninstallVerdict verdict)
    {
        if (PendingUninstalls.TryRemove(package, out var action))
        {
            if (verdict.Succeeded)
            {
                action.Succeeded();
            }
            else
            {
                action.Failed(verdict.Reason ?? "refused");
            }
        }
        DogEar.SetNotice(this, root!, UninstallNoticeKey, verdict.ShowsProblem
            ? new DogEar.Notice("Couldn’t uninstall", verdict == VisibleUninstall.Unavailable
                ? "No uninstaller is available on this device."
                : "The system uninstaller didn’t remove it.", PaperTheme.ProblemMark)
            : null);
        ReloadScene();
    }

    private void ShowShelfPicker(string package, string label)
    {
        var catalog = new CategoryStore(this).Load();
        var store = new AppFolderStore(this);
        var actions = catalog.Categories
            .Select(category => (category.Name, (Action)(() => KeyActs.Run(
                TapWatch.Action(FlyleafKeyActions.MoveToShelf, KeyActs.Local), () => { store.SetFolder(package, category.Id); ReloadScene(); }))))
            .ToList();
        actions.Add(("None (loose)", () => KeyActs.Run(
            TapWatch.Action(FlyleafKeyActions.MoveToShelf, KeyActs.Local), () => { store.ClearFolder(package); ReloadScene(); })));
        ShowPaperMenu($"Move {label} to…", actions);
    }

    private void ShowFeaturePicker(string package, string label)
    {
        var store = new HomeFeatureStore(this);
        var home = store.Load();
        var hidden = new HiddenAppsStore(this).Load();
        var actions = home.Packages
            .Select(featured => (art!.Label(featured), (Action)(() => KeyActs.Run(
                TapWatch.Action(FlyleafKeyActions.Feature, KeyActs.Local), () =>
            {
                store.Save(home.Replace(featured, package, hidden));
                ReloadScene();
            }))))
            .ToList();
        ShowPaperMenu($"Feature {label} — replace which book?", actions);
    }

    private void UnshelveWithUndo(string package, string label)
    {
        KeyActs.Run(TapWatch.Action(FlyleafKeyActions.Unshelf, KeyActs.Local), () => SetUnshelved(package, unshelved: true));
        // A folded page-corner (book metaphor), not a toast/bar: tap the dog-ear to put the book back.
        DogEar.Show(this, root!, $"Undo unshelving {label}", onUndo: () => SetUnshelved(package, unshelved: false));
    }

    // Unshelf, then Hardcover suspends it (H12). The undo puts the book back and asks Hardcover to let go, which it
    // does only inside the undo window (H13); later, the suspend is Admin mode's to lift.
    private void UnshelveAndSuspendWithUndo(string package, string label)
    {
        KeyActs.Run(TapWatch.Action(FlyleafKeyActions.SuspendToo, KeyActs.Local), () =>
        {
            SetUnshelved(package, unshelved: true);
            HardcoverLink.Suspend(this, package, undo: false, kept => RunOnUiThread(() =>
            {
                if (!kept)
                {
                    DogEar.SetNotice(this, root!, SuspendNoticeKey,
                        new DogEar.Notice("Hardcover didn’t suspend it.", label + " is off the shelf but can still open.", DogEar.Hues.Problem));
                }
            }));
        });
        DogEar.Show(this, root!, $"Undo unshelving {label}", onUndo: () =>
        {
            SetUnshelved(package, unshelved: false);
            HardcoverLink.Suspend(this, package, undo: true);
        });
    }

    private const string SuspendNoticeKey = "suspend-too";

    // Unshelf takes the book off the shelf. Until Hardcover holds the lockdown it still blocks it as Block did, so
    // the lockdown is unchanged by the rename; after that, the shelf is Flyleaf's and the suspend Hardcover's.
    private void SetUnshelved(string package, bool unshelved)
    {
        var shelf = new UnshelvedStore(this);
        var list = shelf.Load();
        shelf.Save(unshelved ? list.Unshelve(package) : list.PutBack(package));
        if (!PolicyManager.IsDeviceOwner(this))
        {
            ReloadScene();
            return;
        }
        var store = new BlocklistStore(this);
        var categorizer = new AppCategorizer(store.Load());
        if (unshelved)
        {
            categorizer.Block(package);
        }
        else
        {
            categorizer.Unblock(package);
        }
        store.Save(categorizer.Export());
        new PolicyAuditStore(this).Record(
            unshelved ? Codex.Domain.Policy.PolicyEventKind.AppBlocked : Codex.Domain.Policy.PolicyEventKind.AppUnblocked,
            $"{(unshelved ? "Unshelved" : "Put back")} {package}");
        PolicyManager.ApplyCurrentPolicy(this);
        ReloadScene();
    }

    // A Paper action sheet: a Serif title over left-aligned quiet buttons on a rounded paper card.
    private void ShowPaperMenu(string title, IReadOnlyList<(string Label, Action OnClick)> actions)
    {
        var dialog = new Dialog(this);
        dialog.RequestWindowFeature((int)WindowFeatures.NoTitle);

        var column = new LinearLayout(this) { Orientation = Orientation.Vertical };
        var pad = PaperTheme.Dp(this, DesignTokens.Space.X6);
        column.SetPadding(pad, pad, pad, pad);
        column.AddView(PaperUi.Heading(this, title));

        foreach (var action in actions)
        {
            var button = PaperUi.QuietButton(this, action.Label, () =>
            {
                dialog.Dismiss();
                action.OnClick();
            });
            button.Gravity = GravityFlags.CenterVertical | GravityFlags.Start;
            column.AddView(button, new LinearLayout.LayoutParams(
                ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.WrapContent));
        }

        dialog.SetContentView(column);
        dialog.Window?.SetBackgroundDrawable(PaperUi.Fill(this, PaperTheme.Paper, DesignTokens.Shape.RadiusCard));
        dialog.Show();
    }

    private void UpdateSetDefaultLauncherButton()
    {
        if (setDefaultLauncherButton is null)
        {
            return;
        }
        var roleManager = GetSystemService(Context.RoleService) as Android.App.Roles.RoleManager;
        var isDefault = roleManager?.IsRoleHeld(Android.App.Roles.RoleManager.RoleHome) ?? false;
        setDefaultLauncherButton.Visibility = isDefault ? ViewStates.Gone : ViewStates.Visible;
    }

    private void UpdateSetDefaultBrowserButton()
    {
        if (setDefaultBrowserButton is null)
        {
            return;
        }
        var roleManager = GetSystemService(Context.RoleService) as Android.App.Roles.RoleManager;
        var isDefault = roleManager?.IsRoleHeld(Android.App.Roles.RoleManager.RoleBrowser) ?? false;
        setDefaultBrowserButton.Visibility = isDefault ? ViewStates.Gone : ViewStates.Visible;
    }

    private void RequestBrowserRole()
    {
        var roleManager = GetSystemService(Context.RoleService) as Android.App.Roles.RoleManager;
        if (roleManager is null || !roleManager.IsRoleAvailable(Android.App.Roles.RoleManager.RoleBrowser!))
        {
            StartActivity(new Intent(Android.Provider.Settings.ActionManageDefaultAppsSettings));
            return;
        }
        StartActivityForResult(
            roleManager.CreateRequestRoleIntent(Android.App.Roles.RoleManager.RoleBrowser!), RequestBrowserRoleCode);
    }

    protected override void OnActivityResult(int requestCode, Result resultCode, Intent? data)
    {
        base.OnActivityResult(requestCode, resultCode, data);
        if (requestCode == RequestBrowserRoleCode)
        {
            UpdateSetDefaultBrowserButton();
        }
        else if (requestCode == RequestUninstallCode && visibleUninstallPackage is { } package)
        {
            visibleUninstallPackage = null;
            SettleVisibleUninstall(package, VisibleUninstall.Read((int)resultCode));
        }
    }

    // After a reinstall or the cutover's factory reset, refill the GitHub update token from the
    // encrypted Drive vault so the self-update channel keeps working. Runs only when it's missing.
    private void RestoreUpdateTokenFromVault() => Task.Run(async () =>
    {
        try
        {
            var settings = new UpdateSettingsStore(this);
            if (!string.IsNullOrEmpty(settings.GitHubToken))
            {
                return;
            }
            var access = new Codex.Ui.Voice.SecretsVaultAccess(voiceAccount.GetAccessToken, "Flyleaf");
            var result = await access.Service.LoadAsync(CancellationToken.None);
            if (result.Status == SecretsVaultStatus.Loaded)
            {
                Codex.Ui.Voice.SharedDriveFileIds.SeedFrom(result.Vault.DriveFileIds);
                if (!string.IsNullOrEmpty(result.Vault.GitHubUpdateToken))
                {
                    settings.GitHubToken = result.Vault.GitHubUpdateToken;
                }
            }
        }
        catch (Exception e)
        {
            // Best-effort; admin mode always re-enters the token manually.
            // Kept by its shape, never its message (audit 08 §6, §28).
            HeadLog.Quiet(LogSources.Vault, "Update token restore didn’t complete", e);
        }
    });

    // ---- The art the shelf paints through ----

    private sealed class ShelfArt(Context context, Func<IReadOnlyDictionary<string, BookmarkRole>> notifications) : IShelfArt
    {
        private readonly PackageManager packageManager = context.PackageManager!;
        private readonly Android.Content.Res.Resources resources = context.Resources!;
        private readonly Dictionary<string, Drawable?> icons = [];
        private readonly Dictionary<string, string> labels = [];
        private readonly Dictionary<string, Android.Graphics.Bitmap?> covers = [];

        // The WINDOW illustration for a book, keyed by package: the painting that fills the bookplate's
        // illustration window (not the whole cover). Every home book uses the ex-libris bookplate — the
        // app's identity cloth fills the plate, this illustration fills the window — so the six read as one
        // set. Google apps carry our bespoke illustrations; apps without one fall back to the launcher icon.
        private static readonly Dictionary<string, int> CoverResources = new()
        {
            // The heads' full-bleed source paintings (the same art the launcher icons were cropped from),
            // filling the bookplate window. Every featured package needs an entry: without one the book
            // silently falls back to the launcher icon, which looks like a design choice rather than a
            // gap — guarded by FrozenInvariantsTests so the next head cannot ship that way.
            [HomeFeatureSet.CommunicationPackage] = Resource.Drawable.cover_post,
            [HomeFeatureSet.CameraPackage] = Resource.Drawable.cover_plate,
            [HomeFeatureSet.AudioPackage] = Resource.Drawable.cover_score,
            [HomeFeatureSet.MapsPackage] = Resource.Drawable.cover_maps,

            // The owner's other repo apps, which the tray draws cover-out on the same shelf. They
            // are not in HomeFeatureSet, which is why Foreword shipped wearing a circle: the
            // featured-six guard could not see it, and the fallback centres the LAUNCHER icon,
            // which Android masks round. Folio's painting shipped here as cover_folio for a whole
            // phase with no entry, so its book showed the launcher icon (P12, D277). Index's,
            // Folio's and Pulp's covers are window only: the shelf draws the rule, the title band
            // and the brackets around them.
            [PolicyContext.ForewordPackage] = Resource.Drawable.cover_foreword,
            [PolicyContext.IndexPackage] = Resource.Drawable.cover_index,
            [PolicyContext.FolioPackage] = Resource.Drawable.cover_folio,
            [PolicyContext.PulpPackage] = Resource.Drawable.cover_pulp,
            [PolicyContext.ConstitutionPackage] = Resource.Drawable.cover_constitution,
            [HomeFeatureSet.BindingPackage] = Resource.Drawable.cover_binding,
            [HomeFeatureSet.DrivePackage] = Resource.Drawable.cover_drive,
            [HomeFeatureSet.GoogleHomePackage] = Resource.Drawable.cover_googlehome,
        };

        public Android.Graphics.Bitmap? Cover(string packageKey)
        {
            if (!covers.TryGetValue(packageKey, out var cover))
            {
                covers[packageKey] = cover = CoverResources.TryGetValue(packageKey, out var resId)
                    ? Android.Graphics.BitmapFactory.DecodeResource(resources, resId)
                    : null;
            }
            return cover;
        }

        public Drawable? Icon(string packageKey)
        {
            if (!icons.TryGetValue(packageKey, out var icon))
            {
                icons[packageKey] = icon = TryLoad(packageKey);
            }
            return icon;
        }

        public string Label(string packageKey)
        {
            if (!labels.TryGetValue(packageKey, out var label))
            {
                labels[packageKey] = label = TryLabel(packageKey);
            }
            return label;
        }

        public int Cloth(string packageKey) =>
            Android.Graphics.Color.ParseColor(BookClothPalette.ForPackage(packageKey)).ToArgb();

        public bool MarksInvertToInk(string packageKey) =>
            BookClothPalette.MarksInvertToInk(BookClothPalette.ForPackage(packageKey));

        public bool SpineTakesInk(string packageKey) =>
            BookClothPalette.SpineTakesInk(BookClothPalette.ForPackage(packageKey));

        public bool HasNotification(string packageKey) => notifications().ContainsKey(packageKey);

        // Priority, not cloth: DESIGN.md §9's role hues, so an urgent notification reads as
        // urgent regardless of which book's binding it is pinned to. The role was decided by
        // NotificationBookmark.Decide when the broadcast arrived: urgency collapsed to 0/1/2 by
        // TileNotificationListener, unless Constitution's own role extra says otherwise (P13 D91).
        public int NotificationHue(string packageKey) =>
            notifications().TryGetValue(packageKey, out var role)
                ? role switch
                {
                    BookmarkRole.Problem => PaperTheme.ProblemMark.ToArgb(),
                    BookmarkRole.Reference => PaperTheme.ReferenceMark.ToArgb(),
                    BookmarkRole.Resolved => PaperTheme.ResolvedMark.ToArgb(),
                    _ => PaperTheme.ProgressMark.ToArgb(),
                }
                : PaperTheme.ProgressMark.ToArgb();

        public BookmarkRole? NotificationRole(string packageKey) =>
            notifications().TryGetValue(packageKey, out var role) ? role : null;

        private Drawable? TryLoad(string package)
        {
            try { return packageManager.GetApplicationIcon(package); }
            catch (PackageManager.NameNotFoundException) { return null; }
        }

        private string TryLabel(string package)
        {
            try { return packageManager.GetApplicationLabel(packageManager.GetApplicationInfo(package, 0)); }
            catch (PackageManager.NameNotFoundException) { return ShortName(package); }
        }

        private static string ShortName(string package)
        {
            var last = package.Split('.')[^1];
            return last.Length == 0 ? package : char.ToUpperInvariant(last[0]) + last[1..];
        }
    }

    private class TimeTickReceiver(Action onTick) : BroadcastReceiver
    {
        public override void OnReceive(Context? context, Intent? intent) => onTick();
    }

    private class NotificationsChangedReceiver(Action<IReadOnlyDictionary<string, BookmarkRole>> onChanged) : BroadcastReceiver
    {
        public override void OnReceive(Context? context, Intent? intent)
        {
            var packages = intent?.GetStringArrayExtra(TileNotificationListener.ExtraPackages) ?? [];
            var priorities = intent?.GetIntArrayExtra(TileNotificationListener.ExtraPriorities) ?? [];
            var roles = intent?.GetStringArrayExtra(TileNotificationListener.ExtraRoles) ?? [];
            var byPackage = new Dictionary<string, BookmarkRole>();
            for (var i = 0; i < packages.Length; i++)
            {
                // Priorities is parallel to packages (TileNotificationListener.BroadcastActivePackages);
                // a short array here would only mean an old build sent the intent — default to 1
                // (the neutral "default" urgency) rather than throw.
                var urgency = i < priorities.Length ? priorities[i] : 1;
                var role = i < roles.Length ? roles[i] : null;
                byPackage[packages[i]] = NotificationBookmark.Decide(packages[i], urgency, role);
            }
            onChanged(byPackage);
        }
    }
}
