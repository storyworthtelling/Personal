using Storyworthtelling.Diagnostics;
using Android;
using Android.App;
using Android.Content;
using Android.Content.PM;
using Android.OS;
using Android.Views;
using Android.Widget;
using Codex.Domain.Design;
using Codex.Ui;
using Codex.Ui.Voice;
using Storyworthtelling.Voice.Secrets;

namespace Post;

/// <summary>
/// Post's app shell, and only the shell: the frame, the binder gutter, and which area is
/// showing. It holds no mail, contact or call state of its own — each <see cref="PostArea"/>
/// owns what it shows.
///
/// What is left here is the handful of things no area can own: the runtime permissions,
/// the background sync schedule, and the one-time restore of the mail credentials from
/// the encrypted Drive vault after a reset.
///
/// There is deliberately no voiced greeting under the header. The owner's voice gets
/// exactly one seat in Post — the empty Mailbox (<see cref="Codex.Domain.Post.EmptyMailbox"/>) —
/// and a greeting sitting above a list of other people's messages is the voice standing
/// next to content, which §14 rules out.
/// </summary>
[Activity(
    Label = "Post",
    MainLauncher = true,
    Exported = true,
    LaunchMode = Android.Content.PM.LaunchMode.SingleTask,
    Theme = "@style/Theme.FocusPhone.Paper")]
[IntentFilter([Intent.ActionMain], Categories = [Intent.CategoryLauncher])]
public class PostActivity : Activity
{
    // The one extra every external caller — a notification tap, the SMS role's SENDTO
    // handler — uses to open a correspondence without knowing MailboxArea has an
    // open/closed state of its own. SingleTask is what lets that land on the running
    // instance (OnNewIntent) rather than stacking a second copy of the whole shell.
    public const string ExtraOpenContactKey = "openContactKey";

    // Set by a secondary screen's binder tab (via BinderFrame) just before it finishes, naming
    // the area this shell should land on once it resumes. A same-instance hand-off rather than
    // an Intent extra — see ScoreActivity.PendingArea for why an Intent/OnNewIntent path is
    // the wrong tool for this even though PostActivity already uses OnNewIntent for other
    // callers: those screens are ordinary children on THIS Activity's own back stack, so the
    // instance is never recreated and OnNewIntent never runs for them, only OnResume does.
    internal static int? PendingArea;

    // A File/Delete chosen in the email reader, carried out by the Mailbox once it is back in
    // front (which owns the undo window and the delete routing). Cleared when taken.
    internal static (string SourceId, ReaderAction Action)? PendingReaderAction;

    // A picture or clip the viewer is forwarding, waiting for the Rolodex to say who it goes to (Phase 2, release 1).
    // Cleared when it is sent or let go.
    internal static Codex.Domain.Post.PendingForward? PendingForward;

    // One Google sign-in for the whole head, scoped for BOTH jobs it has to do: Drive, for
    // the encrypted secrets vault, and the two Gmail scopes the API path needs. Asking
    // twice would mean two consent screens and two tokens for one account.
    private readonly VoiceGoogleAccount voiceAccount = MailAccess.Account();

    private PostArea[] areas = [];
    private int activeIndex;

    private FrameLayout content = null!;
    private LinearLayout sheet = null!;
    private FrameLayout overlay = null!;
    private FrameLayout bottomBarSlot = null!;
    private BinderTabs binder = null!;
    private LinearLayout headerSlot = null!;

    private PostArea Active => areas[activeIndex];

    protected override void OnCreate(Bundle? savedInstanceState)
    {
        base.OnCreate(savedInstanceState);
        TapWatch.Attach(this);
        PaperTransitions.Apply(this);

        areas =
        [
            new MailboxArea(this),
            new FiledArea(this),
            new RolodexArea(this),
            new SettingsArea(this, voiceAccount),
        ];
        foreach (var area in areas)
        {
            var which = area;
            area.Changed += () => { if (Active == which) RenderContent(); };
        }

        RestoreGmailFromVault();
        SetContentView(BuildLayout());

        RequestRuntimePermissions();

        try
        {
            EmailSyncWorker.Schedule(this);
        }
        catch (Exception e)
        {
            Android.Util.Log.Warn("Post", $"Could not schedule email sync: {e}");
            PostDiagnostics.LogWarning("EmailSync", "Could not schedule email sync", e);
        }

        CrashReporter.ShowPendingCrash(this);
        RenderContent();
        OpenFromIntent(Intent);
    }

