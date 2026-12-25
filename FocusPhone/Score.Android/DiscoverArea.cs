using Codex.Domain.Design;
using Android.Views;
using Codex.Domain.Audio;
using Codex.Domain.Music;
using Codex.Infrastructure.Music;
using Codex.Infrastructure.Podcasts;
using Codex.Ui;
using Codex.Ui.Http;
using Storyworthtelling.Materials;

namespace Score;

/// <summary>
/// Discover: the week's pile (the owner's approved "Discover" board, Dec 2026), then the two searches and the
/// Listening Genius control with its honest data note, below it (owner's ruling).
///
/// The pile is one pick at a time with the rest visibly under it — not a list. Its covers are found for things the
/// owner does not have (<see cref="PileCovers"/>); the bar deals with the top one: <b>Not for me</b> strikes it,
/// <b>Later</b> keeps it for next week's pile, and <b>Listen</b> auditions it (a show is followed), each undone
/// from the dog-ear. Two rules hold: <b>Discover never touches your queues</b> — Listen auditions, leaving the
/// assembled music queue where it was — and <b>Friday replaces Friday</b>, except what Later kept.
///
/// "Find a podcast" finds a show the owner has never heard of, the half of search that does not wait on a streaming
/// provider; "Find a track" auditions a TIDAL track, hidden behind a quiet note until the owner has signed in.
/// </summary>
public sealed class DiscoverArea : ScoreArea
{
    private readonly MusicLibrary library;
    private readonly FridayPicksStore picksStore;
    private readonly IPodcastSearch search = new PodcastSearchClient(
        HeadHttp.Shared, line => HeadLog.Warn("Podcasts", line));
    private readonly SubscriptionStore subscriptionStore;

    // The dealer's note. One line per record, composed in the owner's voice and kept
    // for as long as the crate is — a note is worth having, not worth paying for
    // twice because a chevron went forward and back.
    private readonly Codex.Ui.Voice.VoiceGreeting voice;
    private readonly Dictionary<string, string> notes = [];

    private readonly PileCovers covers;
    private DiscoveryPile? pile;
    private string? pileKey;
    private string? actionStatus;
    private string query = string.Empty;
    private string? searchStatus;
    private IReadOnlyList<PodcastSearchResult> results = [];

    private string trackQuery = string.Empty;
    private string? trackSearchStatus;
    private IReadOnlyList<Track> trackResults = [];

    public DiscoverArea(Activity host, MusicLibrary library) : base(host)
    {
        this.library = library;
        picksStore = new FridayPicksStore(host);
        subscriptionStore = new SubscriptionStore(host);
        covers = new PileCovers(host);
        voice = new Codex.Ui.Voice.VoiceGreeting(
            new Score.Google.DeviceAccountTokenProvider().GetAccessToken, "Score",
            Path.Combine(host.FilesDir!.AbsolutePath, "voice-seats.json"));
        library.Changed += Invalidate;
    }

    public override BinderArea Tab => new("Discover", TabGlyphs.Compass, PaperTheme.PositiveMark, PaperTheme.PositiveFill);

    public override bool GoBack()
    {
        // A search replaced the crate, so leaving it is coming back up a level.
        if (results.Count > 0 || query.Length > 0)
        {
            ClearSearch();
            return true;
        }

        if (trackResults.Count > 0 || trackQuery.Length > 0)
        {
            ClearTrackSearch();
            return true;
        }

        return false;
    }

    /// <summary>
    /// The hourly voice line, suppressed whenever the crate's own note is showing.
    ///
    /// The original decision here (kept in git history) was to carry both — the mockups had
    /// settled the voice seat on Music and Podcasts only, reasoning that one pick at a time means
    /// one line of calligraphy, and Discover was a deliberate exception to that. On-device it
    /// read as too much, especially at the calligraphy hand's size: two authorial voices stacked
    /// on one screen. Suppressing the greeting specifically when a crate note has something to
    /// show (the same condition <see cref="BuildNote"/> uses to render it) keeps the exception
    /// narrow — an empty crate, or one still composing its note, still gets the hourly line.
    /// </summary>
    public override bool ShowsVoice =>
        results.Count == 0 && trackResults.Count == 0 && !CrateHasVisibleNote();

