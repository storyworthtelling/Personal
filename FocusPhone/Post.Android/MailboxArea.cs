using Codex.Domain.Diagnostics;
using Android.App;
using Android.Content;
using Android.OS;
using Android.Views;
using Android.Widget;
using Codex.Domain.Design;
using Codex.Domain.Post;
using Storyworthtelling.Time;
using Codex.Domain.Timeline;
using Codex.Infrastructure.Email;
using Codex.Infrastructure.Storage;
using Codex.Ui;
using Codex.Ui.Voice;
using Storyworthtelling.Materials;

namespace Post;

/// <summary>
/// The Mailbox: everything that has arrived and is not yet dealt with — calls, texts and email merged into one
/// correspondence a person (§D2/D4) — laid on the desk as bundles of stationery, people first and businesses and lists
/// in a quieter pile below (<see cref="MailboxDesk"/>, <see cref="MailboxBundles"/>, the owner's approved mock-up).
/// This is Post's home area, so its tab takes the app's identity hue (§9).
///
/// Its bar is Search and "Write to someone" (to the Rolodex); what you do to a correspondence you do from its long
/// press. Errors do not appear on the page — they fold into the dog-ear and wait to be turned to (§13).
///
/// The Mailbox has a second "screen" folded in alongside the thread list: one open
/// correspondence, opened by <see cref="OpenThread"/> and closed by <see cref="GoBack"/>.
/// This used to be a separate, full-screen <c>ThreadActivity</c> with no binder tab bar of
/// its own, which is exactly what made re-tapping the Mailbox tab to return to the list
/// (see <see cref="PostArea"/>'s remarks) dead code — leaving a correspondence meant
/// leaving the Activity that drew the tabs entirely, not "going back" inside one that
/// <see cref="GoBack"/> could ever answer for. Folding it in here makes the tab bar a true
/// visual constant across the whole app and gives <see cref="GoBack"/> something real to do.
/// </summary>
public sealed partial class MailboxArea(Activity host) : PostArea(host)
{
    // The timeline cache is read a page at a time (newest first) so a large history never
    // has to be pulled into memory at once; more pages load as the owner scrolls. Live
    // call/SMS rows are the small recent tail and come in whole on each reload. Both are
    // MailboxSources', which Dash's listener reads too, so the wrist is shown what this is.
    private const int CachePageSize = MailboxSources.CachePageSize;
    private const int LoadMoreThreshold = 30;

    private ListView? threadList;
    private TextView? emptyView;
    private TextView? statusLine;
    private FilterField? filter;
    private string query = string.Empty;

    // Accumulated inputs, only ever mutated on the UI thread once a background load
    // returns; the merge/title work itself runs off the UI thread.
    private readonly List<TimelineItem> liveItems = [];
    private readonly List<TimelineItem> cachedItems = [];
    // Where the last cache page stopped, so the next is read from the index there (efficiency audit §8).
    private TimelinePosition? cacheAfter;
    private bool cacheExhausted;
    private bool loading;
    private bool syncing;
    // Bumped on every full reload so a superseded background load discards itself.
    private int loadGeneration;

    private IReadOnlyList<ThreadRow> allRows = [];
    private IReadOnlyList<ThreadRow> shownRows = [];

    // What the empty state last said, and how far up any ladder it had climbed. Held for
    // the life of the screen and persisted by the store, so opening an unchanged empty
    // Mailbox again is what steps the line up.
    private readonly EmptyMailboxStore emptyState = new(host);
    private string emptyLine = string.Empty;
    private VoiceGreeting? voice;
    private int lastSeenRowCount = -1;

    // A prepared list row: identity to open, plus the strings the list renders. Titles are
    // resolved off the UI thread (a Contacts query each), so binding and filtering stay cheap.
    // Items rides along too — filing/deleting the whole row needs the thread's own resolved
    // membership, not a re-derived guess from ContactKey, which for a group is "group:<id>"
    // and matches no individual item's own ContactKey at all.
    // Bundle is the row as it lies on the desk (the owner's approved Mailbox, Phase 2 design); IsBusiness puts it in the
    // quieter pile below the people.
    private sealed record ThreadRow(
        string ContactKey, string Title, string Subtitle, bool HasUnread, IReadOnlyList<TimelineItem> Items,
        MailboxBundle? Bundle = null, bool IsBusiness = false);

    // What the list shows, in order, over shownRows: the people's bundles, then the pile's label and its lines.
    private IReadOnlyList<DeskEntry> deskEntries = [];
    private bool searching;

    public override BinderArea Tab =>
        new("Mailbox", TabGlyphs.Mailbox, PaperTheme.PostMark, PaperTheme.PostFill);

    // The correspondence's title while one is open (§7's Serif header, drawn by the shell
    // from Title); the Mailbox's own tab label otherwise.
    public override string Title => openContactKey is not null ? openTitle : base.Title;

    public override bool OnTheDesk => true;

    public override View BuildView() => openContactKey is not null ? BuildThreadView() : BuildThreadListView();

    // An open correspondence's header: the way back to the Mailbox, then their photo or initials (the approved mock-up).
    public override View? HeaderLead()
    {
        if (openContactKey is not { } key)
        {
            return null;
        }
        var lead = new LinearLayout(Host) { Orientation = Orientation.Horizontal };
        lead.SetGravity(GravityFlags.CenterVertical);
        lead.AddView(PaperUi.IconButton(Host, "‹", "Back to the Mailbox", CloseThread));
        var size = PaperTheme.Dp(Host, DesignTokens.Stationery.AvatarDp);
        lead.AddView(MailboxDesk.Avatar(Host, openTitle, openIsGroup ? null : ContactPhotos.Known(key)),
            new LinearLayout.LayoutParams(size, size) { RightMargin = PaperTheme.Dp(Host, DesignTokens.Space.X3) });
        return lead;
    }

    private View BuildThreadListView()
    {
        var column = new LinearLayout(Host) { Orientation = Orientation.Vertical };

        // A find-a-person filter, opened by the bar's Search.
        filter = new FilterField(Host, "Find a person", PaperTheme.PostMark);
        filter.SetQuery(query);
        filter.QueryChanged += text =>
        {
            query = text;
            BindRows();
        };
        column.AddView(filter, new LinearLayout.LayoutParams(
            ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.WrapContent));

        // A quiet status sentence for loading/sync (§8: a sentence, not a spinner).
        // Hidden when idle so it takes no space.
        statusLine = PaperUi.Secondary(Host, string.Empty);
        statusLine.Visibility = ViewStates.Gone;
        column.AddView(statusLine, new LinearLayout.LayoutParams(
            ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.WrapContent));

        // The bundles lie on the desk, which the shell hangs under the whole page (OnTheDesk).
        var frame = new FrameLayout(Host);
        threadList = new ListView(Host);
        PaperUi.StylePaperList(Host, threadList);
        // Bundles lie apart on the wood; there is no rule between them.
        threadList.Divider = null;
        threadList.DividerHeight = 0;
        threadList.SetPadding(0, PaperTheme.Dp(Host, DesignTokens.Space.X2), 0, PaperTheme.Dp(Host, DesignTokens.Space.X4));
        threadList.SetClipToPadding(false);
        threadList.ItemClick += (_, e) =>
        {
            if (RowAt(e.Position) is { } row)
            {
                OpenThread(row.ContactKey);
            }
        };

        // Filing is the Mailbox's one destructive act, and it is undo-first: the
        // correspondence goes at once and the corner folds (§7).
        threadList.ItemLongClick += (_, e) =>
        {
            if (RowAt(e.Position) is { } row)
            {
                ShowRowActions(row, e.View);
            }
        };

        // Pull the next page as the list nears its end (only while more remains).
        threadList.Scroll += (_, e) =>
        {
            if (!loading && !cacheExhausted && e.TotalItemCount > 0
                && e.FirstVisibleItem + e.VisibleItemCount >= e.TotalItemCount - LoadMoreThreshold)
            {
                LoadMore();
            }
        };
        frame.AddView(threadList, new FrameLayout.LayoutParams(
            ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.MatchParent));

        // The empty Mailbox is Post's one voiced seat (EmptyMailbox): its lines are the owner's own, so they are set
        // in the owner's hand, Italianno in ink-blue (DESIGN.md §4, §14), centred where the list would be.
        // It lies on a paper slip over the desk, since nothing is lettered on the wood.
        emptyView = PaperUi.Voice(Host, emptyLine);
        emptyView.Gravity = GravityFlags.Center;
        emptyView.Background = MailboxDesk.Slip(Host);
        var slipX = PaperTheme.Dp(Host, DesignTokens.Space.X6);
        var slipY = PaperTheme.Dp(Host, DesignTokens.Space.X4);
        emptyView.SetPadding(slipX, slipY, slipX, slipY);
        frame.AddView(emptyView, new FrameLayout.LayoutParams(
            ViewGroup.LayoutParams.WrapContent, ViewGroup.LayoutParams.WrapContent, GravityFlags.Center)
        {
            LeftMargin = slipX,
            RightMargin = slipX,
        });
        threadList.EmptyView = emptyView;

        column.AddView(frame, new LinearLayout.LayoutParams(
            ViewGroup.LayoutParams.MatchParent, 0) { Weight = 1 });

        BindRows();
        return column;
    }

    public override void Resume()
    {
        // The cache paints first so the Mailbox is never blank while the network is
        // consulted, then the sync brings it up to date behind that. Refresh on every open
        // plus the 30-minute worker; no last-synced line, and no Sync button.
        ReloadThreads();
        SyncInBackground();
        CheckPendingMmsSendFailure();
        CheckLostCarReply();
        CheckStuckFilings();
        CheckJunkReachesTheTrash();
        CheckNewslettersReachForeword();
        CheckStatementsReachIndex();
        CheckUnsubscribesLand();
        CheckTextAlertsReach();
        ShowFoundAsks();
    }

    // Newsletters Foreword keeps refusing wait in the Mailbox; once that has gone on a day it is said here.
    private void CheckNewslettersReachForeword()
    {
        var notice = NewsletterHandoff.Notice(NewsletterHandStore.FailingSince(Host), DateTimeOffset.UtcNow);
        DogEar.SetNotice(Host, Overlay, NoticeKeys.Newsletters, notice is { } said
            ? new DogEar.Notice(said.Title, said.Detail, PaperTheme.ProblemMark)
            : null);
    }

    // Bills Index keeps not placing wait in the Mailbox; once that has gone on a day it is said here, with how to fix it.
    private void CheckStatementsReachIndex()
    {
        var notice = IndexHandoff.Notice(IndexHandStore.FailingSince(Host), DateTimeOffset.UtcNow);
        DogEar.SetNotice(Host, Overlay, NoticeKeys.Statements, notice is { } said
            ? new DogEar.Notice(said.Title, said.Detail, PaperTheme.ProblemMark)
            : null);
    }