    // Brings an already-running instance's correspondence in line with a new launch
    // (SingleTask routes a second tap here instead of a second Activity).
    protected override void OnNewIntent(Intent? intent)
    {
        base.OnNewIntent(intent);
        Intent = intent;
        OpenFromIntent(intent);
    }

    // The landing spot for a notification tap or the SMS role's SENDTO handler — anything
    // outside the app that wants a specific correspondence open rather than just the shell.
    private void OpenFromIntent(Intent? intent)
    {
        var contactKey = intent?.GetStringExtra(ExtraOpenContactKey);
        if (!string.IsNullOrEmpty(contactKey))
        {
            OpenCorrespondence(contactKey);
        }
    }

    /// <summary>
    /// Opens one correspondence inside the Mailbox, switching to that tab first. The single
    /// entry point every external caller uses, so none of them need to know
    /// <see cref="MailboxArea"/> has an open/closed state of its own.
    ///
    /// <paramref name="promptCallNoteForNumber"/> is what distinguishes an ordinary open
    /// (a tap, a notification) from the call-ended dog-ear's own action: when set, the
    /// same note prompt <see cref="MailboxArea.WriteCallNote"/> shows from a long-press is
    /// raised automatically once the correspondence is on screen.
    /// </summary>
    public void OpenCorrespondence(string contactKey, string? promptCallNoteForNumber = null)
    {
        TurnTo(typeof(MailboxArea));
        if (Active is MailboxArea mailbox)
        {
            mailbox.OpenThread(contactKey, promptCallNoteForNumber);
        }
    }

    /// <summary>Turns the binder to an area by type, as Score's now-playing bar does.</summary>
    private void TurnTo(Type areaType)
    {
        var index = Array.FindIndex(areas, area => area.GetType() == areaType);
        if (index < 0 || index == activeIndex)
        {
            return;
        }

        activeIndex = index;
        binder.SetActive(index);
        RenderContent();
    }

    // Post cannot send a text or delete one for real without the SMS role, and the role
    // can be taken away by something Post never sees — a policy pass, an OS update, the
    // cutover's reset. So it is re-read on every launch rather than assumed from the day
    // it was granted, and what comes back goes behind the fold: it is something waiting,
    // not something to interrupt the owner with (§13). Read on every RESUME, not OnCreate:
    // SingleTask means coming back from switching the default to another app reuses this
    // running instance, and a check that only ran on a cold launch never saw the role go.
    // The fold goes on the page overlay, never on `content`, which RenderContent empties.
    private void CheckSmsRole()
    {
        var notice = SmsRoleAccess.CheckOnLaunch(this);
        DogEar.SetNotice(this, overlay, NoticeKeys.SmsRole, notice.Speaks
            ? new DogEar.Notice(
                notice.Headline,
                notice.Detail,
                PaperTheme.CautionMark,
                notice.OffersMessages ? "Open Google Messages" : null,
                notice.OffersMessages ? () => SmsRoleAccess.OpenMessages(this) : null)
            : null);
    }