    private bool CrateHasVisibleNote() =>
        pile?.Current is { } current && notes.TryGetValue(current.Id, out var line) && !string.IsNullOrEmpty(line);

    public override View BuildView()
    {
        // The pile first, as the board has it; the searches and the Listening Genius switch below it (owner's ruling).
        var layout = new LinearLayout(Host) { Orientation = Orientation.Vertical };
        Section(layout, BuildPile());
        layout.AddView(Rule(), new LinearLayout.LayoutParams(
            ViewGroup.LayoutParams.MatchParent, PaperTheme.Dp(Host, 1))
        {
            BottomMargin = PaperTheme.Dp(Host, DesignTokens.Space.X6),
        });
        Section(layout, BuildSearch());
        if (results.Count > 0)
        {
            Section(layout, BuildResults());
        }

        Section(layout, BuildTrackSearch());
        if (trackResults.Count > 0)
        {
            Section(layout, BuildTrackResults());
        }

        Section(layout, BuildGenius());

        // Score paper under the pile (the approved board); the covers and the slip lie on it.
        var scroll = new ScrollView(Host) { Background = new ScorePaperGround(Host) };
        scroll.AddView(layout);
        return scroll;
    }

    /// <summary>The board's quiet line under the rule, while there is a pile.</summary>
    public override string? HeaderLine => pile is { IsGoneThrough: false } shown && shown.Picks.Count > 0
        ? PileWords.Header([.. shown.Picks.Select(pick => pick.Kind)], shown.AnyNew)
        : null;

    // Two search fields, a crate and a disclosure stacked with no air between them is
    // what made this screen read as squeezed. §5's rhythm, applied once per section
    // rather than left to whatever each block happened to pad itself with.
    private void Section(LinearLayout layout, View view) =>
        layout.AddView(view, new LinearLayout.LayoutParams(
            ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.WrapContent)
        {
            BottomMargin = PaperTheme.Dp(Host, DesignTokens.Space.X6),
        });

    // A plain hairline between the podcast search and whatever sits below it (the crate, or its
    // search results) — search and the crate are two different shapes (literal-and-open-ended
    // vs. curated-and-finite, per the class remarks) and used to read as one flowing block with
    // nothing marking where one ends and the other begins.
    private View Rule()
    {
        var rule = new View(Host);
        rule.SetBackgroundColor(PaperTheme.Hairline);
        return rule;
    }

    private View BuildSearch()
    {
        var column = new LinearLayout(Host) { Orientation = Orientation.Vertical };

        var row = new LinearLayout(Host) { Orientation = Orientation.Horizontal };
        row.SetGravity(GravityFlags.CenterVertical);

        var field = PaperUi.Field(Host, "Find a podcast");
        field.Text = query;
        field.TextChanged += (_, _) => query = field.Text ?? string.Empty;
        row.AddView(field, new LinearLayout.LayoutParams(
            0, ViewGroup.LayoutParams.WrapContent) { Weight = 1 });

        // A button rather than a live filter: this one leaves the phone, and running
        // it per keystroke would be a request a letter.
        row.AddView(PaperUi.QuietButton(Host, "Search", () => _ = SearchAsync()));
        if (results.Count > 0 || query.Length > 0)
        {
            row.AddView(PaperUi.QuietButton(Host, "Clear", ClearSearch));
        }

        column.AddView(row);
        if (!string.IsNullOrEmpty(searchStatus))
        {
            column.AddView(PaperUi.Secondary(Host, searchStatus));
        }

        return column;
    }

    private async Task SearchAsync()
    {
        var asked = query.Trim();
        if (asked.Length == 0)
        {
            return;
        }

        searchStatus = "Looking…"; // §6: loading is a sentence
        results = [];
        Invalidate();

        var found = await search.SearchAsync(asked, CancellationToken.None);
        results = found;
        searchStatus = found.Count == 0 ? $"No shows found for \u201c{asked}\u201d." : null;
        Invalidate();
    }

    private void ClearSearch()
    {
        query = string.Empty;
        searchStatus = null;
        results = [];
        Invalidate();
    }