    // An unsubscribe the sender never took is let go after a week; it is said here for a week after.
    private void CheckUnsubscribesLand()
    {
        var notice = Unsubscribes.Notice(UnsubscribeBook.Load(Host).GaveUpAt, DateTimeOffset.UtcNow);
        DogEar.SetNotice(Host, Overlay, NoticeKeys.Unsubscribes, notice is { } said
            ? new DogEar.Notice(said.Title, said.Detail, PaperTheme.ProblemMark)
            : null);
    }

    // Junk that will not reach the trash is kept out of the Mailbox and tried again on every
    // sync; once it has failed for a day it is said here rather than left to pile up unseen.
    private void CheckJunkReachesTheTrash()
    {
        var notice = JunkMail.Notice(JunkTrashStore.FailingSince(Host), DateTimeOffset.UtcNow);
        DogEar.SetNotice(Host, Overlay, NoticeKeys.Junk, notice is { } said
            ? new DogEar.Notice(said.Title, said.Detail, PaperTheme.ProblemMark)
            : null);
    }

    // Post buzzes for a text from Messages' notification as well as the bridge, and the listener that
    // reads it is granted by hand (a factory reset takes it away). Without it nothing says a text
    // came while the bridge was down, so the gap is said here, where texts are read.
    private static bool saidNoListener;

    private void CheckTextAlertsReach()
    {
        bool granted;
        try
        {
            granted = AndroidX.Core.App.NotificationManagerCompat.GetEnabledListenerPackages(Host)
                .Contains(Host.PackageName ?? string.Empty);
        }
        catch (Exception e)
        {
            PostDiagnostics.LogWarning("Notifications", "Could not read whether Post may read notifications", e);
            return;
        }
        if (!granted && !saidNoListener)
        {
            saidNoListener = true;
            PostDiagnostics.LogWarning("Notifications", "Post may not read notifications, so texts can arrive without a buzz");
        }
        DogEar.SetNotice(Host, Overlay, NoticeKeys.TextAlerts, granted
            ? null
            : new DogEar.Notice(
                "Some texts won’t buzz.",
                "Post can’t read Google Messages’ notifications, so a text that comes while the bridge is down "
                + "arrives without a buzz on the phone or the watch. Turn on Post’s notification access.",
                PaperTheme.ProblemMark,
                "Turn it on →",
                () => Host.StartActivity(new Intent(Android.Provider.Settings.ActionNotificationListenerSettings))));
    }

    // A filing whose delete Gmail keeps refusing (Tombstones.Fold, orphan audit §21). The sync retries it
    // every time and the message stays filed; the fold is how the owner learns the server disagrees.
    // Read off the UI thread, since it opens the timeline database.
    private void CheckStuckFilings()
    {
        Task.Run(() =>
        {
            FilingFold? fold;
            try
            {
                using var database = TimelineDatabase.Open(Host);
                fold = database.Filing.LoadTombstones().Fold();
            }
            catch (Exception e)
            {
                PostDiagnostics.LogWarning("Filing", "Could not read the owed deletes for the fold", e);
                return;
            }

            Host.RunOnUiThread(() => DogEar.SetNotice(Host, Overlay, NoticeKeys.Filing, fold is null
                ? null
                : new DogEar.Notice(fold.Title, fold.Detail, PaperTheme.ProblemMark)));
        });
    }

    public override void OnPermissionsResult() => ReloadThreads();

    // A group MMS send fails asynchronously, well after the compose dialog and the tap that
    // dismissed it are both gone — MmsSendReceiver is what actually finds out, and has no
    // screen of its own to say so from. This is the same "wait behind the fold for the next
    // time the owner opens Post" pattern the SMS role's own notice and the call-note prompt
    // already use for exactly that shape of problem.
    private void CheckPendingMmsSendFailure()
    {
        if (!PendingMmsSendFailureStore.TakeFailed(Host))
        {
            return;
        }
        DogEar.SetNotice(Host, Overlay, NoticeKeys.MmsSend, new DogEar.Notice(
            "A group text didn’t go out.",
            "Open the conversation and send it again.",
            PaperTheme.ProblemMark));
    }

    // A reply spoken in the car that didn't go waits here with its words, once, like the group text above.
    private void CheckLostCarReply()
    {
        if (CarNotices.TakeLost(Host) is not { } lost)
        {
            return;
        }
        var (title, detail) = Codex.Domain.Car.CarReplies.Notice(lost);
        DogEar.SetNotice(Host, Overlay, NoticeKeys.CarReply, new DogEar.Notice(title, detail, PaperTheme.ProblemMark));
    }

    public override bool GoBack()
    {
        if (openContactKey is null)
        {
            return false;
        }

        // Choosing is a mode, not a level: back leaves the mode and keeps the
        // correspondence open, exactly as it does for Plate's Darkroom cull.
        if (openSelection.IsActive)
        {
            EndOpenSelection();
            return true;
        }

        CloseThread();
        return true;
    }

    /// <summary>
    /// The area's own actions, offered while the shell's pinned bottom bar would
    /// otherwise sit empty: only while a Choose selection inside the open
    /// correspondence is active. The Mailbox list itself has none — its acts are
    /// per-row — and neither does an open correspondence outside Choose mode, whose
    /// channel actions (Call/Text/Email) are drawn in-page instead.
    /// </summary>
    // A letter to anyone opens the letter itself (board 11); a text still starts from the Rolodex's people.
    private void ChooseWriting() =>
        ActionCard.Show(Host, Overlay, "Write to someone", null,
            new CardAction("A letter", () => EmailComposeDialog.ShowLetter(Host, [], null, null), Lead: true),
            new CardAction("A text", () => (Host as PostActivity)?.TurnTo(PostShellAreas.Rolodex)));

    public override View? BuildBottomBar()
    {
        if (openContactKey is null)
        {
            // The desk's bar (the approved mock-up): find someone, or start a new correspondence from the Rolodex.
            return PaperUi.BottomBar(Host,
                PaperUi.SecondaryButton(Host, "Search", OpenSearch),
                PaperUi.PrimaryButton(Host, "Write to someone", ChooseWriting));
        }

        if (!openSelection.IsActive)
        {
            // Every way the owner has to reach them (owner's ruling, the approved mock-up); filing or deleting the whole
            // correspondence is on a piece's long press.
            return ReachBar();
        }

        return PaperUi.BottomBar(Host,
            PaperUi.QuietButton(Host, "Cancel", EndOpenSelection),
            PaperUi.SecondaryButton(Host,
                openSelection.Count == 0 ? "File" : $"File {openSelection.Count}", FileSelected),
            PaperUi.SecondaryButton(Host,
                openSelection.Count == 0 ? "Delete" : $"Delete {openSelection.Count}", DeleteSelected));
    }

    // Full reload: re-read the live call/SMS tail and the first cache page, then rebuild
    // the list. All I/O and merging happen off the UI thread so the screen never blocks;
    // only the final bind touches views.
    private void ReloadThreads()
    {
        var generation = ++loadGeneration;
        loading = true;
        SetStatus("Loading…");
        var titleSeed = allRows.ToDictionary(row => row.ContactKey, row => row.Title);

        Task.Run(() =>
        {
            var live = MailboxSources.LiveTail(Host);
            var (page, rows) = ReadPageAndBuild(live, [], null, titleSeed);
            // A text notification is only worth showing while its thread is still on the desk.
            SmsNotifications.ReconcileWithMailbox(Host, MailboxKeys(rows));
            Host.RunOnUiThread(() =>
            {
                if (generation != loadGeneration)
                {
                    return; // A newer reload has taken over.
                }
                liveItems.Clear();
                liveItems.AddRange(live);
                cachedItems.Clear();
                cachedItems.AddRange(page);
                cacheAfter = page.Count > 0 ? TimelinePosition.Of(page[^1]) : null;
                cacheExhausted = page.Count < CachePageSize;
                allRows = rows;
                loading = false;
                RefreshEmptyLine(rows.Count);
                BindRows();
                ClearStatus();
            });
        });
    }

    // Appends the next cache page to what is already shown. Kept in the same generation as
    // the reload it extends, so a concurrent reload discards it.
    private void LoadMore()
    {
        if (loading || cacheExhausted)
        {
            return;
        }
        loading = true;
        var generation = loadGeneration;
        var live = liveItems.ToList();
        var prior = cachedItems.ToList();
        var after = cacheAfter;
        var titleSeed = allRows.ToDictionary(row => row.ContactKey, row => row.Title);

        Task.Run(() =>
        {
            var (page, rows) = ReadPageAndBuild(live, prior, after, titleSeed);
            Host.RunOnUiThread(() =>
            {
                if (generation != loadGeneration)
                {
                    return;
                }
                cachedItems.AddRange(page);
                cacheAfter = page.Count > 0 ? TimelinePosition.Of(page[^1]) : cacheAfter;
                cacheExhausted = page.Count < CachePageSize;
                allRows = rows;
                loading = false;
                BindRows();
            });
        });
    }

    // Reads one cache page at the given offset and merges it with the live tail and the
    // pages already loaded into an ordered set of list rows. Runs on a background thread.
    //
    // Junk is left out of the merge (MailboxSections.WithoutJunk): marketing mail goes to the
    // source's trash on the sort pass and is never a row here (Phase 2, release 1).
    private (List<TimelineItem> Page, List<ThreadRow> Rows) ReadPageAndBuild(
        List<TimelineItem> live, List<TimelineItem> priorCache, TimelinePosition? after,
        Dictionary<string, string> titleSeed)
    {
        var page = new List<TimelineItem>();
        IReadOnlyList<ContactThread> merged;
        try
        {
            using var database = TimelineDatabase.Open(Host);
            page.AddRange(database.Cache.LoadPage(after, CachePageSize));

            var all = new List<TimelineItem>(live.Count + priorCache.Count + page.Count);
            all.AddRange(live);
            all.AddRange(priorCache);
            all.AddRange(page);
            // A one-time access code is gone ten minutes after it came, even before its delete lands (owner's ruling).
            var now = DateTimeOffset.UtcNow;
            all.RemoveAll(item => AccessCodes.IsSpent(item, now));

            // Drop items the owner deleted (permanently, or still inside a bulk delete's
            // undo window via the shared delete buffer), merge by resolved person identity,
            // then split off marketing mail into its own bucket, then stamp unread from the
            // per-thread read record.
            // MailboxView is the one place this is built, so Post's relay shows the watch the same correspondences.
            var spam = SpamStore.Load(Host);
            var resolver = ContactAssociations.BuildResolver(Host, database.IdentityLinks);
            var readState = new ReadState(database.ReadState.LoadAll());
            // A letter to a whole text group lies in that group's correspondence (board 12).
            var view = MailboxView.Build(GroupLetterThreading.Apply(Host, all, resolver), database.Hidden.LoadHidden(), spam, deleteBuffer, resolver, readState);
            merged = view.Waiting;
        }
        catch (Exception e)
        {
            // The timeline cache is a convenience over the live call log; never let a
            // database problem take the screen down — fall back to a plain merge.
            Android.Util.Log.Warn("Post", $"Timeline stores unavailable: {e}");
            PostDiagnostics.LogWarning("Timeline", "Timeline stores unavailable; using plain merge", e);
            merged = new TimelineMerger().Merge(MailboxSections.WithoutJunk(
                deleteBuffer.Filter(SpamStore.Load(Host).Filter(live.Concat(priorCache).Concat(page)))));
        }

        var groupNames = GroupNameStore.Load(Host);
        // People first, businesses and lists below, each in the triage order (the approved mock-up).
        var piles = MailboxBundles.PeopleFirst(InboxOrdering.UnreadFirstThenRecent(merged));
        var rows = piles.People.Select(thread => BuildRow(thread, titleSeed, groupNames, business: false))
            .Concat(piles.Businesses.Select(thread => BuildRow(thread, titleSeed, groupNames, business: true)))
            .ToList();
        return (page, rows);
    }