    // After a reinstall or the cutover's factory reset, refill the mail credentials from the
    // encrypted Drive vault (needs the vault passphrase set + Google signed in). Runs only when
    // nothing is configured locally, and syncs once if the restore completes the setup.
    // Best-effort and off the UI thread.
    private void RestoreGmailFromVault() => Task.Run(async () =>
    {
        try
        {
            // The archive first, and on its own: it used to run only at the end of this restore, so
            // a phone whose mail was typed in by hand never took its filed messages back down
            // (error-handling §2). ArchiveBackup merges both ways and is retried on every sync.
            if (VoiceGoogleAccount.IsSignedIn)
            {
                await new ArchiveBackup(this, voiceAccount.GetAccessToken, "Post").SyncAsync(this);
            }

            var account = new AccountStore(this);
            if (account.IsConfigured)
            {
                return; // already have local credentials — never overwrite them
            }

            var access = new SecretsVaultAccess(voiceAccount.GetAccessToken, "Post");
            var result = await access.Service.LoadAsync(CancellationToken.None);
            if (result.Status != SecretsVaultStatus.Loaded)
            {
                return;
            }

            SharedDriveFileIds.SeedFrom(result.Vault.DriveFileIds);

            var gmail = result.Vault.Gmail;
            if (string.IsNullOrEmpty(account.GmailAddress) && !string.IsNullOrEmpty(gmail.Address))
            {
                account.GmailAddress = gmail.Address;
            }
            if (string.IsNullOrEmpty(account.GmailAppPassword) && !string.IsNullOrEmpty(gmail.AppPassword))
            {
                account.GmailAppPassword = gmail.AppPassword;
            }
            if (string.IsNullOrEmpty(account.GmBridgeSession) && !string.IsNullOrEmpty(gmail.BridgeSession))
            {
                account.GmBridgeSession = gmail.BridgeSession;
            }

            if (account.IsConfigured)
            {
                EmailSyncWorker.RunOnce(this);
            }

        }
        catch (Exception e)
        {
            // Ignore: restore is a convenience; Settings always accepts the credentials manually.
            // Kept by its shape, never its message (audit 08 §6, §28).
            HeadLog.Quiet(LogSources.Vault, "Mail credential restore didn’t complete", e);
        }
    });

    private View BuildLayout()
    {
        var root = new LinearLayout(this) { Orientation = Orientation.Vertical };
        var edge = PaperTheme.Dp(this, DesignTokens.Shape.ScreenEdgeDp);

        // The page, and the binder gutter down its right edge. Everything above the
        // bottom bar lives inside the page; the tabs sit outside it, which is what stops
        // them ever overlapping content (§9's reserved gutter).
        var spread = new LinearLayout(this) { Orientation = Orientation.Horizontal };
        var page = new LinearLayout(this) { Orientation = Orientation.Vertical };

        // The header and the well together, so a desk lies under both, edge to edge, as Folio's does; the bar stays
        // on paper beneath it.
        sheet = new LinearLayout(this) { Orientation = Orientation.Vertical };
        headerSlot = new LinearLayout(this) { Orientation = Orientation.Vertical };
        headerSlot.SetPadding(edge, PaperTheme.Dp(this, DesignTokens.Space.X8), edge, 0);
        sheet.AddView(headerSlot);

        content = new FrameLayout(this);
        content.SetPadding(edge, 0, edge, 0);
        sheet.AddView(content, new LinearLayout.LayoutParams(
            ViewGroup.LayoutParams.MatchParent, 0) { Weight = 1 });
        page.AddView(sheet, new LinearLayout.LayoutParams(
            ViewGroup.LayoutParams.MatchParent, 0) { Weight = 1 });

        // The overlay host wraps the WHOLE page — header included — not just the content
        // frame, and pads itself down by the status-bar/display-cutout inset under enforced
        // edge-to-edge (API 35+). A dog-ear posted against `content` alone sat below the
        // header, which read as "inside the binder tabs" and partly behind the status bar
        // rather than at the very top of the page the way a folded corner should.
        var pageOverlayHost = PaperUi.WrapForTopInset(this, page);
        overlay = pageOverlayHost;
        foreach (var area in areas)
        {
            area.Overlay = pageOverlayHost; // dog-ears and action cards overlay the whole page
        }

        spread.AddView(pageOverlayHost, new LinearLayout.LayoutParams(
            0, ViewGroup.LayoutParams.MatchParent) { Weight = 1 });

        binder = new BinderTabs(this);
        binder.SetAreas(areas.Select(area => area.Tab), activeIndex);
        binder.AreaSelected += TurnTo;
        spread.AddView(binder, new LinearLayout.LayoutParams(
            PaperTheme.Dp(this, BinderTabs.WidthDp), ViewGroup.LayoutParams.MatchParent));

        root.AddView(spread, new LinearLayout.LayoutParams(
            ViewGroup.LayoutParams.MatchParent, 0) { Weight = 1 });

        // A slot rather than a bar: each area supplies its own actions, and an area with
        // none simply leaves it empty.
        bottomBarSlot = new FrameLayout(this);
        // Under the page, not the spread: the strip beside it runs to the foot (owner's ruling, audit W8.3b).
        page.AddView(bottomBarSlot);
        return root;
    }