    private View BuildResults()
    {
        var subscribed = subscriptionStore.Load().Select(feed => feed.FeedUrl).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var rows = results
            .Select(show => new PaperListRow(
                show.Title,
                subscribed.Contains(show.FeedUrl) ? "Following" : show.Author))
            .ToList();

        return PaperUi.List(Host, rows, position => Subscribe(results[position]));
    }

    // Subscribing is an inline state change — the row says Following and the shelf has
    // it on its next refresh. Undo-first, because a mis-tapped row is the only way
    // this can be wrong.
    private void Subscribe(PodcastSearchResult show)
    {
        var subscriptions = new SubscriptionList(subscriptionStore.Load());
        if (subscriptions.Ordered.Any(feed =>
            string.Equals(feed.FeedUrl, show.FeedUrl, StringComparison.OrdinalIgnoreCase)))
        {
            return;
        }

        subscriptions.Add(show.FeedUrl, show.Title, DateTimeOffset.UtcNow);
        subscriptionStore.Save(subscriptions.Export());
        Invalidate();

        DogEar.Show(Host, Overlay, $"Following {show.Title}.", onUndo: () =>
        {
            var current = new SubscriptionList(subscriptionStore.Load());
            current.Remove(show.FeedUrl);
            subscriptionStore.Save(current.Export());
            Invalidate();
        });
    }

    // Signed-out is the default state on every fresh install (Settings' Sign in to
    // TIDAL row), so this checks the same local store that gates
    // PlaybackService.BuildTidalSessionAsync rather than assuming a search is safe to
    // attempt.
    private View BuildTrackSearch()
    {
        if (new TidalAccountStore(Host).Load() is null)
        {
            return PaperUi.Secondary(Host, "Sign in to TIDAL in Settings to search the music catalog.");
        }

        var column = new LinearLayout(Host) { Orientation = Orientation.Vertical };

        var row = new LinearLayout(Host) { Orientation = Orientation.Horizontal };
        row.SetGravity(GravityFlags.CenterVertical);

        var field = PaperUi.Field(Host, "Find a track");
        field.Text = trackQuery;
        field.TextChanged += (_, _) => trackQuery = field.Text ?? string.Empty;
        row.AddView(field, new LinearLayout.LayoutParams(
            0, ViewGroup.LayoutParams.WrapContent) { Weight = 1 });

        row.AddView(PaperUi.QuietButton(Host, "Search", () => _ = SearchTracksAsync()));
        if (trackResults.Count > 0 || trackQuery.Length > 0)
        {
            row.AddView(PaperUi.QuietButton(Host, "Clear", ClearTrackSearch));
        }

        column.AddView(row);
        if (!string.IsNullOrEmpty(trackSearchStatus))
        {
            column.AddView(PaperUi.Secondary(Host, trackSearchStatus));
        }

        return column;
    }

    private async Task SearchTracksAsync()
    {
        var asked = trackQuery.Trim();
        if (asked.Length == 0)
        {
            return;
        }

        trackSearchStatus = "Looking…"; // §6: loading is a sentence
        trackResults = [];
        Invalidate();

        var token = await new TidalAccessTokenProvider(Host).RefreshAsync(CancellationToken.None);
        if (token.Status != TidalTokenPollStatus.Success || token.AccessToken is not { Length: > 0 } accessToken)
        {
            trackSearchStatus = "Couldn’t reach TIDAL. Try again in a moment.";
            Invalidate();
            return;
        }

        var found = await new TidalCatalogClient(HeadHttp.Shared)
            .SearchAsync(accessToken, asked, MusicLibrary.TidalCountryCode, CancellationToken.None);
        trackResults = found;
        trackSearchStatus = found.Count == 0 ? $"No tracks found for “{asked}”." : null;
        Invalidate();
    }

    private void ClearTrackSearch()
    {
        trackQuery = string.Empty;
        trackSearchStatus = null;
        trackResults = [];
        Invalidate();
    }

    private View BuildTrackResults()
    {
        var rows = trackResults
            .Select(track => new PaperListRow(track.DisplayTitle, $"{track.DisplayArtist} — {track.DisplayAlbum}"))
            .ToList();

        // Tap plays — the same audition-without-filing rule the crate's own Play
        // follows (see the class remarks), so trying a search result can never cost
        // the queue already assembled. Long-press is the one place a result actually
        // joins the library, matching MusicArea's own long-press-for-actions
        // convention (§9 bans a kebab menu) rather than inventing a second gesture.
        return PaperUi.List(Host, rows,
            position => library.Audition(trackResults[position]),
            position => ShowTrackSearchActions(trackResults[position]));
    }

