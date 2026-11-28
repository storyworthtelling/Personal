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
/// The Mailbox: everything that has arrived and is not yet dealt with, newest first, in
/// one undivided list — calls, texts and email merged into a row per person (§D2/D4).
/// This is Post's home area, so its tab takes the app's identity hue (§9).
///
/// The list has <b>no pinned action bar</b>: what you do here you do to a row, not to
/// the screen. Errors do not appear on the page either — they fold into the dog-ear and
/// wait to be turned to (§13).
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
public sealed class MailboxArea(Activity host) : PostArea(host)
{
    // The timeline cache is read a page at a time (newest first) so a large history never
    // has to be pulled into memory at once; more pages load as the owner scrolls. Live
    // call/SMS rows are the small recent tail and come in whole on each reload.
    private const int CachePageSize = 300;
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

    // Marketing-classified mail, set aside from the ordinary list into its own quiet,
    // collapsible bucket (see remarks on BuildMarketingSection). It ages out on exactly the
    // same one-day schedule as before (Codex.Domain.Post.MailAgeing) — this only changes
    // where it is seen in the meantime, not when it goes.
    private IReadOnlyList<ThreadRow> marketingRows = [];
    private bool marketingExpanded;
    private LinearLayout? marketingSection;
    private TextView? marketingHeader;
    private LinearLayout? marketingItemsHost;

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
    private sealed record ThreadRow(
        string ContactKey, string Title, string Subtitle, bool HasUnread, IReadOnlyList<TimelineItem> Items);

    public override BinderArea Tab =>
        new("Mailbox", TabGlyphs.Mailbox, PaperTheme.PostMark, PaperTheme.PostFill);

    // The correspondence's title while one is open (§7's Serif header, drawn by the shell
    // from Title); the Mailbox's own tab label otherwise.
    public override string Title => openContactKey is not null ? openTitle : base.Title;

    public override View BuildView() => openContactKey is not null ? BuildThreadView() : BuildThreadListView();