    // Every key a text notification could have been posted under for a thread on the desk: the row's own
    // (resolved) key and, for each item, its raw contact key and its group key. Erring wide only keeps a
    // notification that should go, never drops one that should stay.
    private static HashSet<string> MailboxKeys(IEnumerable<ThreadRow> rows)
    {
        var keys = new HashSet<string>(StringComparer.Ordinal);
        foreach (var row in rows)
        {
            keys.Add(row.ContactKey);
            foreach (var item in row.Items)
            {
                keys.Add(item.ContactKey);
                if (item.GroupId is { } groupId)
                {
                    keys.Add(TimelineMerger.GroupThreadKey(groupId));
                }
            }
        }
        return keys;
    }

    private ThreadRow BuildRow(ContactThread thread, Dictionary<string, string> titleSeed, GroupNames groupNames, bool business)
    {
        // A group's title is worked out fresh rather than taken from the seed, which exists
        // to spare contact lookups and would otherwise hold the old title after a rename.
        if (thread.IsGroup)
        {
            titleSeed.Remove(thread.ContactKey);
        }
        if (!titleSeed.TryGetValue(thread.ContactKey, out var title))
        {
            title = ThreadTitle(thread, groupNames);
            titleSeed[thread.ContactKey] = title;
        }
        var latest = thread.Items[^1];
        var subtitle =
            $"{RelativeTime.Format(latest.TimestampUtc.LocalDateTime, DateTime.Now)} · {TimelineItemFormatter.Describe(latest)}";
        var bundle = MailboxBundles.For(thread, key => ContactNameResolver.DisplayName(Host, key));
        if (!thread.IsGroup && !business)
        {
            ContactPhotos.Read(Host, thread.ContactKey);
        }
        return new ThreadRow(thread.ContactKey, title, subtitle, thread.HasUnread, thread.Items, bundle, business);
    }

    private string ThreadTitle(ContactThread thread, GroupNames groupNames) =>
        ThreadTitles.ForRow(thread, groupNames, key => ContactNameResolver.DisplayName(Host, key));

    private void BindRows()
    {
        if (threadList is null)
        {
            return;
        }
        var trimmed = query.Trim();
        shownRows = trimmed.Length == 0
            ? allRows
            : allRows.Where(row =>
                row.Title.Contains(trimmed, StringComparison.OrdinalIgnoreCase)).ToList();

        var entries = new List<DeskEntry>(shownRows.Count + 1);
        var pileStarted = false;
        for (var index = 0; index < shownRows.Count; index++)
        {
            if (shownRows[index].IsBusiness && !pileStarted)
            {
                entries.Add(new DeskEntry(DeskEntryKind.PileLabel, -1));
                pileStarted = true;
            }
            entries.Add(new DeskEntry(shownRows[index].IsBusiness ? DeskEntryKind.Business : DeskEntryKind.Bundle, index));
        }
        deskEntries = entries;
        var rows = shownRows;
        threadList.Adapter = new BundleAdapter(entries, (index, _, kind) => kind switch
        {
            DeskEntryKind.PileLabel => MailboxDesk.PileLabel(Host),
            DeskEntryKind.Business => MailboxDesk.BusinessLine(Host, rows[index].Bundle!, rows[index].Title, MailboxDesk.When(rows[index].Bundle!.Newest)),
            _ => MailboxDesk.Bundle(Host, rows[index].Bundle!, rows[index].Title, ContactPhotos.Known(rows[index].ContactKey),
                MailboxDesk.When(rows[index].Bundle!.Newest)),
        });

        if (filter is not null)
        {
            // Search opens the find-a-person field; it stays while it holds words.
            filter.Visibility = searching || trimmed.Length > 0 ? ViewStates.Visible : ViewStates.Gone;
        }
    }

    // The row a list position shows, or null for the pile's label or a stale position.
    private ThreadRow? RowAt(int position) =>
        position >= 0 && position < deskEntries.Count && deskEntries[position].Row is var row and >= 0 && row < shownRows.Count
            ? shownRows[row]
            : null;

    private void OpenSearch()
    {
        searching = true;
        if (filter is not null)
        {
            filter.Visibility = ViewStates.Visible;
            filter.Focus();
        }
    }

    // The empty Mailbox is the one place the owner's voice speaks in Post. The line is
    // redrawn only when the Mailbox is EMPTY, and the pool is told whether anything
    // arrived since the last look — that is what decides whether a ladder climbs or
    // starts over.
    private void RefreshEmptyLine(int rowCount)
    {
        if (rowCount > 0)
        {
            lastSeenRowCount = rowCount;
            return;
        }

        var mailArrived = lastSeenRowCount > 0;
        lastSeenRowCount = 0;
        emptyLine = emptyState.Draw(mailArrived);
        if (emptyView is not null)
        {
            emptyView.Text = emptyLine;
        }
        _ = VoiceEmptyLine(emptyLine);
    }

    // The drawn line shows at once; the owner's voice then says it their way (audit W10.2), replacing it only
    // if the Mailbox is still showing that same line. With no profile, key or sign-in the drawn line stays.
    private async Task VoiceEmptyLine(string drawn)
    {
        if (EmptyMailbox.Ask(drawn) is not { } ask || !VoiceGoogleAccount.IsSignedIn)
        {
            return;
        }

        try
        {
            voice ??= new VoiceGreeting(
                MailAccess.Account().GetAccessToken, "Post", Path.Combine(Host.FilesDir!.AbsolutePath, "voice-seats.json"));
            var line = await voice.ComposeAsync(ask, CancellationToken.None);
            if (line.Length == 0)
            {
                return;
            }

            Host.RunOnUiThread(() =>
            {
                if (emptyLine != drawn)
                {
                    return;
                }
                emptyLine = line;
                if (emptyView is not null)
                {
                    emptyView.Text = line;
                }
            });
        }
        catch (Exception ex)
        {
            HeadLog.Quiet("Voice", "Empty Mailbox line not voiced", ex);
        }
    }

    private void ShowRowActions(ThreadRow row, View? bundleView = null)
    {
        var actions = new List<CardAction>();

        // Someone the owner does not know is the only case that asks what to do with them:
        // save them, or judge them spam. Someone in the book is simply filed or deleted.
        var book = UnknownSenderBook(row);
        if (book is not null)
        {
            actions.Add(new CardAction("Add to the Rolodex", () => ChooseRolodexEntry(row, book), Lead: true));
        }
        else
        {
            actions.Add(new CardAction("File this correspondence", () => FileCorrespondence(row, bundleView), Lead: true));
        }

        if (book is not null)
        {
            actions.Add(new CardAction(
                "Mark as spam", () => MarkSpam(row),
                Detail: "Deletes it, and anything worded like it from this sender."));
        }
        if (row.Items.Any(item => item.IsGroup))
        {
            actions.Add(new CardAction("Name this group", () => AskGroupName(row.ContactKey, row.Title)));
        }
        var senders = JunkMail.SendersOf(row.Items);
        if (senders.Count > 0)
        {
            actions.Add(new CardAction(
                "Marketing", () => MarkMarketing(row, senders),
                Detail: "Deletes it, and this sender’s mail from now on."));
        }
        var ways = UnsubscribeRoute.For(row.Items);
        if (ways.Count > 0)
        {
            actions.Add(new CardAction(
                "Unsubscribe", () => Unsubscribe(row, ways),
                Detail: "Asks the sender to stop, and deletes their mail, past and to come."));
        }
        actions.Add(new CardAction("Delete this correspondence", () => DeleteCorrespondence(row, bundleView)));

        ActionCard.Show(Host, Overlay, row.Title, row.Subtitle, [.. actions]);
    }

    // The address book as it stands, when this correspondence is from someone not in it.
    // Null means "do not offer the choice": the sender is known, it is a group (which has no
    // single sender to save), or the book cannot be read, since then Post cannot tell and
    // should not offer to act on a person it may already know.
    private IReadOnlyList<ContactPicker.Person>? UnknownSenderBook(ThreadRow row)
    {
        if (row.Items.Any(item => item.IsGroup))
        {
            return null;
        }

        IReadOnlyList<ContactPicker.Person> people;
        try
        {
            people = ContactPicker.People(Host);
        }
        catch (Java.Lang.SecurityException)
        {
            return null;
        }

        var bookAddresses = people.SelectMany(person => person.Phones.Concat(person.Emails)).ToList();
        return RolodexMembership.IsKnown(bookAddresses, row.Items.Select(item => item.ContactKey))
            ? null
            : people;
    }

    // Two ways to keep someone: a new contact, named here, or added to one already in the
    // book. The sender is the correspondence's own key — the one number or address every
    // item in it came from.
    private void ChooseRolodexEntry(ThreadRow row, IReadOnlyList<ContactPicker.Person> book)
    {
        ActionCard.Show(Host, Overlay, row.Title, "Keep this sender in the Rolodex?",
            new CardAction(
                "A new contact", () => AskNewContactName(row), Lead: true,
                Detail: "Save them under a name you enter."),
            new CardAction(
                "An existing contact", () => PickExistingContact(row, book),
                Detail: "Add them to someone already in the Rolodex."));
    }

    // A group's own name, in place of its member list. The field starts with the owner's
    // name when there is one; saving it empty takes the name away again, back to whatever
    // Google Messages calls the group, else its members.
    private void AskGroupName(string groupKey, string currentTitle)
    {
        ActionCard.AskText(Host, Overlay, "Name this group", currentTitle, "Group name",
            GroupNameStore.Load(Host).OwnersNameFor(groupKey), "Save", text =>
            {
                GroupNameStore.Name(Host, groupKey, text);
                if (openGroupKey == groupKey)
                {
                    LoadOpenThread();
                }
                ReloadThreads();
                return null;
            });
    }

    private void AskNewContactName(ThreadRow row)
    {
        ActionCard.AskText(Host, Overlay, "New contact", row.Title, "Their name", null, "Save", text =>
        {
            var name = text.Trim();
            if (name.Length == 0)
            {
                return "A contact needs a name.";
            }

            try
            {
                ContactPicker.CreateContact(Host, name, row.ContactKey);
            }
            catch (Exception e)
            {
                RolodexWriteFailed(e, $"Couldn’t save {name} to the Rolodex.");
                return null;
            }
            ReloadThreads();
            return null;
        });
    }