    /// <summary>The binder tab of <paramref name="areaType"/>, for a motion that flies into it; null before the tabs are built.</summary>
    internal View? TabFor(Type areaType)
    {
        var index = Array.FindIndex(areas, area => area.GetType() == areaType);
        return binder is null || index < 0 || index >= binder.ChildCount ? null : binder.GetChildAt(index);
    }

    /// <summary>
    /// Turns to an area, as a tap on its tab does; the Mailbox's "Write to someone" turns to the Rolodex through here.
    /// </summary>
    internal void TurnTo(int index)
    {
        // Tapping the tab you are already on returns that area to its root, which is
        // why this is not guarded on the index having changed.
        if (index == activeIndex)
        {
            while (Active.GoBack())
            {
            }
        }

        activeIndex = index;
        binder.SetActive(index);
        // Resume() is documented to run on every area "showing or not" precisely so a
        // change made on another tab is not left stale when you switch to it — but it was
        // only ever invoked from whole-Activity OnResume, never from a tab switch within one
        // session. That gap is why un-filing (or filing) something in Filed and switching to
        // Mailbox kept showing the stale in-memory snapshot until the whole Activity was
        // backgrounded and foregrounded again.
        Active.Resume();
        RenderContent();
    }

    // A render asked for while one is running is done once that one ends, never inside it: a nested render put the
    // view being built on the page, and the outer one then added it a second time (log loop, week of 2026-12-20).
    private bool rendering;
    private bool renderAgain;

    private void RenderContent()
    {
        if (rendering)
        {
            renderAgain = true;
            return;
        }

        rendering = true;
        try
        {
            do
            {
                renderAgain = false;
                RenderOnce();
            }
            while (renderAgain);
        }
        finally
        {
            rendering = false;
        }
    }

    private void RenderOnce()
    {
        RefreshHeader();
        // The tab's label, never the title: an open correspondence titles the page with a person, and the
        // tap line is uploaded.
        TapWatch.Screen(Active.Tab.Label);

        sheet.Background = Active.OnTheDesk ? new DeskGround(this) : null;
        content.RemoveAllViews();
        content.AddView(Active.BuildView(), new FrameLayout.LayoutParams(
            ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.MatchParent));

        bottomBarSlot.RemoveAllViews();
        if (Active.BuildBottomBar() is { } bar)
        {
            bottomBarSlot.AddView(bar);
        }
    }

    /// <summary>
    /// Repaints just the in-page header from whatever the active area's Title/Tab say now.
    /// Areas call this when something resolves their title asynchronously after they were
    /// already showing (MailboxArea's open correspondence, once the contact/group name is
    /// known) — cheaper than a full <see cref="RenderContent"/> and harmless to call when a
    /// different area is active, since it only ever reads that area's own current Title.
    /// </summary>
    public void RefreshHeader()
    {
        headerSlot.RemoveAllViews();
        var header = PaperUi.ScreenHeader(this, Active.Title, Active.Tab.Hue);
        if (Active.HeaderLead() is not { } lead)
        {
            headerSlot.AddView(header);
            return;
        }
        var row = new LinearLayout(this) { Orientation = Orientation.Horizontal };
        row.SetGravity(GravityFlags.CenterVertical);
        row.AddView(lead, new LinearLayout.LayoutParams(ViewGroup.LayoutParams.WrapContent, ViewGroup.LayoutParams.WrapContent));
        row.AddView(header, new LinearLayout.LayoutParams(0, ViewGroup.LayoutParams.WrapContent) { Weight = 1 });
        headerSlot.AddView(row);
    }

    protected override void OnResume()
    {
        base.OnResume();
        foreach (var area in areas)
        {
            area.Resume();
        }
        ApplyPendingArea();
        RenderContent();
        ApplyPendingReaderAction();
        CheckSmsRole();
        CheckPendingCallNotes();
        GoogleSignInHealth.ShowNotice(this, overlay);
        // In front is the one time Post takes the Messages session back from another browser.
        GmBridgeClient.Shared(this).TakeOverIfInactive();
    }

    // Consumes a switch requested by a secondary screen's binder tap. Cleared unconditionally
    // so a stale request never fires on some later, unrelated resume. RenderContent() above
    // always runs regardless, so this only needs to move activeIndex/binder before it does.
    private void ApplyPendingReaderAction()
    {
        var pending = PendingReaderAction;
        PendingReaderAction = null;
        if (pending is { } action && areas.OfType<MailboxArea>().FirstOrDefault() is { } mailbox)
        {
            mailbox.ApplyReaderAction(action.SourceId, action.Action);
        }
    }