    private View BuildThreadListView()
    {
        var column = new LinearLayout(Host) { Orientation = Orientation.Vertical };

        // A find-a-person filter, offered only once the list outruns a screen.
        filter = new FilterField(Host, "Find a person", PaperTheme.PostMark);
        filter.SetQuery(query);
        filter.QueryChanged += text =>
        {
            query = text;
            BindRows();
        };
        column.AddView(filter, new LinearLayout.LayoutParams(
            ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.WrapContent));

        column.AddView(BuildMarketingSection(), new LinearLayout.LayoutParams(
            ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.WrapContent));

        // A quiet status sentence for loading/sync (§8: a sentence, not a spinner).
        // Hidden when idle so it takes no space.
        statusLine = PaperUi.Secondary(Host, string.Empty);
        statusLine.Visibility = ViewStates.Gone;
        column.AddView(statusLine, new LinearLayout.LayoutParams(
            ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.WrapContent));

        var frame = new FrameLayout(Host);
        threadList = new ListView(Host);
        PaperUi.StylePaperList(Host, threadList);
        threadList.ItemClick += (_, e) =>
        {
            if (e.Position < 0 || e.Position >= shownRows.Count)
            {
                return;
            }
            OpenThread(shownRows[e.Position].ContactKey);
        };

        // Filing is the Mailbox's one destructive act, and it is undo-first: the
        // correspondence goes at once and the corner folds (§7).
        threadList.ItemLongClick += (_, e) =>
        {
            if (e.Position >= 0 && e.Position < shownRows.Count)
            {
                ShowRowActions(shownRows[e.Position]);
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
        emptyView = PaperUi.Voice(Host, emptyLine);
        emptyView.Gravity = GravityFlags.Center;
        frame.AddView(emptyView, new FrameLayout.LayoutParams(
            ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.MatchParent));
        threadList.EmptyView = emptyView;

        column.AddView(frame, new LinearLayout.LayoutParams(
            ViewGroup.LayoutParams.MatchParent, 0) { Weight = 1 });

        BindRows();
        BindMarketingSection();
        return column;
    }

    // A quiet, collapsible bucket for marketing-classified mail (Codex.Domain.Post.MailClass
    // .Marketing), set aside from the ordinary list rather than mixed into it — moving it
    // here is itself a form of dealt-with, the way filing or blocking a sender are. It is
    // not a new binder tab (that is a bigger decision than this one) and it is not a
    // confirm step or a toast: the header just says how many are waiting and expands in
    // place, updating on the normal render cycle like everything else in the Mailbox.
    //
    // Marketing mail still ages out on exactly the schedule it always has
    // (Codex.Domain.Post.MailAgeing, one day) — this section only changes where it is seen
    // until then, never when it goes.
    private View BuildMarketingSection()
    {
        marketingSection = new LinearLayout(Host) { Orientation = Orientation.Vertical };

        marketingHeader = PaperUi.Secondary(Host, string.Empty);
        var verticalPadding = PaperTheme.Dp(Host, DesignTokens.Space.X3);
        marketingHeader.SetPadding(0, verticalPadding, 0, verticalPadding);
        marketingHeader.Click += (_, _) =>
        {
            marketingExpanded = !marketingExpanded;
            BindMarketingSection();
        };
        marketingSection.AddView(marketingHeader, new LinearLayout.LayoutParams(
            ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.WrapContent));

        marketingItemsHost = new LinearLayout(Host) { Orientation = Orientation.Vertical };
        marketingSection.AddView(marketingItemsHost, new LinearLayout.LayoutParams(
            ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.WrapContent));

        marketingSection.Visibility = ViewStates.Gone;
        return marketingSection;
    }

    // Redraws the section from the current marketingRows — hidden entirely while the
    // bucket is empty, so an owner with no marketing mail waiting never sees it. Tapping a
    // row opens that correspondence exactly the way a Mailbox row does (OpenThread, the
    // in-frame correspondence view), which is where the full set of actions (file, delete, …)
    // already live.
    private void BindMarketingSection()
    {
        if (marketingSection is null || marketingHeader is null || marketingItemsHost is null)
        {
            return;
        }

        if (marketingRows.Count == 0)
        {
            marketingSection.Visibility = ViewStates.Gone;
            marketingExpanded = false;
            return;
        }

        marketingSection.Visibility = ViewStates.Visible;
        var arrow = marketingExpanded ? "▾" : "▸";
        marketingHeader.Text = $"{arrow} Marketing ({marketingRows.Count})";

        marketingItemsHost.RemoveAllViews();
        marketingItemsHost.Visibility = marketingExpanded ? ViewStates.Visible : ViewStates.Gone;
        if (marketingExpanded)
        {
            var rows = marketingRows;
            var list = PaperUi.List(Host, rows
                .Select(row => new PaperListRow(row.Title, row.Subtitle))
                .ToList(),
                position => OpenThread(rows[position].ContactKey));
            marketingItemsHost.AddView(list, new LinearLayout.LayoutParams(
                ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.WrapContent));
        }
    }

    public override void Resume()
    {
        // The cache paints first so the Mailbox is never blank while the network is
        // consulted, then the sync brings it up to date behind that. Refresh on every open
        // plus the 30-minute worker; no last-synced line, and no Sync button — the Mailbox
        // has no pinned actions because what you do here you do to a row.
        ReloadThreads();
        SyncInBackground();
        CheckPendingMmsSendFailure();
        CheckStuckFilings();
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
    public override View? BuildBottomBar()
    {
        if (openContactKey is null)
        {
            return null;
        }

        if (!openSelection.IsActive)
        {
            // An open correspondence acts on the whole of it, as the list row's card does.
            return openItems.Count == 0
                ? null
                : PaperUi.BottomBar(Host,
                    PaperUi.SecondaryButton(Host, "File", FileOpenCorrespondence),
                    PaperUi.SecondaryButton(Host, "Delete", DeleteOpenCorrespondence));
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
            var live = ReadLiveTail();
            var (page, rows, marketing) = ReadPageAndBuild(live, [], null, titleSeed);
            // A text notification is only worth showing while its thread is still on the desk.
            SmsNotifications.ReconcileWithMailbox(Host, MailboxKeys(rows, marketing));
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
                marketingRows = marketing;
                loading = false;
                RefreshEmptyLine(rows.Count);
                BindRows();
                BindMarketingSection();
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
            var (page, rows, marketing) = ReadPageAndBuild(live, prior, after, titleSeed);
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
                marketingRows = marketing;
                loading = false;
                BindRows();
                BindMarketingSection();
            });
        });
    }

    private List<TimelineItem> ReadLiveTail()
    {
        var live = new List<TimelineItem>();
        try
        {
            live.AddRange(CallLogReader.ReadAll(Host));
        }
        catch (Java.Lang.SecurityException)
        {
            // READ_CALL_LOG not granted yet; show what we have, and say so once (audit 08 §24).
            HeadLog.Denied("READ_CALL_LOG");
        }
        try
        {
            if (TextSources.ReadsProvider(GmBridgeClient.Shared(Host).IsPaired))
            {
                live.AddRange(SmsLogReader.ReadAll(Host));
            }
        }
        catch (Java.Lang.SecurityException)
        {
            // READ_SMS not granted yet; show what we have, and say so once (audit 08 §24).
            HeadLog.Denied("READ_SMS");
        }
        return live;
    }