    private void ShowTrackSearchActions(Track track)
    {
        var saved = library.IsTrackSaved(track.Id);
        var action = saved
            ? new CardAction("Remove from library", () => RemoveSaved(track))
            : new CardAction("Save to library", () => Save(track), Lead: true);
        ActionCard.Show(Host, Overlay, track.DisplayTitle, track.DisplayArtist, action);
    }

    // Inline state change (§7): the library reloads and the crate/results redraw —
    // no toast, no confirmation. Undo-first for the one irreversible-feeling half of
    // this (losing the save), the same as Subscribe's own undo bar above.
    private void Save(Track track)
    {
        library.SaveTrack(track);
        DogEar.Show(Host, Overlay, $"Saved {track.DisplayTitle}.", onUndo: () => library.RemoveSavedTrack(track.Id));
    }

    private void RemoveSaved(Track track)
    {
        library.RemoveSavedTrack(track.Id);
        DogEar.Show(Host, Overlay, $"Removed {track.DisplayTitle}.", onUndo: () => library.SaveTrack(track));
    }

    /// <summary>
    /// The week's pile (the approved "Discover" board): the top pick's cover taped on big over the few under it, its
    /// name, who made it and what it holds, the reason it was picked on a slip, and how many are left. A tap on the
    /// top cover lays it at the bottom; its long press saves it to the library. The bar deals with it.
    /// </summary>
    private View BuildPile()
    {
        var pile = CurrentPile();
        if (pile is null)
        {
            return PaperUi.EmptyState(Host, EmptyCrateMessage());
        }

        if (pile.Current is not { } current)
        {
            return PaperUi.EmptyState(Host, PileWords.GoneThrough(pile.Held.Count));
        }

        var column = new LinearLayout(Host) { Orientation = Orientation.Vertical };
        column.AddView(BuildCovers(pile, current));

        var title = PaperUi.Title(Host, current.Title);
        title.SetPadding(0, PaperTheme.Dp(Host, DesignTokens.Space.X3), 0, 0);
        column.AddView(title);

        var line = PileWords.Line(current.Subtitle, current.Kind, covers.Find(current.Id),
            DateOnly.FromDateTime(DateTime.Now));
        if (line.Length > 0)
        {
            column.AddView(PaperUi.Secondary(Host, line));
        }

        if (!string.IsNullOrWhiteSpace(current.Why))
        {
            column.AddView(BuildSlip(current.Why), new LinearLayout.LayoutParams(
                ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.WrapContent)
            {
                TopMargin = PaperTheme.Dp(Host, DesignTokens.Space.X3),
            });
        }

        column.AddView(BuildNote(current));

        var left = PaperUi.Secondary(Host, PileWords.Remaining(pile.Remaining, pile.RemainingNew));
        left.SetPadding(0, PaperTheme.Dp(Host, DesignTokens.Space.X3), 0, 0);
        column.AddView(left);
        if (!string.IsNullOrEmpty(actionStatus))
        {
            column.AddView(PaperUi.Secondary(Host, actionStatus));
        }

        return column;
    }