    private void ApplyPendingArea()
    {
        var pending = PendingArea;
        PendingArea = null;
        if (pending is not { } index || index < 0 || index >= areas.Length || index == activeIndex)
        {
            return;
        }

        activeIndex = index;
        binder.SetActive(index);
    }

    // A call worth a note is never announced while the owner is elsewhere on the phone —
    // CallStateReceiver only ever records that one is waiting (§5-§11: no toast, no
    // notification, no forcing Post to the foreground). This is what actually offers it,
    // the next time the owner opens Post themselves, exactly like the SMS role's own
    // waiting notice below. Checked on every resume rather than only OnCreate, since
    // SingleTask means a second launch reuses this same running instance.
    private void CheckPendingCallNotes()
    {
        // Without READ_PHONE_STATE the platform never tells Post a call ended, so no note is ever offered and nothing
        // else would say why: said once a process, by name, in the weekly log (P14 B7).
        if (CheckSelfPermission(Manifest.Permission.ReadPhoneState) != Permission.Granted)
        {
            HeadLog.Denied("READ_PHONE_STATE");
        }

        var pending = PendingCallNoteStore.Get(this);
        DogEar.SetNotice(this, overlay, NoticeKeys.CallNote, pending is null
            ? null
            : new DogEar.Notice(
                $"Write a note on your call with {pending.DisplayName}?",
                "Post noticed the call just ended. A quick summary is easy to lose track "
                + "of later — or leave it.",
                PaperTheme.PostMark,
                "Write a note",
                () =>
                {
                    PendingCallNoteStore.Clear(this);
                    OpenCorrespondence(pending.ContactKey, pending.Number);
                }));
    }

    protected override void OnPause()
    {
        base.OnPause();
        foreach (var area in areas)
        {
            area.Pause();
        }
    }

    public override void OnBackPressed()
    {
        // The area gets first refusal — only it knows whether it is drilled into
        // something. It raises its own redraw if it used the press.
        if (!Active.GoBack())
        {
            base.OnBackPressed();
        }
    }

    protected override void OnActivityResult(int requestCode, Result resultCode, Intent? data)
    {
        base.OnActivityResult(requestCode, resultCode, data);
        foreach (var area in areas)
        {
            area.OnActivityResult(requestCode, resultCode, data);
        }
    }

    private void RequestRuntimePermissions()
    {
        var wanted = new[]
        {
            Manifest.Permission.ReadContacts,
            // Saving a sender the owner does not know to the Rolodex (Add to the Rolodex).
            Manifest.Permission.WriteContacts,
            Manifest.Permission.PostNotifications,
            // Placing calls from the Rolodex (ActionCall).
            Manifest.Permission.CallPhone,
            // READ_CALL_LOG and READ_SMS are hard-restricted: these requests auto-deny
            // unless the APK was installed whitelisted, but they take effect post-cutover.
            Manifest.Permission.ReadCallLog,
            Manifest.Permission.ReadSms,
            // A plain text when the Messages bridge is down (Flyleaf's policy grants it too).
            Manifest.Permission.SendSms,
            // Reading the day a message proposes, and writing the event once the owner
            // accepts it. Refused, a date is still detected and still offered — it simply
            // says the day was not checked.
            Manifest.Permission.ReadCalendar,
            Manifest.Permission.WriteCalendar,
            // Without this, Android never delivers ACTION_PHONE_STATE_CHANGED to
            // CallStateReceiver at all, so the call-ended note prompt never fires.
            Manifest.Permission.ReadPhoneState,
            // This phone's own number, so a group MMS leaves it out of the members.
            Manifest.Permission.ReadPhoneNumbers,
        };
        var toRequest = wanted
            .Where(permission => CheckSelfPermission(permission) != Permission.Granted)
            .ToArray();
        if (toRequest.Length > 0)
        {
            RequestPermissions(toRequest, 0);
        }
    }

    public override void OnRequestPermissionsResult(
        int requestCode, string[] permissions, Permission[] grantResults)
    {
        base.OnRequestPermissionsResult(requestCode, permissions, grantResults);
        foreach (var area in areas)
        {
            area.OnPermissionsResult();
        }
    }
}