    // Reads one cache page at the given offset and merges it with the live tail and the
    // pages already loaded into an ordered set of list rows. Runs on a background thread.
    //
    // Marketing-classified mail is split out of the merge before the ordinary rows are
    // built (MailboxSections.SplitMarketing) and merged into its own thread list the same
    // way, so the Mailbox's rows never include it — it surfaces only in the marketing
    // section (BuildMarketingSection). This is a visibility split, not a new expiry path:
    // MailAgeing still decides when a marketing item goes, unchanged.
    private (List<TimelineItem> Page, List<ThreadRow> Rows, List<ThreadRow> MarketingRows) ReadPageAndBuild(
        List<TimelineItem> live, List<TimelineItem> priorCache, TimelinePosition? after,
        Dictionary<string, string> titleSeed)
    {
        var page = new List<TimelineItem>();
        IReadOnlyList<ContactThread> merged;
        IReadOnlyList<ContactThread> marketingThreads;
        try
        {
            using var database = TimelineDatabase.Open(Host);
            page.AddRange(database.Cache.LoadPage(after, CachePageSize));

            var all = new List<TimelineItem>(live.Count + priorCache.Count + page.Count);
            all.AddRange(live);
            all.AddRange(priorCache);
            all.AddRange(page);

            // Drop items the owner deleted (permanently, or still inside a bulk delete's
            // undo window via the shared delete buffer), merge by resolved person identity,
            // then split off marketing mail into its own bucket, then stamp unread from the
            // per-thread read record.
            var spam = SpamStore.Load(Host);
            var visible = deleteBuffer.Filter(spam.Filter(database.Hidden.Filter(all))).ToList();
            var (ordinary, marketing) = MailboxSections.SplitMarketing(visible);
            var resolver = ContactAssociations.BuildResolver(Host, database.IdentityLinks);
            var readState = new ReadState(database.ReadState.LoadAll());
            merged = new TimelineMerger().Merge(ordinary, resolver)
                .Select(readState.Apply)
                .ToList();
            marketingThreads = new TimelineMerger().Merge(marketing, resolver)
                .Select(readState.Apply)
                .ToList();
        }
        catch (Exception e)
        {
            // The timeline cache is a convenience over the live call log; never let a
            // database problem take the screen down — fall back to a plain merge.
            Android.Util.Log.Warn("Post", $"Timeline stores unavailable: {e}");
            PostDiagnostics.LogWarning("Timeline", "Timeline stores unavailable; using plain merge", e);
            var (ordinary, marketing) = MailboxSections.SplitMarketing(
                deleteBuffer.Filter(SpamStore.Load(Host).Filter(live.Concat(priorCache).Concat(page))));
            merged = new TimelineMerger().Merge(ordinary);
            marketingThreads = new TimelineMerger().Merge(marketing);
        }

        var groupNames = GroupNameStore.Load(Host);
        var rows = InboxOrdering.UnreadFirstThenRecent(merged)
            .Select(thread => BuildRow(thread, titleSeed, groupNames))
            .ToList();
        var marketingRows = InboxOrdering.UnreadFirstThenRecent(marketingThreads)
            .Select(thread => BuildRow(thread, titleSeed, groupNames))
            .ToList();
        return (page, rows, marketingRows);
    }

    // Every key a text notification could have been posted under for a thread on the desk: the row's own
    // (resolved) key and, for each item, its raw contact key and its group key. Erring wide only keeps a
    // notification that should go, never drops one that should stay.
    private static HashSet<string> MailboxKeys(IEnumerable<ThreadRow> rows, IEnumerable<ThreadRow> marketingRows)
    {
        var keys = new HashSet<string>(StringComparer.Ordinal);
        foreach (var row in rows.Concat(marketingRows))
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

    private ThreadRow BuildRow(ContactThread thread, Dictionary<string, string> titleSeed, GroupNames groupNames)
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
        return new ThreadRow(thread.ContactKey, title, subtitle, thread.HasUnread, thread.Items);
    }

    private string ThreadTitle(ContactThread thread, GroupNames groupNames)
    {
        if (thread.IsGroup)
        {
            if (groupNames.TitleFor(thread.ContactKey) is { } named)
            {
                return named;
            }
            var names = thread.Participants.Take(3)
                .Select(key => ContactNameResolver.DisplayName(Host, key));
            var joined = string.Join(", ", names);
            if (joined.Length == 0)
            {
                return "Group";
            }
            return thread.Participants.Count > 3 ? $"{joined} +{thread.Participants.Count - 3}" : joined;
        }
        return ContactNameResolver.DisplayName(Host, thread.ContactKey);
    }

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