    // The pile as the board laid it: the covers under, nearest last so it lies on the others, then the top one taped.
    private View BuildCovers(DiscoveryPile pile, CratePick current)
    {
        var page = new ClippingPage(Host, PileLayout.HeightDp);
        var overhang = TapedClipping.Overhang(Host);
        var under = pile.Under();
        for (var at = under.Count - 1; at >= 0; at--)
        {
            var index = at;
            var pick = under[index];
            var sleeve = new TapedClipping(Host, pick.Id, taped: false, tilt: PileLayout.Under(under.Count, 1)[index].Tilt);
            sleeve.Window.SetArtwork(CoverCache.Get(covers.FileOf(pick.Id), PaperTheme.Dp(Host, PileCoverDp)));
            sleeve.ImportantForAccessibility = ImportantForAccessibility.No;
            page.Add(sleeve, width => PileLayout.Under(under.Count, width)[index], overhang);
        }

        var top = new TapedClipping(Host, current.Id, taped: true, acrossTheTop: true, tilt: PileLayout.Top(1).Tilt);
        top.Window.SetArtwork(CoverCache.Get(covers.FileOf(current.Id), PaperTheme.Dp(Host, PileCoverDp)));
        top.Clickable = true;
        top.LongClickable = true;
        top.ContentDescription = $"{current.Title}, the cover";
        top.Click += (_, _) => LayAtTheBottom();
        top.LongClick += (_, _) => ShowPickActions(current);
        PaperUi.NameLongPress(top, "Save to your library");
        page.Add(top, PileLayout.Top, overhang);
        if (!current.New)
        {
            return page;
        }

        // New from the owner's artists (the Score card's board 2): a New slip pressed on the top cover's corner.
        var framed = new FrameLayout(Host);
        framed.AddView(page);
        framed.AddView(BuildNewSlip(), new FrameLayout.LayoutParams(
            ViewGroup.LayoutParams.WrapContent, ViewGroup.LayoutParams.WrapContent, GravityFlags.Top | GravityFlags.End)
        {
            TopMargin = PaperTheme.Dp(Host, DesignTokens.Space.X8),
            RightMargin = PaperTheme.Dp(Host, DesignTokens.Space.X4),
        });
        return framed;
    }

    private View BuildNewSlip()
    {
        var slip = PaperUi.Label(Host, "New");
        slip.Typeface = PaperTheme.SansSemibold(Host);
        slip.SetTextColor(PaperTheme.Ink);
        slip.Background = PaperUi.Tag(Host, Tab.Hue);
        var x = PaperTheme.Dp(Host, DesignTokens.Space.X2);
        var y = PaperTheme.Dp(Host, DesignTokens.Space.X1);
        slip.SetPadding(x, y, x, y);
        slip.Rotation = NewSlipTilt;
        slip.Elevation = PaperTheme.Dp(Host, DesignTokens.Space.X1);
        slip.ContentDescription = "New from an artist in your library";
        return slip;
    }

    private const float NewSlipTilt = 6f;

    private const int PileCoverDp = 240;

    // The reason it was picked, on a slip of card laid a little crooked under the cover, as the board has it.
    private View BuildSlip(string why)
    {
        var slip = new LinearLayout(Host) { Orientation = Orientation.Vertical };
        var x = PaperTheme.Dp(Host, DesignTokens.Space.X3);
        var y = PaperTheme.Dp(Host, DesignTokens.Space.X2);
        slip.SetPadding(x, y, x, y);
        slip.SetBackgroundColor(PaperTheme.PaperBright);
        slip.Elevation = PaperTheme.Dp(Host, DesignTokens.Space.X1) / 2f;
        slip.Rotation = SlipTilt;
        slip.AddView(PaperUi.Body(Host, why));
        return slip;
    }

    private const float SlipTilt = 0.6f;

    /// <summary>
    /// One line about this record, in the owner's hand, under the slip.
    ///
    /// Hidden until there is a line — no profile, no key, or a call that failed leaves the pile exactly as it was,
    /// which is the same bargain every other voiced surface in the suite takes.
    /// </summary>
    private View BuildNote(CratePick pick)
    {
        var known = notes.TryGetValue(pick.Id, out var line);
        var view = PaperUi.Voice(Host, line ?? string.Empty);
        view.Visibility = string.IsNullOrEmpty(line) ? ViewStates.Gone : ViewStates.Visible;
        if (!known)
        {
            _ = ComposeNoteAsync(pick);
        }

        return view;
    }

    private async Task ComposeNoteAsync(CratePick pick)
    {
        // Claimed before the call, so a pick laid at the bottom and back cannot start the same one twice.
        notes[pick.Id] = string.Empty;

        // Grounded in the recommender's own reason for the pick, so the note has something real to say.
        var context = string.IsNullOrWhiteSpace(pick.Why)
            ? $"{pick.Title} by {pick.Subtitle}"
            : $"{pick.Title} by {pick.Subtitle} — the reason it was picked: {pick.Why}";

        var line = await voice.ComposeAsync(
            Storyworthtelling.CallSheet.CallSheet.For("Score", "crate-note"), context, CancellationToken.None);
        if (string.IsNullOrWhiteSpace(line))
        {
            return;
        }

        notes[pick.Id] = line;
        if (pile?.Current?.Id == pick.Id)
        {
            Invalidate();
        }
    }