    private void PickExistingContact(ThreadRow row, IReadOnlyList<ContactPicker.Person> book)
    {
        // Only real contacts can take an address; a typed-in entry (Id 0) has no contact behind it.
        var contacts = book.Where(person => person.Id != 0).ToList();
        if (contacts.Count == 0)
        {
            RolodexWriteFailed(null, "There is no contact to add them to yet. Save them as a new contact instead.");
            return;
        }

        ActionCard.Show(Host, Overlay, "Add to whom?", row.Title,
            [.. contacts.Select(chosen => new CardAction(chosen.Name, () =>
            {
                try
                {
                    ContactPicker.AddAddress(Host, chosen.Id, row.ContactKey);
                }
                catch (Exception e)
                {
                    RolodexWriteFailed(e, $"Couldn’t add them to {chosen.Name}.");
                    return;
                }
                ReloadThreads();
            }, Personal: true))]);
    }

    // A failed save is not a confirmation the owner needs to dismiss: it folds into the
    // corner and waits, and Diagnostics keeps the detail. The contact provider's exception
    // text is never put on the page.
    private void RolodexWriteFailed(Exception? cause, string reason)
    {
        var detail = cause switch
        {
            null => string.Empty,
            Java.Lang.SecurityException => " Post doesn’t have permission to write contacts yet.",
            _ => " Diagnostics has the details.",
        };
        if (cause is not null)
        {
            PostDiagnostics.LogWarning("Rolodex", reason, cause);
        }
        DogEar.SetNotice(Host, Overlay, NoticeKeys.Rolodex, new DogEar.Notice(
            "The Rolodex didn’t change.",
            reason + detail,
            PaperTheme.ProblemMark));
    }

    // Spam is judged, not asked about: the owner has already decided by choosing it. It is
    // undo-first like every destructive act here — the correspondence goes out of sight at
    // once, the judgement is recorded at once (so the sender stays hidden if the window is
    // left to close), and undo takes the judgement back along with the correspondence.
    private void MarkSpam(ThreadRow row)
    {
        var spam = SpamStore.Load(Host);
        spam.Mark(row.Items);
        SpamStore.Save(Host, spam);

        ScheduleBulkDelete(row.Items, $"Marked {row.Title} as spam.",
            () =>
            {
                var withdrawn = SpamStore.Load(Host);
                withdrawn.Unmark(row.Items);
                SpamStore.Save(Host, withdrawn);
            },
            ReloadThreads);
    }

    // Marketing is the owner's correction, as permanent as promoting a sender: the senders are
    // taught at once, so the next sort pass trashes their mail without asking Claude, and the
    // correspondence goes undo-first. Undo takes the teaching back with it (Phase 2, release 1).
    private void MarkMarketing(ThreadRow row, IReadOnlyList<string> senders)
    {
        SenderPromotionStore.Change(Host, corrections =>
        {
            foreach (var sender in senders)
            {
                corrections.MarkMarketing(sender);
            }
        });
        PostDiagnostics.LogInfo("Mail", $"MAIL MARKETING the owner marked senders: {senders.Count}"); // not copy: a log line

        ScheduleBulkDelete(row.Items, $"Marked {row.Title} as marketing.",
            () => SenderPromotionStore.Change(Host, corrections =>
            {
                foreach (var sender in senders)
                {
                    corrections.Unmark(sender);
                }
            }),
            ReloadThreads);
    }

    // One tap off a list (Phase 2, release 1): the sender is marked as marketing, so their mail goes straight to the
    // trash from now on, and their past mail is deleted, undo-first. The request to the sender can't be taken back,
    // so it is owed rather than sent, held for the undo window and asked on the next sync (MailIntelligence).
    private void Unsubscribe(ThreadRow row, IReadOnlyList<(string Sender, string Route)> ways)
    {
        var now = DateTimeOffset.UtcNow;
        var notBefore = now + DogEar.UndoWindow(Host);
        SenderPromotionStore.Change(Host, corrections =>
        {
            foreach (var (sender, _) in ways)
            {
                corrections.MarkMarketing(sender);
            }
        });
        UnsubscribeBook.Change(Host, book =>
        {
            foreach (var (sender, route) in ways)
            {
                book.Owe(sender, route, now, notBefore);
            }
        });
        PostDiagnostics.LogInfo("Mail", $"MAIL UNSUBSCRIBE the owner asked for senders: {ways.Count}"); // not copy: a log line

        ScheduleBulkDelete(row.Items, $"Unsubscribed from {row.Title}.",
            () =>
            {
                SenderPromotionStore.Change(Host, corrections =>
                {
                    foreach (var (sender, _) in ways)
                    {
                        corrections.Unmark(sender);
                    }
                });
                UnsubscribeBook.Change(Host, book =>
                {
                    foreach (var (sender, _) in ways)
                    {
                        book.Withdraw(sender);
                    }
                });
            },
            ReloadThreads);
    }

    // A correspondence is filed whole: every item in it goes to the archive and every
    // source delete is owed. The owner deals with a PERSON on this screen, not with one
    // message, which is why the Mailbox's unit is the thread and the correspondence
    // screen's is the message.
    //
    // A bundle filed from the desk folds into a paper airplane and flies into the Filed tab, and its undo flies it
    // back (the owner's approved mock-up, PaperFlight); filed from anywhere else, or with animations off, it simply
    // goes.
    private void FileCorrespondence(ThreadRow row, View? bundleView = null) =>
        KeyActs.Run(TapWatch.Action(PostKeyActions.File, KeyActs.Local), () => FileCorrespondenceNow(row, bundleView));

    private void FileCorrespondenceNow(ThreadRow row, View? bundleView)
    {
        var now = DateTimeOffset.UtcNow;
        var filed = row.Items;
        if (filed.Count == 0)
        {
            return;
        }

        // The duplicate copies the merge was hiding behind these (an RCS notification copy, a
        // one-to-one fallback SMS) must go with them, or they surface as the thread once the
        // provider copy is hidden.
        var twins = NearDuplicateCollapser.Twins(liveItems.Concat(cachedItems).ToList(), filed);

        var flight = bundleView is null
            ? null
            : PaperFlight.Capture(Host, bundleView, (Host as PostActivity)?.TabFor(typeof(FiledArea)), FiledCards.Stamp(now, now, TimeZoneInfo.Local));

        foreach (var item in filed)
        {
            Filing.File(Host, item, now);
        }
        Filing.HideTwins(Host, twins);

        ReloadThreads();
        flight?.File();
        if (flight is not null)
        {
            // The pictures are kept only while the filing can still be taken back.
            Host.Window?.DecorView?.PostDelayed(flight.Release, (long)DogEar.UndoWindow(Host).TotalMilliseconds + DesignTokens.Motion.InkMs);
        }
        DogEar.Show(Host, Overlay, $"Filed {row.Title}.", onUndo: () =>
        {
            Filing.Unfile(Host, [.. filed.Select(item => item.SourceId)]);
            if (flight is null)
            {
                ReloadThreads();
            }
            else
            {
                flight.Undo(ReloadThreads);
            }
        });

        // Filing owes a delete at the source. Carry it out as soon as the undo window
        // closes rather than leaving it for the next screen-open: mail that stays in the
        // inbox after being filed is what makes filing look like it does not work.
        Syncs.After(Host, PostAction.Filed);
    }

    // Deleting a correspondence whole is permanent — unlike filing, nothing is kept: no
    // ghost, no archive entry. It reuses the same per-kind delete-at-source routing as a
    // single-item delete (see ScheduleBulkDelete/CommitDelete), just over every item the
    // correspondence has, batched into one fold rather than one per item.
    // A bundle deleted from the desk is lifted off the page, with no plane.
    private void DeleteCorrespondence(ThreadRow row, View? bundleView = null)
    {
        if (row.Items.Count == 0)
        {
            return;
        }

        if (bundleView is not null)
        {
            PaperFlight.Lift(Host, bundleView);
        }

        ScheduleBulkDelete(row.Items, $"Deleted {row.Title}.", null, ReloadThreads);
    }

    // Brings the cache up to date with the mail account. Success is the refreshed list —
    // no toast, no banner, no "last synced" line. A failure folds into the corner and
    // waits, rather than putting machine text on the page (§13).
    private void SyncInBackground()
    {
        if (syncing)
        {
            return;
        }
        syncing = true;

        Task.Run(async () =>
        {
            string? failure = null;
            try
            {
                await PostSync.RunReconcileAsync(Host);
            }
            catch (Exception e)
            {
                failure = Storyworthtelling.Diagnostics.PlainError.Describe(e);
                Android.Util.Log.Warn("Post", $"Sync failed: {e}");
                PostDiagnostics.LogWarning("Sync", "Sync failed", e);
            }

            Host.RunOnUiThread(() =>
            {
                syncing = false;
                ShowFoundAsks();
                DogEar.SetNotice(Host, Overlay, NoticeKeys.Sync, failure is null
                    ? null
                    : new DogEar.Notice(
                        "Your mail didn’t come through.",
                        "Post couldn’t reach the account. What is already here is still here; it will "
                        + "try again shortly. Diagnostics has the details.",
                        PaperTheme.ProblemMark,
                        "What happened →",
                        () => Host.StartActivity(
                            new Intent(Host, typeof(DiagnosticsActivity)))));

                if (failure is null)
                {
                    ReloadThreads();
                }
            });
        });
    }

    private void SetStatus(string text)
    {
        if (statusLine is null)
        {
            return;
        }
        statusLine.Text = text;
        statusLine.Visibility = ViewStates.Visible;
    }

    private void ClearStatus()
    {
        if (statusLine is null)
        {
            return;
        }
        statusLine.Text = string.Empty;
        statusLine.Visibility = ViewStates.Gone;
    }

    // ---- Open correspondence ----
    //
    // One person's or group's unified history — texts, calls, voicemails, and email
    // interleaved by time, each row channel-labelled. A pinned action row offers the
    // channels that person has (call/text/email); opening the thread marks it read.
    // Long-pressing an item offers call-back / text-back and an undo-first delete
    // (email → Gmail trash, call/voicemail → call log, text → hidden locally until the
    // bridge can remote-delete). Texting still hands off to Google Messages until the
    // in-app bridge lands.
    //
    // Folded in from the former ThreadActivity: everything below builds and drives the
    // Mailbox's second "screen" rather than a separate Activity, so it shares this area's
    // Overlay (dog-ears/action cards) instead of wiring its own inset host.

    private string? openContactKey;
    private string openTitle = string.Empty;
    private View? openView;
    private ListView? openListView;
    private LinearLayout? openChooserRow;
    private List<TimelineItem> openItems = [];
    private IReadOnlyList<CorrespondenceLine> openLines = [];
    private IReadOnlyList<string> openMemberKeys = [];
    private IReadOnlyList<string> openParticipants = [];
    private IReadOnlyList<string> openParticipantAddresses = [];
    private string? openGroupKey;
    private bool openGroupMembershipKnown;
    private bool openIsGroup;
    private string? openBridgeConversationId;