        threadList.Adapter = new PaperListAdapter(Host, shownRows
            // A subtle leading dot marks unread (a mark, not a badge).
            .Select(row => new PaperListRow((row.HasUnread ? "• " : "") + row.Title, row.Subtitle))
            .ToList());

        if (filter is not null)
        {
            filter.Visibility = FilterMatch.IsWarranted(allRows.Count) ? ViewStates.Visible : ViewStates.Gone;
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

    private void ShowRowActions(ThreadRow row)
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
            actions.Add(new CardAction("File this correspondence", () => FileCorrespondence(row), Lead: true));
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
        actions.Add(new CardAction("Delete this correspondence", () => DeleteCorrespondence(row)));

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
            }))]);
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

    // A correspondence is filed whole: every item in it goes to the archive and every
    // source delete is owed. The owner deals with a PERSON on this screen, not with one
    // message, which is why the Mailbox's unit is the thread and the correspondence
    // screen's is the message.
    private void FileCorrespondence(ThreadRow row) =>
        KeyActs.Run(TapWatch.Action(PostKeyActions.File, KeyActs.Local), () => FileCorrespondenceNow(row));

    private void FileCorrespondenceNow(ThreadRow row)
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

        foreach (var item in filed)
        {
            Filing.File(Host, item, now);
        }
        Filing.HideTwins(Host, twins);

        ReloadThreads();
        DogEar.Show(Host, Overlay, $"Filed {row.Title}.", onUndo: () =>
        {
            foreach (var item in filed)
            {
                Filing.Unfile(Host, item.SourceId);
            }
            ReloadThreads();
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
    private void DeleteCorrespondence(ThreadRow row)
    {
        if (row.Items.Count == 0)
        {
            return;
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
    private LinearLayout? openActionRow;
    private List<TimelineItem> openItems = [];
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
    // was made.
    private readonly DeleteBuffer deleteBuffer = new();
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
        openActionRow = null;
        openItems = [];
        openMemberKeys = [];
        openIsGroup = false;
        openGroupKey = null;
        openBridgeConversationId = null;
        openSelection.Cancel();
        Invalidate();
        LoadOpenThread();
        ShowAnyProposedDate();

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
        openActionRow = null;
        openItems = [];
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

        // The way into Choose mode, and — once in it — the running count and an
        // All/None toggle over what the correspondence holds. Built once here and
        // repainted in place by BuildChooserRow, same as the channel-action row below.
        openChooserRow = new LinearLayout(Host) { Orientation = Orientation.Horizontal };
        openChooserRow.SetGravity(GravityFlags.CenterVertical);
        var chooserVertical = PaperTheme.Dp(Host, DesignTokens.Space.X3);
        openChooserRow.SetPadding(0, chooserVertical, 0, chooserVertical);
        column.AddView(openChooserRow, new LinearLayout.LayoutParams(
            ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.WrapContent));

        openListView = new ListView(Host);
        PaperUi.StylePaperList(Host, openListView);
        openListView.ItemLongClick += (_, e) =>
        {
            if (e.Position < 0 || e.Position >= openItems.Count)
            {
                return;
            }
            if (openSelection.IsActive)
            {
                // Already choosing — a long-press is just another pick.
                openSelection.Toggle(openItems[e.Position].SourceId);
                RefreshOpenView();
                return;
            }
            ShowItemActions(openItems[e.Position]);
        };

        // Email in a stream is a subject and a snippet; the message itself is its own page.
        // While choosing, a tap picks and nothing opens — the list is one control for as
        // long as the mode is on.
        openListView.ItemClick += (_, e) =>
        {
            if (e.Position < 0 || e.Position >= openItems.Count)
            {
                return;
            }
            if (openSelection.IsActive)
            {
                openSelection.Toggle(openItems[e.Position].SourceId);
                RefreshOpenView();
                return;
            }
            var tapped = openItems[e.Position];
            if (tapped.Kind != TimelineItemKind.Email)
            {
                return;
            }
            var reader = new Intent(Host, typeof(MailReaderActivity));
            reader.PutExtra(MailReaderActivity.ExtraSourceId, tapped.SourceId);
            Host.StartActivity(reader);
        };
        column.AddView(openListView, new LinearLayout.LayoutParams(
            ViewGroup.LayoutParams.MatchParent, 0) { Weight = 1 });

        openActionRow = new LinearLayout(Host) { Orientation = Orientation.Horizontal };
        var vertical = PaperTheme.Dp(Host, DesignTokens.Space.X4);
        openActionRow.SetPadding(0, vertical, 0, vertical);
        column.AddView(openActionRow, new LinearLayout.LayoutParams(
            ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.WrapContent));

        openView = column;
        BindOpenThread(null);
        return openView;
    }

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
            var gathered = new List<TimelineItem>();
            try
            {
                gathered.AddRange(CallLogReader.ReadAll(Host));
            }
            catch (Java.Lang.SecurityException)
            {
                HeadLog.Denied("READ_CALL_LOG");
            }
            try
            {
                if (TextSources.ReadsProvider(GmBridgeClient.Shared(Host).IsPaired))
                {
                    gathered.AddRange(SmsLogReader.ReadAll(Host));
                }
            }
            catch (Java.Lang.SecurityException)
            {
                HeadLog.Denied("READ_SMS");
            }

            ContactThread? thread = null;
            try
            {
                using var database = TimelineDatabase.Open(Host);
                gathered.AddRange(database.Cache.LoadAll());

                var visible = SpamStore.Load(Host).Filter(database.Hidden.Filter(gathered));
                var resolver = ContactAssociations.BuildResolver(Host, database.IdentityLinks);
                thread = new TimelineMerger().Merge(visible, resolver)
                    .FirstOrDefault(candidate => candidate.ContactKey == contactKey);

                if (thread is not null)
                {
                    // Opening a thread is seeing it: stamp read so it drops out of the
                    // inbox's unread section on return.
                    database.ReadState.MarkRead(thread.ContactKey, DateTimeOffset.Now);
                }
            }
            catch (Exception e)
            {
                Android.Util.Log.Warn("FocusPhoneComm", $"Timeline stores unavailable: {e}");
                PostDiagnostics.LogWarning("Timeline", "Timeline stores unavailable; using plain merge", e);
                thread = new TimelineMerger().Merge(gathered)
                    .FirstOrDefault(candidate => candidate.ContactKey == contactKey);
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

    private void BindOpenThread(ContactThread? thread)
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
        openGroupMembershipKnown = thread?.Items.Where(item => item.IsGroup)
            .All(item => GroupMembership.IsKnown(item.GroupId)) ?? false;
        openTitle = OpenThreadTitle(thread);

        // Hide anything the owner just deleted (still inside its undo window, single or
        // bulk — see the shared deleteBuffer's remarks).
        openItems = deleteBuffer.Filter(thread?.Items ?? []).ToList();
        // A pick whose item filed, deleted, or aged out from under it is not a pick
        // anymore — drop it rather than let the count and the fold disagree.
        openSelection.RetainKnown(openItems.Select(item => item.SourceId));
        // The conversation id to reply through the bridge (learned from the most
        // recent bridge-captured message in this thread).
        openBridgeConversationId =
            openItems.LastOrDefault(item => item.ExternalConversationId is not null)?.ExternalConversationId;

        if (openListView is not null)
        {
            openListView.Adapter = new PaperListAdapter(Host, BuildOpenRows(), openSelection.IsActive, url => LinkOpener.Open(Host, url));
        }

        // The shell reads Title fresh only on a render, so a rename mid-load (the contact
        // resolved, or a group's members changed) needs its own header repaint.
        if (Host is PostActivity postActivity)
        {
            postActivity.RefreshHeader();
        }

        BuildChooserRow();
        BuildActionRow();
    }

    // In a group the arrow does not say which member spoke, so the name leads.
    private string SenderPrefix(TimelineItem item)
    {
        if (!openIsGroup || item.Kind != TimelineItemKind.Message)
        {
            return "";
        }
        var sender = GroupSender.Label(item, key => ContactNameResolver.DisplayName(Host, key));
        return sender is null ? "" : sender + " · ";
    }

    private List<PaperListRow> BuildOpenRows() => openItems
        .Select(item => new PaperListRow(
            TimelineItemFormatter.Describe(item),
            SenderPrefix(item)
            + $"{(item.Incoming ? "←" : "→")} {RelativeTime.Format(item.TimestampUtc.LocalDateTime, DateTime.Now)}",
            Picked: openSelection.Contains(item.SourceId),
            Links: item.Kind != TimelineItemKind.Email))
        .ToList();

    // Repaints the list, the chooser row, and the channel-action row in place after a
    // local change that does not need a fresh read from the source — a pick, an
    // All/None toggle, ending the mode. LoadOpenThread re-reads calls/texts/cache, which
    // a mere selection change never needs.
    private void RefreshOpenView()
    {
        if (openListView is not null)
        {
            openListView.Adapter = new PaperListAdapter(Host, BuildOpenRows(), openSelection.IsActive, url => LinkOpener.Open(Host, url));
        }
        BuildChooserRow();
        BuildActionRow();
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
            openChooserRow.AddView(PaperUi.QuietButton(Host, "Choose", () =>
            {
                openSelection.Begin();
                RefreshOpenView();
            }));
            return;
        }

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
            foreach (var item in items)
            {
                Filing.Unfile(Host, item.SourceId);
            }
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
                    CommitDelete(item);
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

    private void BuildActionRow()
    {
        if (openActionRow is null)
        {
            return;
        }
        openActionRow.RemoveAllViews();
        if (openSelection.IsActive)
        {
            return; // Choosing takes over the row's job; the channel actions come back when it ends.
        }
        if (openIsGroup)
        {
            // A group has no single number to call or email, but it does have a group MMS
            // to reply into — the same recipient set every message in it already carries.
            // ParticipantAddresses (raw, country code intact) is what actually has to reach
            // each number; Participants is the normalized fallback for an older cached
            // thread that predates the raw-address column.
            var groupRecipients = openParticipantAddresses.Count > 0 ? openParticipantAddresses : openParticipants;
            if (groupRecipients.Count > 0 && openGroupMembershipKnown)
            {
                AddAction("Text", () => ShowGroupCompose(groupRecipients));
            }
            return;
        }

        var phone = openMemberKeys.FirstOrDefault(IsPhone) ?? (IsPhone(openContactKey!) ? openContactKey : null);
        var email = openMemberKeys.FirstOrDefault(IsEmail) ?? (IsEmail(openContactKey!) ? openContactKey : null);

        if (phone is not null)
        {
            AddAction("Call", () => PlaceCall(phone));
            AddAction("Text", () => SendText(phone));
        }
        if (email is not null)
        {
            AddAction("Email", () => EmailComposeDialog.Show(Host, email, openTitle));
        }
    }

    private void AddAction(string label, Action onClick)
    {
        var button = PaperUi.SecondaryButton(Host, label, onClick);
        openActionRow!.AddView(button, new LinearLayout.LayoutParams(0, ViewGroup.LayoutParams.WrapContent)
        {
            Weight = 1,
            MarginEnd = PaperTheme.Dp(Host, DesignTokens.Space.X3),
        });
    }

    // Long-press: what can be done to this one message. The shared action card rather than
    // a dialog — §7 makes the card the app's only overflow, and it is never a confirm
    // step: everything here does something, and the destructive things are undone from the
    // corner rather than asked about first.
    private void ShowItemActions(TimelineItem item)
    {
        var actions = new List<CardAction>();

        var phone = openMemberKeys.FirstOrDefault(IsPhone) ?? (IsPhone(openContactKey!) ? openContactKey : null);
        if (phone is not null && !openIsGroup)
        {
            actions.Add(new CardAction("Call back", () => PlaceCall(phone)));
            actions.Add(new CardAction("Text back", () => SendText(phone), Lead: true));
        }
        else if (openIsGroup && openParticipants.Count > 0 && openGroupMembershipKnown)
        {
            var groupRecipients = openParticipantAddresses.Count > 0 ? openParticipantAddresses : openParticipants;
            actions.Add(new CardAction("Text back", () => ShowGroupCompose(groupRecipients), Lead: true));
        }

        var email = openMemberKeys.FirstOrDefault(IsEmail) ?? (IsEmail(openContactKey!) ? openContactKey : null);
        if (item.Kind == TimelineItemKind.Email && email is not null)
        {
            actions.Add(new CardAction("Reply", () => EmailComposeDialog.Show(
                Host, email, openTitle, ReplySubject(item.Subject), item.MessageId),
                Lead: true));
        }

        if (item.Kind == TimelineItemKind.Call && phone is not null)
        {
            actions.Add(new CardAction("Write a note on this call", () => WriteCallNote(phone)));
        }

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
            foreach (var item in filed)
            {
                Filing.Unfile(Host, item.SourceId);
            }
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

    // Performs the irreversible, channel-specific delete once the undo window closes.
    private void CommitDelete(TimelineItem item)
    {
        Task.Run(() =>
        {
            try
            {
                switch (item.Kind)
                {
                    case TimelineItemKind.Email:
                        DeleteEmail(item);
                        break;
                    case TimelineItemKind.Call:
                    case TimelineItemKind.Voicemail:
                        DeleteCallOrVoicemail(item);
                        break;
                    default:
                        DeleteText(item);
                        break;
                }
            }
            catch (Exception e)
            {
                Android.Util.Log.Warn("FocusPhoneComm", $"Delete of {item.Kind}:{item.SourceId} failed: {e}");
                PostDiagnostics.LogWarning("Delete", $"Delete of {item.Kind}:{item.SourceId} failed", e);
            }
        });
    }

    private void DeleteEmail(TimelineItem item)
    {
        var account = new AccountStore(Host);
        if (item.MessageId is not null)
        {
            switch (MailRoute.Choose(VoiceGoogleAccount.IsSignedIn, account.IsConfigured))
            {
                case MailTransport.GmailApi:
                    // A real trash, recoverable for 30 days — the same delete the Gmail app
                    // performs, rather than IMAP's move into a folder that happens to be named
                    // Trash. This is what makes filing safe enough to be a first-class verb.
                    MailAccess.Api(Host, account).TrashAsync(item.MessageId).GetAwaiter().GetResult();
                    break;
                case MailTransport.AppPassword:
                    new GmailClient(account.GmailAddress!, account.GmailAppPassword!)
                        .DeleteAsync(item.MessageId).GetAwaiter().GetResult();
                    break;
            }
        }
        using var database = TimelineDatabase.Open(Host);
        database.Cache.Delete(item.Kind, item.SourceId);
    }

    // Deleting a text for real depends on where it came from, and the routing is decided
    // by pure tested logic rather than here. A bridge message is deleted in Google Messages;
    // a provider row only while Post itself holds the texting role.
    private void DeleteText(TimelineItem item)
    {
        var holdsRole = SmsRoleAccess.Status(Host) == SmsRoleStatus.Held;
        switch (TextDelete.Choose(item.SourceId, holdsRole, GmBridgeClient.Shared(Host).IsConnected))
        {
            case TextDeletePath.SmsProvider:
                DeleteProviderRow(Android.Provider.Telephony.Sms.ContentUri!, item, "sms:");
                return;
            case TextDeletePath.MmsProvider:
                DeleteProviderRow(Android.Provider.Telephony.Mms.ContentUri!, item, "mms:");
                return;
            case TextDeletePath.Bridge:
                // Off the UI thread (it is a network call); gone from Post either way at once.
                var messageId = item.SourceId["gm:".Length..];
                HideLocally(item);
                var bridge = GmBridgeClient.Shared(Host);
                Task.Run(() =>
                {
                    if (!messageId.Contains(':') && bridge.TryDelete(messageId) != BridgeDeleteResult.Deleted)
                    {
                        PostDiagnostics.LogWarning("Bridge", "A message was hidden here but could not be deleted in Google Messages");
                    }
                });
                return;
        }

        HideLocally(item);
    }

    // Removes the row the timeline item came from. The provider is the phone's own record
    // of the owner's texts, so this is the delete that actually means something — every
    // other app that reads it sees the message gone too.
    private void DeleteProviderRow(Android.Net.Uri contentUri, TimelineItem item, string prefix)
    {
        var rowId = item.SourceId[prefix.Length..];
        Host.ContentResolver!.Delete(contentUri, "_id = ?", [rowId]);
        using var database = TimelineDatabase.Open(Host);
        database.Cache.Delete(item.Kind, item.SourceId);
    }

    private void DeleteCallOrVoicemail(TimelineItem item)
    {
        if (item.SourceId.All(char.IsAsciiDigit))
        {
            // A live call-log row: remove it at the source (needs WRITE_CALL_LOG).
            // "_id" is the stable BaseColumns row-id name for the call-log provider.
            Host.ContentResolver!.Delete(Android.Provider.CallLog.Calls.ContentUri!,
                "_id = ?", [item.SourceId]);
        }
        using var database = TimelineDatabase.Open(Host);
        database.Cache.Delete(item.Kind, item.SourceId);
    }

    private void HideLocally(TimelineItem item)
    {
        using var database = TimelineDatabase.Open(Host);
        database.Hidden.Hide(item.Kind, item.SourceId);
        database.Cache.Delete(item.Kind, item.SourceId);
    }

    private void PlaceCall(string number) =>
        Host.StartActivity(new Intent(Intent.ActionCall, Android.Net.Uri.Parse($"tel:{number}")));

    // Every text — a reply, a first message, a group — is composed and sent here, inside
    // Post: through Google Messages over the bridge first (RCS, full-quality pictures, groups),
    // a plain text through the phone when the bridge is down, and otherwise the reason, in
    // place. The owner is never handed to another app to reply.
    private void SendText(string number) => ComposeText([number], openBridgeConversationId);

    private void ShowGroupCompose(IReadOnlyList<string> recipients) => ComposeText(recipients, openBridgeConversationId);

    private bool CanSendSms =>
        AndroidX.Core.Content.ContextCompat.CheckSelfPermission(Host, Android.Manifest.Permission.SendSms)
            == Android.Content.PM.Permission.Granted;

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

    private void DeliverText(IReadOnlyList<string> recipients, string? conversationId, string text)
    {
        var bridge = GmBridgeClient.Shared(Host);
        var canSendSms = CanSendSms;
        var sending = TapWatch.Action(PostKeyActions.SendSms, TimeSpan.FromSeconds(60));
        Task.Run(() =>
        {
            if (TextSend.Choose(bridge.IsConnected, canSendSms) == TextSendPath.Bridge)
            {
                var target = conversationId ?? bridge.FindOrStartConversation(recipients);
                if (target is not null && bridge.TrySend(target, text))
                {
                    sending.Succeeded();
                    Host.RunOnUiThread(AfterSend);
                    return;
                }
            }
            // The bridge is down or refused it: a plain text through the phone, if that can go.
            Host.RunOnUiThread(() => SendWithoutBridge(recipients, text, canSendSms, sending));
        });
    }

    private void SendWithoutBridge(IReadOnlyList<string> recipients, string text, bool canSendSms, Storyworthtelling.Diagnostics.KeyAction sending)
    {
        if (!canSendSms)
        {
            sending.Failed("no bridge and no SEND_SMS permission");
            NotSent(TextSend.UnavailableReason);
            return;
        }
        if (recipients.Count > 1)
        {
            // A group without the bridge is one MMS to everyone, never N separate texts.
            sending.Succeeded();
            SendGroupMms(recipients, text, media: []);
            return;
        }
        try
        {
            SmsSender.Send(Host, recipients[0], text, sending);
            AfterSend();
        }
        catch (Exception e)
        {
            sending.Failed($"{e.GetType().Name}: {e.Message}");
            PostDiagnostics.LogWarning("Sms", "Sending a text failed", e);
            NotSent("Google Messages couldn’t be reached, and the phone couldn’t send it as a plain text either. Try again in a moment.");
        }
    }

    private void AfterSend()
    {
        Syncs.After(Host, PostAction.Sent);
        LoadOpenThread();
        // The bridge reports the sent message back a moment later; show it when it lands.
        deleteHandler.PostDelayed(LoadOpenThread, 2500);
    }

    private void NotSent(string detail) =>
        DogEar.ShowNotices(Host, Overlay, [new DogEar.Notice("That text didn’t go out.", detail, PaperTheme.ProblemMark)]);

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

    // The send itself is fire-and-forget from here: SmsManager.SendMultimediaMessage is
    // asynchronous, so there is nothing left to confirm by the time this returns — a
    // failure surfaces later via PendingMmsSendFailureStore, checked on the next resume,
    // not from this call site.
    private void SendGroupMms(IReadOnlyList<string> recipients, string? text, IReadOnlyList<MmsOutboundPart> media)
    {
        // An MMS can sit on the network for a minute or more before the platform answers.
        var sending = TapWatch.Action(PostKeyActions.SendMms, TimeSpan.FromMinutes(3));
        try
        {
            MmsSender.Send(Host, recipients, text, media, sending);
            Syncs.After(Host, PostAction.Sent);
        }
        catch (MmsAttachmentTooLargeException e)
        {
            sending.Failed("the attachment is too large to send");
            PostDiagnostics.LogWarning("Mms", "Refused an oversized attachment", e);
            DogEar.ShowNotices(Host, Overlay,
            [
                new DogEar.Notice("That attachment is too large to send.",
                    "It never reached the carrier — pick a smaller photo or video, or trim the clip first.",
                    PaperTheme.ProblemMark),
            ]);
        }
        catch (Exception e)
        {
            sending.Failed($"{e.GetType().Name}: {e.Message}");
            Android.Util.Log.Warn("Post", $"Group MMS send failed: {e}");
            PostDiagnostics.LogWarning("Mms", "Sending a group text failed", e);
            DogEar.ShowNotices(Host, Overlay,
            [
                new DogEar.Notice("That text didn’t go out.",
                    "It stopped before it went anywhere. Try again.",
                    PaperTheme.ProblemMark),
            ]);
        }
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
        var bridge = GmBridgeClient.Shared(Host);
        Task.Run(() =>
        {
            if (bridge.IsConnected)
            {
                var target = conversationId ?? bridge.FindOrStartConversation(recipients);
                if (target is not null && bridge.TrySendMedia(target, bytes, fileName, mime))
                {
                    Host.RunOnUiThread(AfterSend);
                    return;
                }
            }
            // Without the bridge a picture is an MMS, to one person or to the whole group.
            Host.RunOnUiThread(() => SendGroupMms(recipients, text: null, media: [new MmsOutboundPart(fileName, mime, bytes)]));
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

    private static bool IsPhone(string key) => key.Length > 0 && key.All(char.IsAsciiDigit);

    private static bool IsEmail(string key) => key.Contains('@');
}