    // The pile, rebuilt only when the week's picks themselves change, so laying one at the bottom survives a redraw.
    private DiscoveryPile? CurrentPile()
    {
        var recommendations = ResolvePicks();
        if (recommendations.Count == 0)
        {
            pile = null;
            return null;
        }

        var key = string.Join("|", recommendations.Select(Discoveries.Key));
        if (pile is null || pileKey != key)
        {
            pile = new DiscoveryPile(
                [.. recommendations.Select(pick => new CratePick(
                    Discoveries.Key(pick), pick.Title, pick.Artist, Why: pick.Why, Kind: pick.Kind, New: pick.FromYourArtist))],
                picksStore.Vetoed, picksStore.Held);
            pileKey = key;
            covers.Fill(recommendations, () => Host.RunOnUiThread(Invalidate));
        }

        return pile;
    }

    public override View? BuildBottomBar()
    {
        if (pile?.Current is not { } current)
        {
            return null;
        }

        return PaperUi.BottomBar(Host,
            PaperUi.SecondaryButton(Host, "Not for me", PassOn),
            PaperUi.SecondaryButton(Host, "Later", Later),
            PaperUi.PrimaryButton(Host, PileWords.Primary(current.Kind), () => _ = ListenAsync(current)));
    }

    private void LayAtTheBottom()
    {
        pile?.ToTheBottom();
        actionStatus = null; // belonged to the pick just laid down
        Invalidate();
    }

    // Not for me strikes it; the strike is written at once, since a strike lost to the app being killed is not one
    // the owner took back. The dog-ear's Undo puts it back on top.
    private void PassOn()
    {
        if (pile?.PassOn() is not { } passed)
        {
            return;
        }

        actionStatus = null;
        picksStore.Vetoed = pile.Vetoed;
        Invalidate();
        DogEar.Show(Host, Overlay, $"Passed on {passed.Title}.", onUndo: () => TakeBack(passed));
    }

    // Later keeps it for next week's pile (owner's ruling, Dec 2026).
    private void Later()
    {
        if (pile?.Later() is not { } kept)
        {
            return;
        }

        actionStatus = null;
        picksStore.Held = pile.Held;
        Invalidate();
        DogEar.Show(Host, Overlay, $"Kept {kept.Title} for next week.", onUndo: () => TakeBack(kept));
    }

    private void TakeBack(CratePick pick)
    {
        if (pile is null)
        {
            return;
        }

        pile.Undo(pick.Id);
        picksStore.Vetoed = pile.Vetoed;
        picksStore.Held = pile.Held;
        Invalidate();
    }

    private void ShowPickActions(CratePick pick)
    {
        var action = pick.Kind == DiscoveryKind.Podcast
            ? new CardAction("Follow the show", () => _ = SubscribeToPickAsync(pick), Lead: true)
            : new CardAction("Save to your library", () => _ = AddToLibraryAsync(pick), Lead: true);
        ActionCard.Show(Host, Overlay, pick.Title, pick.Subtitle, action);
    }

    // Add to library: a show subscribes exactly as a podcast search result does; a song asks
    // whether the owner wants just the song or its whole album; an album pick adds the album.
    private async Task AddToLibraryAsync(CratePick current)
    {
        switch (current.Kind)
        {
            case DiscoveryKind.Podcast:
                await SubscribeToPickAsync(current);
                break;
            case DiscoveryKind.Album:
                await AddAlbumPickAsync(current);
                break;
            default:
                await AddSongPickAsync(current);
                break;
        }
    }

    // A TIDAL access token, or null with the reason already on screen. Every add path asks for
    // one, so the signed-out and unreachable messages live in one place.
    private async Task<string?> TidalTokenAsync()
    {
        if (new TidalAccountStore(Host).Load() is null)
        {
            actionStatus = "Sign in to TIDAL in Settings to add this.";
            Invalidate();
            return null;
        }

        var token = await new TidalAccessTokenProvider(Host).RefreshAsync(CancellationToken.None);
        if (token.Status != TidalTokenPollStatus.Success || token.AccessToken is not { Length: > 0 } accessToken)
        {
            actionStatus = "Couldn’t reach TIDAL. Try again in a moment.";
            Invalidate();
            return null;
        }

        return accessToken;
    }