    // Which items are picked while "Choose" is on, inside the open correspondence. Bulk
    // file/delete reuse the same Selection type Score's picker screens use — pick order
    // does not matter here, but the checkbox/wash rendering and All/None toggle do.
    private readonly Selection openSelection = new();

    // Shared by the whole-correspondence delete (thread list) and the per-item delete —
    // single or Choose-mode bulk — inside the open correspondence: an item scheduled here
    // disappears from BOTH views at once (see ReadPageAndBuild/BindOpenThread), because a
    // delete made from either screen should read as done everywhere, not just where it
    // was made. It is the process's one buffer (SourceDeletes.Held), so a delete made on the
    // wrist is gone from here too, and one made here from what the wrist is shown.
    private readonly DeleteBuffer deleteBuffer = SourceDeletes.Held;
    private readonly Handler deleteHandler = new(Looper.MainLooper!);
    private string? pendingPhotoConversationId;
    private const int PickGroupMedia = 72;
    private IReadOnlyList<string>? pendingGroupMediaRecipients;

    /// <summary>
    /// Opens one correspondence in-frame — called both from a tap on this area's own list
    /// and, via <see cref="PostActivity.OpenCorrespondence"/>, from outside the area
    /// entirely (a notification tap, the SMS role's SENDTO handler, the call-ended dog-ear).
    ///
    /// <paramref name="promptCallNoteForNumber"/> is that last case's own signal: it is
    /// what tells this open apart from an ordinary tap, so the note prompt
    /// <see cref="WriteCallNote"/> already shows from a long-press is raised the moment
    /// the correspondence is on screen, rather than waiting for the owner to ask for it.
    /// </summary>
    public void OpenThread(string contactKey, string? promptCallNoteForNumber = null)
    {
        openContactKey = contactKey;
        openTitle = ContactNameResolver.DisplayName(Host, contactKey);
        openView = null;
        openListView = null;
        openChooserRow = null;
        openItems = [];
        openLines = [];
        openMemberKeys = [];
        openIsGroup = false;
        openGroupKey = null;
        openBridgeConversationId = null;
        openSelection.Cancel();
        Task.Run(() => ContactPhotos.Read(Host, contactKey));
        Invalidate();
        LoadOpenThread();
        ShowAnyProposedDate();
        ShowAnyEventAsk();
        ShowAnyFlyerAsk();

        if (promptCallNoteForNumber is not null)
        {
            WriteCallNote(promptCallNoteForNumber);
        }
    }

    // Closing hands the Mailbox back to the list — and, since nothing else brings this
    // area's Resume() around a mid-session close the way returning from a separate Activity
    // used to, refreshes it here so filing/deleting/sending inside the correspondence is
    // reflected the moment the owner is back looking at the list.
    private void CloseThread()
    {
        openContactKey = null;
        openView = null;
        openListView = null;
        openChooserRow = null;
        openItems = [];
        openLines = [];
        openMemberKeys = [];
        openIsGroup = false;
        openGroupKey = null;
        openBridgeConversationId = null;
        openSelection.Cancel();
        DogEar.SetNotice(Host, Overlay, NoticeKeys.ProposedDate, null);
        DogEar.SetNotice(Host, Overlay, NoticeKeys.Block, null);
        ReloadThreads();
        Invalidate();
    }

    // Built once per open and then updated in place (see BindOpenThread) rather than
    // rebuilt on every load, so the list keeps its scroll position the way the original
    // Activity's did.
    private View BuildThreadView()
    {
        if (openView is not null)
        {
            return openView;
        }

        var column = new LinearLayout(Host) { Orientation = Orientation.Vertical };

        // While choosing: the running count and an All/None toggle over what the correspondence holds. Choose itself
        // begins from a piece's long press (owner's ruling), so out of the mode this row is empty and takes no room.
        openChooserRow = new LinearLayout(Host) { Orientation = Orientation.Horizontal };
        openChooserRow.SetGravity(GravityFlags.CenterVertical);
        column.AddView(openChooserRow, new LinearLayout.LayoutParams(
            ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.WrapContent));

        // The pieces lie on the desk, as the bundles do (OnTheDesk).
        var frame = new FrameLayout(Host);
        openListView = new ListView(Host);
        PaperUi.StylePaperList(Host, openListView);
        openListView.Divider = null;
        openListView.DividerHeight = 0;
        openListView.SetPadding(0, PaperTheme.Dp(Host, DesignTokens.Space.X2), 0, PaperTheme.Dp(Host, DesignTokens.Space.X4));
        openListView.SetClipToPadding(false);
        // The newest piece is at the foot, where a correspondence is read from.
        openListView.StackFromBottom = true;
        openListView.ItemLongClick += (_, e) =>
        {
            if (PieceAt(e.Position) is not { } item)
            {
                return;
            }
            if (openSelection.IsActive)
            {
                // Already choosing — a long-press is just another pick.
                openSelection.Toggle(item.SourceId);
                RefreshOpenView();
                return;
            }
            ShowItemActions(item);
        };

        // A letter reads on in its own page; a picture postcard opens its picture. While choosing, a tap picks and
        // nothing opens — the desk is one control for as long as the mode is on.
        openListView.ItemClick += (_, e) =>
        {
            if (PieceAt(e.Position) is not { } tapped)
            {
                return;
            }
            if (openSelection.IsActive)
            {
                openSelection.Toggle(tapped.SourceId);
                RefreshOpenView();
                return;
            }
            if (tapped.Kind != TimelineItemKind.Email)
            {
                // A text with a picture or video opens it; anything else has nothing to open.
                Attachments.OnTap(Host, Overlay, tapped);
                return;
            }
            var reader = new Intent(Host, typeof(MailReaderActivity));
            reader.PutExtra(MailReaderActivity.ExtraSourceId, tapped.SourceId);
            Host.StartActivity(reader);
        };
        frame.AddView(openListView, new FrameLayout.LayoutParams(
            ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.MatchParent));
        column.AddView(frame, new LinearLayout.LayoutParams(
            ViewGroup.LayoutParams.MatchParent, 0) { Weight = 1 });

        openView = column;
        // No redraw from here: the shell is drawing this view right now, and its bar is built after it.
        BindOpenThread(null, redraw: false);
        return openView;
    }

    private TimelineItem? PieceAt(int position) =>
        position >= 0 && position < openLines.Count ? openLines[position].Piece?.Item : null;

    // Gathering the live logs and merging the cache is I/O-heavy, so it runs off
    // the UI thread; only the bind touches views. Refreshes (send, delete, undo)
    // call this and let the list update a moment later.
    private void LoadOpenThread()
    {
        var contactKey = openContactKey;
        if (contactKey is null)
        {
            return;
        }

        Task.Run(() =>
        {
            var gathered = MailboxSources.LiveTail(Host);

            ContactThread? thread = null;
            try
            {
                using var database = TimelineDatabase.Open(Host);
                gathered.AddRange(database.Cache.LoadAll());

                var visible = SpamStore.Load(Host).Filter(database.Hidden.Filter(gathered));
                var resolver = ContactAssociations.BuildResolver(Host, database.IdentityLinks);
                thread = new TimelineMerger().Merge(GroupLetterThreading.Apply(Host, visible, resolver), resolver)
                    .FirstOrDefault(candidate => candidate.ContactKey == contactKey);

                if (thread is not null)
                {
                    // Opening a thread is seeing it: stamp read so it drops out of the
                    // inbox's unread section on return.
                    database.ReadState.MarkRead(thread.ContactKey, DateTimeOffset.Now);
                    // …and in Google Messages, which sends the read receipt (Phase 2, release 1).
                    var seen = thread.Items;
                    Task.Run(() => MessagesReadBook.Seen(Host, seen));
                }
            }
            catch (Exception e)
            {
                Android.Util.Log.Warn("FocusPhoneComm", $"Timeline stores unavailable: {e}");
                PostDiagnostics.LogWarning("Timeline", "Timeline stores unavailable; using plain merge", e);
                thread = new TimelineMerger().Merge(gathered)
                    .FirstOrDefault(candidate => candidate.ContactKey == contactKey);
            }

            // A group opened from the Rolodex may have nothing in the Mailbox; it still opens, so it can be texted.
            if (thread is null && KnownConversationStore.Load(Host).ForThreadKey(contactKey) is { } group)
            {
                thread = KnownConversations.ThreadFor(group);
            }

            var loaded = thread;
            Host.RunOnUiThread(() =>
            {
                if (openContactKey == contactKey)
                {
                    BindOpenThread(loaded);
                }
            });
        });
    }

    private void BindOpenThread(ContactThread? thread, bool redraw = true)
    {
        if (openContactKey is null)
        {
            return; // Closed while the background load was still in flight.
        }

        openMemberKeys = thread?.MemberKeys ?? [];
        openParticipants = thread?.Participants ?? [];
        openParticipantAddresses = thread?.ParticipantAddresses ?? [];
        openIsGroup = thread?.IsGroup ?? false;
        openGroupKey = openIsGroup ? thread!.ContactKey : null;
        // A group seen only in Google Messages' notifications lists just who has spoken,
        // so it is not offered a group MMS reply that would leave the others out.
        openGroupMembershipKnown = thread is not null && ReplyTarget.MembershipKnown(thread.Items);
        openTitle = OpenThreadTitle(thread);

        // Hide anything the owner just deleted (still inside its undo window, single or
        // bulk — see the shared deleteBuffer's remarks).
        openItems = deleteBuffer.Filter(thread?.Items ?? []).ToList();
        // A pick whose item filed, deleted, or aged out from under it is not a pick
        // anymore — drop it rather than let the count and the fold disagree.
        openSelection.RetainKnown(openItems.Select(item => item.SourceId));
        // The conversation id to reply through the bridge (learned from the most
        // recent bridge-captured message in this thread).
        openBridgeConversationId = ReplyTarget.ConversationOf(openItems)
            ?? KnownConversationStore.Load(Host).ForThreadKey(openContactKey)?.ConversationId;

        BindPieces();

        // The shell reads Title fresh only on a render, so a rename mid-load (the contact
        // resolved, or a group's members changed) needs its own header repaint.
        if (Host is PostActivity postActivity)
        {
            postActivity.RefreshHeader();
        }

        BuildChooserRow();
        // The bar holds the ways to reach them, which the load has only now learned.
        if (redraw)
        {
            Invalidate();
        }
    }

    // What each drawn picture or clip belongs to, by slot key, so the adapter's loader can find its message.
    private readonly Dictionary<string, (TimelineItem Item, AttachmentRef Attachment)> openMedia = new(StringComparer.Ordinal);

    // The pieces on the desk, laid out by the Domain (day labels, kinds, signatures) and drawn as stationery.
    private void BindPieces()
    {
        if (openListView is null)
        {
            return;
        }
        openMedia.Clear();
        openLines = CorrespondenceLayout.Lay(
            openItems, openIsGroup, DateTimeOffset.Now, TimeZoneInfo.Local,
            key => ContactNameResolver.DisplayName(Host, key));
        openListView.Adapter = new CorrespondenceAdapter(openLines, line => line.Piece is { } piece
            ? CorrespondenceDesk.Piece(Host, piece, openSelection.Contains(piece.Item.SourceId), PictureLoader(piece.Item))
            : CorrespondenceDesk.DayLabel(Host, line.Day!));
    }