    private async Task AddSongPickAsync(CratePick pick)
    {
        var accessToken = await TidalTokenAsync();
        if (accessToken is null)
        {
            return;
        }

        var found = await new TidalCatalogClient(HeadHttp.Shared)
            .SearchAsync(accessToken, $"{pick.Subtitle} {pick.Title}", MusicLibrary.TidalCountryCode, CancellationToken.None);
        if (found.Count == 0)
        {
            actionStatus = $"Couldn’t find “{pick.Title}” on TIDAL.";
            Invalidate();
            return;
        }

        var track = found[0];
        actionStatus = null;

        // A song with no album of its own has nothing to choose between.
        if (string.IsNullOrWhiteSpace(track.AlbumName))
        {
            AddTracks([track], $"Saved {track.DisplayTitle}.");
            return;
        }

        ActionCard.Show(Host, Overlay, track.DisplayTitle, track.DisplayArtist,
            new CardAction("Just this song", () => AddTracks([track], $"Saved {track.DisplayTitle}."), Lead: true),
            new CardAction($"The whole album: {track.AlbumName}", () => _ = AddWholeAlbumAsync(track.Id, track.AlbumName)));
    }

    private async Task AddAlbumPickAsync(CratePick pick)
    {
        var accessToken = await TidalTokenAsync();
        if (accessToken is null)
        {
            return;
        }

        var found = await new TidalCatalogClient(HeadHttp.Shared)
            .SearchAsync(accessToken, $"{pick.Subtitle} {pick.Title}", MusicLibrary.TidalCountryCode, CancellationToken.None);
        var match = Discoveries.FindAlbumTrack(found, pick.Title, pick.Subtitle);
        if (match is null)
        {
            actionStatus = $"Couldn’t find “{pick.Title}” on TIDAL.";
            Invalidate();
            return;
        }

        await AddWholeAlbumAsync(match.Id, pick.Title);
    }

    // Every track on the album the given TIDAL track belongs to, saved as one change.
    private async Task AddWholeAlbumAsync(string trackId, string albumTitle)
    {
        var accessToken = await TidalTokenAsync();
        if (accessToken is null)
        {
            return;
        }

        var rawId = trackId.StartsWith("tidal:", StringComparison.Ordinal) ? trackId["tidal:".Length..] : trackId;
        var tracks = await new TidalCatalogClient(HeadHttp.Shared)
            .GetAlbumTracksAsync(accessToken, rawId, MusicLibrary.TidalCountryCode, CancellationToken.None);
        if (tracks.Count == 0)
        {
            actionStatus = $"Couldn’t load “{albumTitle}” from TIDAL.";
            Invalidate();
            return;
        }

        AddTracks(tracks, $"Saved the album {albumTitle}.");
    }

    // One inline state change for however many tracks: the undo removes exactly the ones this
    // added, so a track the owner already had is never taken back out by someone else's undo.
    private void AddTracks(IReadOnlyList<Track> tracks, string message)
    {
        var added = library.SaveTracks(tracks);
        actionStatus = null;
        if (added.Count == 0)
        {
            actionStatus = "Already in your library.";
            Invalidate();
            return;
        }

        DogEar.Show(Host, Overlay, message, onUndo: () => library.RemoveSavedTracks(added));
        Invalidate();
    }