    // A picture postcard's picture: the first picture or clip it carries.
    private Action<Action<Android.Graphics.Bitmap?>>? PictureLoader(TimelineItem item)
    {
        if (MediaSlotsFor(item) is not { Count: > 0 } slots)
        {
            return null;
        }
        return done => LoadMedia(slots[0], done);
    }

    // A text's pictures and clips draw under it; an email's attachments stay behind its own page.
    private List<MediaSlot>? MediaSlotsFor(TimelineItem item)
    {
        if (item.Kind != TimelineItemKind.Message)
        {
            return null;
        }
        var slots = new List<MediaSlot>();
        foreach (var media in AttachmentPlan.InlineMedia(item.Attachments))
        {
            var key = MediaThumbnails.KeyOf(item, media.Attachment);
            openMedia[key] = (item, media.Attachment);
            slots.Add(new MediaSlot(key, media.IsVideo));
        }
        return slots.Count == 0 ? null : slots;
    }

    private void LoadMedia(MediaSlot slot, Action<Android.Graphics.Bitmap?> done)
    {
        if (!openMedia.TryGetValue(slot.Key, out var found))
        {
            done(null);
            return;
        }
        MediaThumbnails.Load(Host, found.Item, found.Attachment, slot.IsVideo, done);
    }

    // Repaints the list, the chooser row, and the channel-action row in place after a
    // local change that does not need a fresh read from the source — a pick, an
    // All/None toggle, ending the mode. LoadOpenThread re-reads calls/texts/cache, which
    // a mere selection change never needs.
    private void RefreshOpenView()
    {
        BindPieces();
        BuildChooserRow();
        // The shell's pinned bottom bar (File N / Delete N) is only rebuilt on a render.
        Invalidate();
    }

    // The way into Choose mode, and — once in it — what the picker controls offer above
    // the list: the running count and an All/None toggle. The bulk actions themselves live
    // in the shell's pinned bottom bar (see BuildBottomBar), matching DESIGN.md §7.
    private void BuildChooserRow()
    {
        if (openChooserRow is null)
        {
            return;
        }
        openChooserRow.RemoveAllViews();

        if (!openSelection.IsActive)
        {
            openChooserRow.SetPadding(0, 0, 0, 0);
            return; // Choose begins from a piece's long press.
        }
        var chooserVertical = PaperTheme.Dp(Host, DesignTokens.Space.X3);
        openChooserRow.SetPadding(0, chooserVertical, 0, chooserVertical);

        openChooserRow.AddView(
            PaperUi.Secondary(Host, openSelection.Count == 0 ? "Nothing chosen" : $"{openSelection.Count} chosen"),
            new LinearLayout.LayoutParams(0, ViewGroup.LayoutParams.WrapContent) { Weight = 1 });

        var ids = openItems.Select(item => item.SourceId).ToList();
        openChooserRow.AddView(PaperUi.QuietButton(Host, openSelection.AllSelected(ids) ? "None" : "All", () =>
        {
            openSelection.ToggleAll(ids);
            RefreshOpenView();
        }));
    }

    private void EndOpenSelection()
    {
        openSelection.Cancel();
        RefreshOpenView();
    }

    // The long-press door into Choose mode, entered already holding the item that was
    // pressed — the way it actually begins: you see the one you meant first.
    private void BeginChoosingWith(TimelineItem item)
    {
        openSelection.Begin(item.SourceId);
        RefreshOpenView();
    }

    // Bulk-files everything picked, exactly as filing a whole correspondence does for
    // every one of its items: the ghost is kept and the source delete is owed per item,
    // batched into one fold rather than one per item.
    private void FileSelected() =>
        KeyActs.Run(TapWatch.Action(PostKeyActions.File, KeyActs.Local), () => FileSelectedNow());

    private void FileSelectedNow()
    {
        var picked = new HashSet<string>(openSelection.Items);
        var items = openItems.Where(item => picked.Contains(item.SourceId)).ToList();
        if (items.Count == 0)
        {
            return;
        }

        openSelection.Cancel();
        var now = DateTimeOffset.UtcNow;
        foreach (var item in items)
        {
            Filing.File(Host, item, now);
        }
        LoadOpenThread();

        DogEar.Show(Host, Overlay, CountMessage(items.Count, "filed"), onUndo: () =>
        {
            Filing.Unfile(Host, [.. items.Select(item => item.SourceId)]);
            LoadOpenThread();
        });

        Syncs.After(Host, PostAction.Filed);
    }

    // Bulk-deletes everything picked, permanently — unlike filing, nothing is kept.
    private void DeleteSelected()
    {
        var picked = new HashSet<string>(openSelection.Items);
        var items = openItems.Where(item => picked.Contains(item.SourceId)).ToList();
        if (items.Count == 0)
        {
            return;
        }

        openSelection.Cancel();
        ScheduleBulkDelete(items, CountMessage(items.Count, "deleted"), null, LoadOpenThread);
    }

    // The pinned File / Delete of an open correspondence: all of it, then back to the list,
    // where the undo window is shown.
    private void FileOpenCorrespondence()
    {
        var row = OpenCorrespondenceRow();
        CloseThread();
        FileCorrespondence(row);
    }

    private void DeleteOpenCorrespondence()
    {
        var row = OpenCorrespondenceRow();
        CloseThread();
        DeleteCorrespondence(row);
    }

    private ThreadRow OpenCorrespondenceRow() => new(openContactKey!, openTitle, string.Empty, false, openItems);

    /// <summary>
    /// File or delete one message the owner has open in the reader, handed over because the
    /// reader is its own screen: the Mailbox owns the undo window and the delete routing.
    /// </summary>
    public void ApplyReaderAction(string sourceId, ReaderAction action)
    {
        TimelineItem? item = null;
        try
        {
            using var database = TimelineDatabase.Open(Host);
            item = database.Cache.Find(sourceId);
        }
        catch (Exception e)
        {
            PostDiagnostics.LogWarning("Mailbox", "Could not find the message the reader asked to act on", e);
        }
        if (item is null)
        {
            return;
        }

        var items = new List<TimelineItem> { item };
        if (action == ReaderAction.Delete)
        {
            ScheduleBulkDelete(items, "Deleted.", null, ReloadThreads);
            return;
        }
        KeyActs.Run(TapWatch.Action(PostKeyActions.File, KeyActs.Local), () => Filing.File(Host, item, DateTimeOffset.UtcNow));
        ReloadThreads();
        DogEar.Show(Host, Overlay, "Filed.", onUndo: () =>
        {
            Filing.Unfile(Host, item.SourceId);
            ReloadThreads();
        });
        Syncs.After(Host, PostAction.Filed);
    }

    private static string CountMessage(int count, string verb) => count == 1 ? $"1 {verb}." : $"{count} {verb}.";

    // Schedules a batch of items for undo-first delete (§7): every item disappears from
    // whichever view is watching at once via the shared deleteBuffer, and the fold
    // restores the whole batch together rather than one item at a time. Once the window
    // closes, each item is deleted at the source through the same per-kind routing
    // (CommitDelete) a single-item delete already uses. onUndo takes back anything else the
    // delete was accompanied by (spam's judgement), before the views refresh.
    // Every delete the owner makes funnels through here, so this is where the key action is declared.
    private void ScheduleBulkDelete(
        IReadOnlyList<TimelineItem> items, string message, Action? onUndo, params Action[] refresh) =>
        KeyActs.Run(TapWatch.Action(PostKeyActions.Delete, KeyActs.Local),
            () => ScheduleBulkDeleteNow(items, message, onUndo, refresh));

    private void ScheduleBulkDeleteNow(
        IReadOnlyList<TimelineItem> items, string message, Action? onUndo, Action[] refresh)
    {
        var now = DateTimeOffset.Now;
        var window = DogEar.UndoWindow(Host);
        foreach (var item in items)
        {
            deleteBuffer.Schedule(item, now, window);
        }
        foreach (var action in refresh)
        {
            action();
        }

        DogEar.Show(Host, Overlay, message, onUndo: () =>
        {
            foreach (var item in items)
            {
                deleteBuffer.Undo(item.Kind, item.SourceId);
            }
            onUndo?.Invoke();
            foreach (var action in refresh)
            {
                action();
            }
        });

        deleteHandler.PostDelayed(() =>
        {
            foreach (var item in items)
            {
                // Commit only what was not undone in the meantime.
                if (deleteBuffer.Undo(item.Kind, item.SourceId))
                {
                    SourceDeletes.Commit(Host, item);
                }
            }
        }, (long)window.TotalMilliseconds);
    }

    private string OpenThreadTitle(ContactThread? thread)
    {
        if (thread is null)
        {
            return ContactNameResolver.DisplayName(Host, openContactKey!);
        }
        if (thread.IsGroup)
        {
            if (GroupNameStore.Load(Host).TitleFor(thread.ContactKey) is { } named)
            {
                return named;
            }
            var names = thread.Participants.Take(3).Select(key => ContactNameResolver.DisplayName(Host, key));
            var joined = string.Join(", ", names);
            return joined.Length == 0 ? "Group" : joined;
        }
        return ContactNameResolver.DisplayName(Host, thread.ContactKey);
    }

    // Call, Email and Text, as far as the correspondence holds a number and an address; Text leads where there is a
    // number. A group is texted into its own conversation, and only once every member is known.
    private View? ReachBar()
    {
        var phone = openIsGroup ? null : ReplyTarget.PhoneOf(openMemberKeys, openContactKey!);
        var email = openIsGroup ? null : openMemberKeys.FirstOrDefault(IsEmail) ?? (IsEmail(openContactKey!) ? openContactKey : null);
        var groupRecipients = openIsGroup ? ReplyTarget.GroupRecipients(openParticipantAddresses, openParticipants) : [];
        // A group is emailed all by answering its newest letter to everyone (board 12).
        var letterReply = openIsGroup ? GroupLetters.ReplyAll(openItems, GroupLetterThreading.OwnAddress(Host)) : null;
        var reach = CorrespondenceLayout.Reach(openIsGroup, openGroupMembershipKnown, openIsGroup ? groupRecipients.Count > 0 : phone is not null,
            openIsGroup ? letterReply is not null : email is not null);
        if (reach.Ways.Count == 0)
        {
            return null;
        }

        var buttons = reach.Ways.Select(way =>
        {
            Action act = way switch
            {
                ReachWay.Call => () => PlaceCall(phone!),
                ReachWay.Email => openIsGroup
                    ? () => EmailComposeDialog.ShowLetter(Host, letterReply!.To, letterReply.Subject, letterReply.InReplyTo)
                    : () => EmailComposeDialog.Show(Host, email!, openTitle),
                _ => openIsGroup ? () => ShowGroupCompose(groupRecipients) : () => SendText(phone!),
            };
            var label = CorrespondenceLayout.Label(way, openIsGroup);
            return way == reach.Primary ? PaperUi.PrimaryButton(Host, label, act) : PaperUi.SecondaryButton(Host, label, act);
        }).ToArray<View>();
        return PaperUi.BottomBar(Host, buttons);
    }