    /// <summary>
    /// Listen: a pick is by definition not in the library, so it is found on TIDAL and played as an audition, which
    /// leaves the saved queues where they were (Discover never touches your queues). An album plays whole; a song plays
    /// its album from the song (the owner's "plays the whole album"), or alone when it has none. A show is followed.
    /// </summary>
    private async Task ListenAsync(CratePick pick)
    {
        if (pick.Kind == DiscoveryKind.Podcast)
        {
            await SubscribeToPickAsync(pick);
            return;
        }

        var accessToken = await TidalTokenAsync();
        if (accessToken is null)
        {
            return;
        }

        var catalog = new TidalCatalogClient(HeadHttp.Shared);
        var found = await catalog.SearchAsync(
            accessToken, $"{pick.Subtitle} {pick.Title}", MusicLibrary.TidalCountryCode, CancellationToken.None);
        var track = pick.Kind == DiscoveryKind.Album
            ? Discoveries.FindAlbumTrack(found, pick.Title, pick.Subtitle)
            : found.FirstOrDefault();
        if (track is null)
        {
            actionStatus = $"Couldn’t find “{pick.Title}” on TIDAL.";
            Invalidate();
            return;
        }

        var rawId = track.Id.StartsWith("tidal:", StringComparison.Ordinal) ? track.Id["tidal:".Length..] : track.Id;
        var album = await catalog.GetAlbumTracksAsync(accessToken, rawId, MusicLibrary.TidalCountryCode, CancellationToken.None);
        actionStatus = null;
        Invalidate();
        if (album.Count == 0)
        {
            library.Audition([track], 0);
            return;
        }

        var start = pick.Kind == DiscoveryKind.Song ? Math.Max(0, album.ToList().FindIndex(t => t.Id == track.Id)) : 0;
        library.Audition(album, start);
    }

    // Resolves the recommended show's name to a real feed through the same podcast directory
    // "Find a podcast" above already searches, then subscribes exactly as that search's own
    // result rows do — a crate pick has no feed url of its own (the recommender only ever
    // named the show), so there is nothing to subscribe to until this finds one.
    private async Task SubscribeToPickAsync(CratePick pick)
    {
        var found = await search.SearchAsync(pick.Title, CancellationToken.None);
        if (found.Count == 0)
        {
            actionStatus = $"Couldn’t find “{pick.Title}” in the podcast directory.";
            Invalidate();
            return;
        }

        actionStatus = null;
        Subscribe(found[0]);
    }

    private IReadOnlyList<Recommendation> ResolvePicks()
    {
        // Records the owner does not have, so there is nothing in the library to
        // resolve them against — they are shown as the recommender named them, and
        // Save to library is what goes and finds one.
        //
        // Filtered against the library again on the way out as well as on the way in,
        // because a crate is a week old by the end of its run and the owner may have
        // bought one of its records (or followed one of its shows) in the meantime; a
        // crate offering something already on the shelf is the failure this whole path
        // was built wrong around.
        var subscribedShows = subscriptionStore.Load().Select(feed => feed.Title).ToList();
        return Discoveries.Unowned(picksStore.LoadPicks(), library.Catalog.Songs(), subscribedShows);
    }

    // Never a dead end: say which of the three reasons it is.
    private string EmptyCrateMessage()
    {
        if (!MusicSettingsStore.ListeningGeniusEnabled)
        {
            return "Listening Genius is off, so there’s no weekly crate.";
        }

        return library.Catalog.Songs().Count == 0
            ? "Nothing to pull from yet — scan your library first."
            : "The next crate is made on Friday.";
    }

    private View BuildGenius()
    {
        var column = new LinearLayout(Host) { Orientation = Orientation.Vertical };
        column.AddView(PaperUi.SecondaryButton(Host, GeniusToggleLabel(), ToggleListeningGenius));
        // The disclosure stays — what leaves the phone is the owner's to know — but four
        // sentences of it under the crate was most of the screen. Kept to what is
        // load-bearing: what it learns from, what leaves, and what off means.
        column.AddView(PaperUi.Secondary(Host,
            "Learns from what you play, never what you rate, and sends a short summary to Claude to " +
            "describe it. Records you pass on join that summary weekly. Off clears what it gathered."));
        return column;
    }

    private string GeniusToggleLabel() =>
        MusicSettingsStore.ListeningGeniusEnabled ? "Listening Genius: on" : "Listening Genius: off";

    private void ToggleListeningGenius()
    {
        var enabled = !MusicSettingsStore.ListeningGeniusEnabled;
        MusicSettingsStore.ListeningGeniusEnabled = enabled;
        library.Listening.LearningEnabled = enabled;
        if (!enabled)
        {
            library.Listening.Clear(); // off means forget what was gathered, not just stop
        }

        Invalidate();
    }
}