    // Long-press: what can be done to this one message. The shared action card rather than
    // a dialog — §7 makes the card the app's only overflow, and it is never a confirm
    // step: everything here does something, and the destructive things are undone from the
    // corner rather than asked about first.
    private void ShowItemActions(TimelineItem item)
    {
        var actions = new List<CardAction>();

        var phone = ReplyTarget.PhoneOf(openMemberKeys, openContactKey!);
        if (phone is not null && !openIsGroup)
        {
            actions.Add(new CardAction("Call back", () => PlaceCall(phone)));
            actions.Add(new CardAction("Text back", () => SendText(phone), Lead: true));
        }
        else if (openIsGroup && openParticipants.Count > 0 && openGroupMembershipKnown)
        {
            var groupRecipients = ReplyTarget.GroupRecipients(openParticipantAddresses, openParticipants);
            actions.Add(new CardAction("Text back", () => ShowGroupCompose(groupRecipients), Lead: true));
        }

        var email = openMemberKeys.FirstOrDefault(IsEmail) ?? (IsEmail(openContactKey!) ? openContactKey : null);
        if (GroupLetters.IsToEveryone(item) && GroupLetters.ReplyAll([item], GroupLetterThreading.OwnAddress(Host)) is { } replyAll)
        {
            actions.Add(new CardAction("Reply to all", () => EmailComposeDialog.ShowLetter(
                Host, replyAll.To, replyAll.Subject, replyAll.InReplyTo), Lead: true));
        }
        else if (item.Kind == TimelineItemKind.Email && email is not null)
        {
            actions.Add(new CardAction("Reply", () => EmailComposeDialog.Show(
                Host, email, openTitle, ReplySubject(item.Subject), item.MessageId),
                Lead: true));
        }

        if (item.Kind == TimelineItemKind.Call && phone is not null)
        {
            actions.Add(new CardAction("Write a note on this call", () => WriteCallNote(phone)));
        }

        AddWorkActions(actions, item);

        // An MMS with a picture or video attached: this is usually the entire reason the
        // message was opened, since the snippet itself is just "[MMS]" or a word like
        // "Photo" standing in for content that was never text in the first place.
        if (item.Attachments.Count > 0)
        {
            actions.Add(new CardAction(
                Attachments.Label(item.Attachments), () => Attachments.Offer(Host, Overlay, item), Lead: true));
        }

        actions.Add(new CardAction("File", () => FileWithUndo(item)));
        actions.Add(new CardAction("Delete", () => DeleteWithUndo(item)));
        // The whole correspondence, as a bundle's long press on the Mailbox offers it (owner's ruling).
        if (openItems.Count > 1)
        {
            actions.Add(new CardAction("File the correspondence", FileOpenCorrespondence));
            actions.Add(new CardAction("Delete the correspondence", DeleteOpenCorrespondence));
        }
        // How Choose actually begins: you see the one you meant first, exactly as a
        // long-press starts Plate's Darkroom cull with that picture already picked.
        actions.Add(new CardAction("Choose", () => BeginChoosingWith(item)));

        if (phone is not null && !openIsGroup)
        {
            actions.Add(new CardAction("Block this number", () => Block(phone)));
        }
        if (openGroupKey is { } groupKey)
        {
            actions.Add(new CardAction("Name this group", () => AskGroupName(groupKey, openTitle)));
        }
        if (IdentityRepair.CanSeparate(openMemberKeys, item.ContactKey, openIsGroup))
        {
            actions.Add(new CardAction("Not the same person", () => SeparateWithUndo(item.ContactKey),
                Detail: $"Take {item.ContactKey} out of this correspondence"));
        }

        ActionCard.Show(Host, Overlay, openTitle, TimelineItemFormatter.Describe(item), actions.ToArray());
    }

    // The owner's own note on a call, since a transcript is not deliverable on Android.
    // It asks for a summary and nothing else — no lead-in explaining why, because the
    // owner already knows why and reads it every time.
    private void WriteCallNote(string number)
    {
        ActionCard.AskText(Host, Overlay, "Note on this call", null,
            "A summary, for future reference", null, "Keep", input =>
            {
                var text = input.Trim();
                if (text.Length == 0)
                {
                    return "Write the note first, or tap away to leave it.";
                }
                using var database = TimelineDatabase.Open(Host);
                database.Cache.Upsert([CallNote.For(number, text, DateTimeOffset.UtcNow)]);
                LoadOpenThread();
                return null;
            }, multiLine: true);
    }

    // Blocking is handed to Android's own blocked-numbers list rather than kept here, so
    // it applies everywhere on the phone instead of only inside Post — a number blocked in
    // one app and ringing through in another is worse than not blocking it.
    //
    // Blocking a number is deciding to be done with the person, not just their calls, so it
    // also files the whole open correspondence — every item under it, on every channel the
    // owner has resolved to this contact (§ ContactAssociations/TimelineMerger), not only
    // the one number that was blocked — through the same Filing.File the rest of the phase
    // uses (hide locally, queue the source delete). The correspondence is then closed back
    // to the list: there is nothing left here worth looking at. It is one undo-first act
    // (§7): undo un-blocks the number AND un-files every item, exactly reversing both halves.
    private void Block(string number)
    {
        try
        {
            var values = new ContentValues();
            values.Put(Android.Provider.BlockedNumberContract.BlockedNumbers.ColumnOriginalNumber, number);
            Host.ContentResolver!.Insert(
                Android.Provider.BlockedNumberContract.BlockedNumbers.ContentUri!, values);
        }
        catch (Exception e)
        {
            // Only the default SMS or dialer app may write the blocked list. Post holds the
            // SMS role, so this should work — but if it does not, say so rather than leaving
            // the owner believing a number is blocked when it is not. Nothing is filed and
            // the correspondence stays open: a refused block should look like nothing happened.
            Android.Util.Log.Warn("Post", $"Could not block {LogSafe.Number(number)}: {e.GetType().Name}");
            PostDiagnostics.LogWarning("Block", $"Could not block {LogSafe.Number(number)}", e);
            DogEar.SetNotice(Host, Overlay, NoticeKeys.Block, new DogEar.Notice(
                "That number wasn’t blocked.",
                "The phone wouldn’t accept it. Blocking is the system’s list, not Post’s, and it "
                + "refused — so calls from this number will still come through.",
                PaperTheme.ProblemMark));
            return;
        }

        var title = openTitle;
        var now = DateTimeOffset.UtcNow;
        var filed = openItems.ToList();
        foreach (var item in filed)
        {
            Filing.File(Host, item, now);
        }
        CloseThread();

        DogEar.Show(Host, Overlay, $"Blocked {title}.", onUndo: () =>
        {
            Unblock(number);
            Filing.Unfile(Host, [.. filed.Select(item => item.SourceId)]);
            ReloadThreads();
        });

        if (filed.Count > 0)
        {
            Syncs.After(Host, PostAction.Filed);
        }
    }

    private void Unblock(string number)
    {
        try
        {
            Host.ContentResolver!.Delete(
                Android.Provider.BlockedNumberContract.BlockedNumbers.ContentUri!,
                $"{Android.Provider.BlockedNumberContract.BlockedNumbers.ColumnOriginalNumber} = ?",
                [number]);
        }
        catch (Exception e)
        {
            PostDiagnostics.LogWarning("Block", $"Could not unblock {LogSafe.Number(number)}", e);
        }
    }

    // Filing one message: the ghost is kept and the source delete is owed. The correspondence
    // screen's unit is the message; the Mailbox's is the whole correspondence.
    // An address the address book joined to the wrong person (orphan audit §25): pinned on its own, so its
    // messages leave this correspondence for one of their own. Undo-first, like everything that moves mail.
    private void SeparateWithUndo(string key)
    {
        using (var database = TimelineDatabase.Open(Host))
        {
            database.IdentityLinks.Unlink(key);
        }
        LoadOpenThread();
        ReloadThreads();

        DogEar.Show(Host, Overlay, $"Separated {key}.", onUndo: () =>
        {
            using (var database = TimelineDatabase.Open(Host))
            {
                database.IdentityLinks.Rejoin(key);
            }
            LoadOpenThread();
            ReloadThreads();
        });
    }

    private void FileWithUndo(TimelineItem item) =>
        KeyActs.Run(TapWatch.Action(PostKeyActions.File, KeyActs.Local), () => FileWithUndoNow(item));

    private void FileWithUndoNow(TimelineItem item)
    {
        Filing.File(Host, item, DateTimeOffset.UtcNow);
        LoadOpenThread();

        DogEar.Show(Host, Overlay, $"Filed {ChannelWord(item)}.", onUndo: () =>
        {
            Filing.Unfile(Host, item.SourceId);
            LoadOpenThread();
        });

        Syncs.After(Host, PostAction.Filed);
    }

    // A date this correspondence proposed, waiting behind the fold. Offered, never written
    // silently and never always-asked: the owner decides, and Post says what the day
    // already holds so the decision is worth something.
    private void ShowAnyProposedDate()
    {
        var contactKey = openContactKey;
        if (contactKey is null)
        {
            return;
        }

        var offer = ProposedDates.For(Host, contactKey);
        if (offer is null)
        {
            DogEar.SetNotice(Host, Overlay, NoticeKeys.ProposedDate, null);
            return;
        }

        var when = offer.Event.StartsAt is { } time
            ? $"{offer.Event.StartsOn.ToString("ddd, MMM d", System.Globalization.CultureInfo.InvariantCulture)} at {TimeFormats.Clock12(offer.Event.StartsOn.ToDateTime(time))}"
            : $"{offer.Event.StartsOn.ToString("ddd, MMM d", System.Globalization.CultureInfo.InvariantCulture)}, all day";

        var detail = offer.Clashed switch
        {
            true => $"{when}. Something else is already in that day.",
            false => $"{when}. The day is clear.",
            null => $"{when}. Post couldn’t read your calendar, so the day hasn’t been checked.",
        };

        DogEar.SetNotice(Host, Overlay, NoticeKeys.ProposedDate, new DogEar.Notice(
            offer.Event.Title,
            detail,
            offer.Clashed == true ? PaperTheme.CautionMark : PaperTheme.PostMark,
            "Put it in the calendar",
            () => AddToCalendar(offer.Event)));
    }

    // An event Post was not sure of, or would have changed one already there, waits here for the owner. Confirming
    // writes it through the same planner as the sync; nothing reaches a calendar before then.
    private void ShowAnyEventAsk()
    {
        var sources = openItems.Select(item => item.SourceId).ToHashSet(StringComparer.Ordinal);
        // A flyer has no correspondence to open, so its asks show wherever the Mailbox does.
        var ask = PostEvents.Asks(Host).FirstOrDefault(pending => sources.Contains(pending.SourceId) || pending.SourceId.StartsWith("flyer:", StringComparison.Ordinal));
        if (ask is null)
        {
            DogEar.SetNotice(Host, Overlay, NoticeKeys.EventAsk, null);
            return;
        }

        var day = ask.Event.StartsOn.ToString("ddd, MMM d", System.Globalization.CultureInfo.InvariantCulture);
        var detail = ask.Reason switch
        {
            ConfirmReason.ChangesAnEvent => $"{day}. It would change something already on the calendar.",
            ConfirmReason.Clash when ask.Clash is { } clash => $"{TimeOf(ask.Event)}, {day}. {ClashWords(clash)}",
            _ => $"{day}. Post wasn’t sure this one is right.",
        };
        DogEar.SetNotice(Host, Overlay, NoticeKeys.EventAsk, new DogEar.Notice(
            ask.Event.Title, detail, PaperTheme.CautionMark, ask.Reason == ConfirmReason.Clash ? "Keep both" : "Put it in the calendar", () => ConfirmEventAsk(ask.Id)));
    }

    // A shared flyer whose date could not be read (or that could not be read at all): the owner types the details, or throws it away.
    private void ShowAnyFlyerAsk()
    {
        var flyer = FlyerIntake.Asks(Host).FirstOrDefault();
        if (flyer is null)
        {
            DogEar.SetNotice(Host, Overlay, NoticeKeys.FlyerAsk, null);
            return;
        }

        DogEar.SetNotice(Host, Overlay, NoticeKeys.FlyerAsk, new DogEar.Notice(
            flyer.Note is null ? "A flyer couldn’t be read" : "A flyer is missing a date",
            flyer.Note ?? "Post couldn’t place it from the photo.",
            PaperTheme.CautionMark, "Type the details", () => AskFlyerDetails(flyer)));
    }

    private void AskFlyerDetails(QueuedFlyer flyer) =>
        ActionCard.AskText(Host, Overlay, "What the flyer says", flyer.Note, "The day, the time and the place", null, "Add it", typed =>
        {
            if (string.IsNullOrWhiteSpace(typed))
            {
                return "Type the date and place first, or throw the flyer away.";
            }

            // The card closes at once and the work happens off the screen; a refusal comes back as the flyer's own notice.
            Task.Run(async () =>
            {
                var said = await FlyerIntake.AnswerAsync(Host, flyer.Id, typed);
                Host.RunOnUiThread(() =>
                {
                    ShowAnyFlyerAsk();
                    ShowAnyEventAsk();
                    if (said is not null)
                    {
                        DogEar.SetNotice(Host, Overlay, NoticeKeys.FlyerAsk, new DogEar.Notice(
                            "That didn’t go on the calendar", said, PaperTheme.ProblemMark, "Type the details", () => AskFlyerDetails(flyer)));
                    }
                });
            });
            return null;
        }, multiLine: true, also: new CardButton("Throw it away", () =>
        {
            FlyerIntake.Discard(Host, flyer.Id);
            ShowAnyFlyerAsk();
        }));

    private static string TimeOf(ExtractedEvent item) =>
        item.StartsAt is { } at ? TimeFormats.Clock12(item.StartsOn.ToDateTime(at)) : "All day";

    // Both events are named, and the owner decides: the new one goes on, or it doesn't. Nothing is sent to anyone.
    private static string ClashWords(EventClash clash)
    {
        var other = $"{clash.Title}, {TimeFormats.Clock12(clash.Start.DateTime)} to {TimeFormats.Clock12(clash.End.DateTime)}";
        return clash.Kind switch
        {
            ClashKind.Overlap => $"This overlaps {other}.",
            ClashKind.NobodyCanTake => $"Both parents are busy then ({other}).",
            _ => $"The drive from or to {other} is longer than the time between.",
        };
    }

    private void ConfirmEventAsk(string pendingId) =>
        Task.Run(async () =>
        {
            var events = await PostEvents.OpenAsync(Host);
            var done = events is not null && await events.ConfirmAsync(pendingId);
            Host.RunOnUiThread(() =>
            {
                if (done)
                {
                    ShowAnyEventAsk();
                    return;
                }

                DogEar.SetNotice(Host, Overlay, NoticeKeys.EventAsk, new DogEar.Notice(
                    "That didn’t reach the calendar.",
                    "The event is still waiting here; nothing was lost.",
                    PaperTheme.ProblemMark));
            });
        });

    private void AddToCalendar(ProposedEvent proposal)
    {
        var contactKey = openContactKey;
        try
        {
            if (CalendarAccess.Write(Host, proposal))
            {
                if (contactKey is not null)
                {
                    ProposedDates.Clear(Host, contactKey);
                }
                ShowAnyProposedDate();
                FieldNotesStore.Record(Host, notes => notes.WithCalendarWrite(written: true));
                return;
            }
        }
        catch (Exception e)
        {
            Android.Util.Log.Warn("Post", $"Could not write a calendar event: {e}");
            PostDiagnostics.LogWarning("Calendar", "Could not write the event", e);
        }

        // Reported rather than swallowed. Believing something is in the calendar when it is
        // not is the one outcome worse than never having been offered it.
        DogEar.SetNotice(Host, Overlay, NoticeKeys.ProposedDate, new DogEar.Notice(
            "That didn’t reach your calendar.",
            "Post couldn’t write to it — there may be no calendar it is allowed to add to. "
            + "The date is still here; nothing was lost.",
            PaperTheme.ProblemMark));
        FieldNotesStore.Record(Host, notes => notes.WithCalendarWrite(written: false));
    }

    private void DeleteWithUndo(TimelineItem item) =>
        ScheduleBulkDelete([item], $"Deleted {ChannelWord(item)}.", null, LoadOpenThread);

    private void PlaceCall(string number) =>
        Host.StartActivity(new Intent(Intent.ActionCall, Android.Net.Uri.Parse($"tel:{number}")));

    // Every text — a reply, a first message, a group — is composed and sent here, inside
    // Post: through Google Messages over the bridge first (RCS, full-quality pictures, groups),
    // a plain text through the phone when the bridge is down, and otherwise the reason, in
    // place. The owner is never handed to another app to reply.
    private void SendText(string number) => ComposeText([number], openBridgeConversationId);

    private void ShowGroupCompose(IReadOnlyList<string> recipients) => ComposeText(recipients, openBridgeConversationId);

    private void ComposeText(IReadOnlyList<string> recipients, string? conversationId)
    {
        ActionCard.AskText(Host, Overlay, "Text", openTitle, "Message", null, "Send", text =>
        {
            if (text.Length == 0)
            {
                return "Write something first, or attach a photo.";
            }

            DeliverText(recipients, conversationId, text);
            return null;
        }, multiLine: true, also: new CardButton("Attach", () => PickMedia(recipients, conversationId)));
    }

    // The phone's one send road (TextCourier, shared with Dash's listener): the bridge, then a
    // plain text to a person or one MMS to a group. The tap's key action and the permission are
    // read here, on the UI thread, as the tap happens; the send runs off it, and what happened
    // is said here.
    private void DeliverText(IReadOnlyList<string> recipients, string? conversationId, string text)
    {
        var canSendSms = TextCourier.CanSendSms(Host);
        var sending = TextSending.FromTap();
        Task.Run(() =>
        {
            var delivery = TextCourier.Deliver(Host, recipients, conversationId, text, sending, canSendSms);
            Host.RunOnUiThread(() => Delivered(delivery));
        });
    }

    private void Delivered(TextDelivery delivery)
    {
        if (TextDeliveryNotice.Problem(delivery) is { } problem)
        {
            DogEar.ShowNotices(Host, Overlay, [problem]);
            return;
        }
        if (delivery.Path == TextSendPath.GroupMms)
        {
            // The send itself is fire-and-forget from here: SmsManager.SendMultimediaMessage is
            // asynchronous, so there is nothing left to confirm by the time this returns — a
            // failure surfaces later via PendingMmsSendFailureStore, checked on the next resume,
            // not from this call site.
            Syncs.After(Host, PostAction.Sent);
            return;
        }
        AfterSend();
    }

    private void AfterSend()
    {
        Syncs.After(Host, PostAction.Sent);
        LoadOpenThread();
        // The bridge reports the sent message back a moment later; show it when it lands.
        deleteHandler.PostDelayed(LoadOpenThread, 2500);
    }

    // One picker for both photos and videos rather than two buttons beside Send.
    private void PickMedia(IReadOnlyList<string> recipients, string? conversationId)
    {
        pendingGroupMediaRecipients = recipients;
        pendingPhotoConversationId = conversationId;
        var intent = new Intent(Intent.ActionGetContent);
        intent.SetType("*/*");
        intent.PutExtra(Intent.ExtraMimeTypes, new[] { "image/*", "video/*" });
        intent.AddCategory(Intent.CategoryOpenable);
        Host.StartActivityForResult(Intent.CreateChooser(intent, "Attach"), PickGroupMedia);
    }

    public override void OnActivityResult(int requestCode, Result resultCode, Intent? data)
    {
        if (requestCode != PickGroupMedia)
        {
            return;
        }
        var recipients = pendingGroupMediaRecipients;
        var conversationId = pendingPhotoConversationId;
        pendingGroupMediaRecipients = null;
        pendingPhotoConversationId = null;
        if (resultCode != Result.Ok || data?.Data is null || recipients is null)
        {
            return;
        }
        var mime = Host.ContentResolver!.GetType(data.Data) ?? "application/octet-stream";
        var bytes = ReadBytes(data.Data);
        if (bytes is null)
        {
            return;
        }
        var fileName = mime.StartsWith("video/", StringComparison.Ordinal) ? "video" : "photo";
        var media = new MmsOutboundPart(fileName, mime, bytes);
        // By the bridge first; without it a picture is an MMS, to one person or to the whole group (TextCourier).
        Task.Run(() =>
        {
            var delivery = TextCourier.DeliverMedia(Host, recipients, conversationId, media, TextSending.FromTapGroup);
            Host.RunOnUiThread(() => Delivered(delivery));
        });
    }

    private byte[]? ReadBytes(Android.Net.Uri uri)
    {
        try
        {
            using var input = Host.ContentResolver!.OpenInputStream(uri);
            if (input is null)
            {
                return null;
            }
            using var memory = new MemoryStream();
            input.CopyTo(memory);
            return memory.ToArray();
        }
        catch (Exception e)
        {
            Android.Util.Log.Warn("FocusPhoneComm", $"Reading photo failed: {e}");
            PostDiagnostics.LogWarning("Photo", "Reading photo attachment failed", e);
            return null;
        }
    }

    private static string ReplySubject(string? subject)
    {
        var trimmed = (subject ?? "").Trim();
        if (trimmed.Length == 0)
        {
            return "Re:";
        }
        return trimmed.StartsWith("Re:", StringComparison.OrdinalIgnoreCase) ? trimmed : $"Re: {trimmed}";
    }

    private static string ChannelWord(TimelineItem item) => item.Kind switch
    {
        TimelineItemKind.Email => "email",
        TimelineItemKind.Call => "call",
        TimelineItemKind.Voicemail => "voicemail",
        _ => "text",
    };

    private static bool IsEmail(string key) => key.Contains('@');
}
