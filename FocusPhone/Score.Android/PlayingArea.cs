using Android.Graphics;
using Android.Graphics.Drawables;
using Android.Views;
using AndroidX.Media3.Common;
using Codex.Domain.Audio;
using Codex.Domain.Charts;
using Codex.Domain.Design;
using Codex.Domain.Music;
using Codex.Infrastructure.Music;
using Codex.Ui;
using Codex.Ui.Http;
using Storyworthtelling.Materials;

namespace Score;

/// <summary>
/// Playing, the first tab and the one Score opens on (owner's ruling, Dec 2026), drawn as the approved mock-up: the
/// page is score paper, the cover a clipping taped on big, the song and where you are in it pencilled beneath, and the
/// next few taped in a row under "Up next". The transport is the bar: Back, Skip and Pause.
///
/// What the mock-up left off the page is still here, behind the cover: a tap turns the clipping over to the words
/// (lyrics following along for music, show notes for a podcast), another to the chords of a song that has a chart, and a long press opens a card with the whole queue,
/// shuffle, repeat, the equalizer and choosing the art. A podcast's speed stays on the page, under where you are.
/// </summary>
/// <summary>The two stored queues Playing switches between, each with whether there is anything to go back to.</summary>
public sealed record QueueSides(Func<bool> HasMusic, Action ResumeMusic, Func<bool> HasPodcasts, Action ResumePodcasts);

public sealed class PlayingArea : ScoreArea
{
    private const int PickArtCode = 7301;

    private readonly ScorePlayback playback;
    private readonly Func<string?, string?> artRefFor;
    private readonly Func<string?, string?> radioLine;
    private readonly Action openMusic;
    private readonly QueueSides sides;
    private readonly PlaybackProgressStore progressStore;
    private readonly ChartPage chart;
    private readonly ArtworkOverrideStore artworkStore;
    private readonly PlaybackSettingsStore settingsStore;
    private readonly PodcastArtworkCache podcastArtwork;

    private ArtworkWindow? artwork;
    private TextView? fromView;
    private WhereChip? where;
    private string? builtOn; // the speaker the page was drawn for
    private TextView? titleView;
    private TextView? subtitleView;
    private TextView? whereView;
    private SeekBar? scrubber;
    private Button? playPause;
    private bool builtEmpty;

    // The side last turned to, and the chart of the song playing, if it has one.
    private PlayingSide wanted;
    private readonly ChartShelf charts;
    private readonly SongClock clock;
    private (string? Song, int Version) chartFor = (null, -1);
    private SongChart? songChart;
    private (SongChart Chart, Lyrics Words, ChartPart Part, FollowAlong Follow)? following;
    private FollowPanel? panel;
    private bool dragging;
    private string? pendingAlbumKey;
    private string? lastMediaId;

    // The cover is decoded once per track (or override, or feed), not on every tick (efficiency audit §5).
    private readonly ArtworkRefresh artworkRefresh = new();
    private string? artworkKey;

    // The words, and which track they belong to. Fetched once per track and held for as long as it plays.
    private readonly ILyricsSource lyricsSource = new LrcLibClient(
        HeadHttp.Shared);
    private Lyrics lyrics = Lyrics.None;
    private string? lyricsFor;
    private readonly List<TextView> lyricViews = [];
    private ScrollView? lyricsScroll;
    private int litLine = -1;

    /// <param name="artRefFor">A song's cover in the library, by its media id, for the up-next clippings and a
    /// song whose file carries no art of its own.</param>
    /// <param name="radioLine">"Radio from Harbour Light" while the song playing is on a radio (board 4), else null.</param>
    /// <param name="openMusic">Turns the binder to Music, from the empty page.</param>
    /// <param name="chart">A song's chart, a level below Playing.</param>
    /// <param name="charts">The charts made so far, for the clipping's third side.</param>
    /// <param name="sides">The stored music and podcast queues the switch at the top moves between.</param>
    public PlayingArea(
        Android.App.Activity host, ScorePlayback playback, Func<string?, string?> artRefFor,
        Func<string?, string?> radioLine, Action openMusic,
        QueueSides sides, PlaybackProgressStore progressStore, ChartPage chart, ChartShelf charts)
        : base(host)
    {
        this.chart = chart;
        chart.Changed += Invalidate;
        chart.ShowChords = () => TurnTo(PlayingSide.Chords);
        this.charts = charts;
        clock = new SongClock(playback, time => panel?.Show(time));
        wanted = MusicSettingsStore.PlayingSide;
        this.playback = playback;
        this.sides = sides;
        this.progressStore = progressStore;
        this.artRefFor = artRefFor;
        this.radioLine = radioLine;
        this.openMusic = openMusic;
        artworkStore = new ArtworkOverrideStore(host);
        settingsStore = new PlaybackSettingsStore(host);
        podcastArtwork = new PodcastArtworkCache(host);
    }

    public override BinderArea Tab => new("Playing", TabGlyphs.PlayCircle, PaperTheme.ScoreMark, PaperTheme.ScoreFill);

    /// <summary>The header names the song a radio came from (board 4).</summary>
    public override string? HeaderLine => chart.IsOpen ? chart.HeaderLine : radioLine(playback.CurrentMediaId);

    public override string Title => chart.IsOpen ? chart.Title : base.Title;

    public override string? HeaderBack => chart.IsOpen ? chart.HeaderBack : null;

    public override bool GoBack() => chart.GoBack();

    public override void Resume()
    {
        chart.Resume(Overlay);
        Speakers.Changed += FollowTheSound;
        FollowTheSound();
        clock.Go();
    }

    public override void Pause()
    {
        chart.Pause();
        Speakers.Changed -= FollowTheSound;
        clock.Hold();
    }

    /// <summary>This screen <i>is</i> the current track, so the bar would only repeat it.</summary>
    public override bool ShowsNowPlayingBar => false;

    private bool HasSomething => playback.Controller is { MediaItemCount: > 0 };

    public override View BuildView()
    {
        var page = new FrameLayout(Host) { Background = new ScorePaperGround(Host) };
        ClearViews();
        if (chart.IsOpen)
        {
            page.AddView(chart.BuildView(Overlay, Tab));
            return page;
        }

        builtEmpty = !HasSomething;
        if (builtEmpty)
        {
            var empty = new LinearLayout(Host) { Orientation = Orientation.Vertical };
            empty.AddView(BuildSides());
            empty.AddView(BuildEmpty());
            page.AddView(empty);
            return page;
        }

        if (Side == PlayingSide.Chords)
        {
            page.AddView(BuildChords(), new FrameLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.MatchParent));
            Render();
            return page;
        }

        var column = new LinearLayout(Host) { Orientation = Orientation.Vertical };
        column.SetPadding(0, 0, 0, PaperTheme.Dp(Host, DesignTokens.Space.X4));

        column.AddView(BuildSides());
        column.AddView(BuildFrom());

        column.AddView(BuildCover(), new LinearLayout.LayoutParams(
            ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.WrapContent));

        titleView = PaperUi.Title(Host, string.Empty);
        column.AddView(titleView);
        subtitleView = PaperUi.Secondary(Host, string.Empty);
        subtitleView.SetPadding(0, 0, 0, PaperTheme.Dp(Host, DesignTokens.Space.X3));
        column.AddView(subtitleView);

        column.AddView(BuildScrubber());
        whereView = PaperUi.Secondary(Host, string.Empty);
        column.AddView(whereView);

        // Per-show speed belongs to the thing that is playing, so it lives here rather than on the podcast shelf.
        if (playback.Kind == MediaKind.Podcast)
        {
            column.AddView(BuildSpeed());
        }

        if (BuildUpNext() is { } upNext)
        {
            column.AddView(upNext);
        }

        var scroll = new ScrollView(Host) { FillViewport = true };
        scroll.AddView(column);
        page.AddView(scroll, new FrameLayout.LayoutParams(
            ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.MatchParent));

        Render();
        return page;
    }

    private void ClearViews()
    {
        artwork = null;
        panel = null;
        where = null;
        fromView = titleView = subtitleView = whereView = null;
        scrubber = null;
        lyricsScroll = null;
        lyricViews.Clear();
    }

    /// <summary>Where the song is from, and at its right where the sound is (the approved board 1), on every side of the clipping.</summary>
    private View BuildFrom()
    {
        var row = new LinearLayout(Host) { Orientation = Orientation.Horizontal };
        row.SetGravity(GravityFlags.CenterVertical);
        row.SetPadding(0, PaperTheme.Dp(Host, DesignTokens.Space.X1), 0, 0);
        fromView = PaperUi.Secondary(Host, string.Empty);
        row.AddView(fromView, new LinearLayout.LayoutParams(0, ViewGroup.LayoutParams.WrapContent) { Weight = 1 });
        where = new WhereChip(Host, Tab.Hue, () => SpeakerCards.Open(Host, Overlay, Tab.Hue));
        builtOn = Speakers.Current?.Id;
        row.AddView(where, new LinearLayout.LayoutParams(ViewGroup.LayoutParams.WrapContent, ViewGroup.LayoutParams.WrapContent)
        {
            MarginStart = PaperTheme.Dp(Host, DesignTokens.Space.X2),
        });
        return row;
    }

    // What the page offers differs on a speaker, so moving draws it again; anything else is the chip's alone.
    private void FollowTheSound()
    {
        if (where is null)
        {
            return;
        }

        if (builtOn != Speakers.Current?.Id)
        {
            Invalidate();
            return;
        }

        where.Show();
    }

    /// <summary>
    /// Music · Podcasts: which stored queue is on. The lit side is what is playing; nothing is lit when nothing is. A
    /// side with no queue behind it is dimmed, never dropped.
    /// </summary>
    private View BuildSides()
    {
        var on = !HasSomething ? -1 : playback.Kind == MediaKind.Podcast ? 1 : 0;
        return PaperUi.Segmented(
            Host,
            ["Music", "Podcasts"],
            index =>
            {
                if (index == on)
                {
                    return;
                }

                SaveWhereWeAre();
                if (index == 0)
                {
                    sides.ResumeMusic();
                }
                else
                {
                    sides.ResumePodcasts();
                }
            },
            on,
            Tab.Hue,
            [sides.HasMusic(), sides.HasPodcasts()]);
    }

    /// <summary>The item playing and how far in, written down before the other queue replaces it.</summary>
    private void SaveWhereWeAre()
    {
        if (playback.Controller is not { } controller || playback.CurrentMediaId is not { } id)
        {
            return;
        }

        controller.Pause();
        var book = new PlaybackProgressBook(progressStore.Load());
        var duration = playback.Duration;
        book.Record(id, playback.Position, duration > TimeSpan.Zero ? duration : null, DateTimeOffset.Now);
        progressStore.Save(book.Export());
    }

    /// <summary>Nothing loaded: say so, and offer the way to something to play.</summary>
    private View BuildEmpty()
    {
        var column = new LinearLayout(Host) { Orientation = Orientation.Vertical };
        column.SetGravity(GravityFlags.CenterHorizontal);
        column.SetPadding(0, PaperTheme.Dp(Host, DesignTokens.Space.X12), 0, 0);
        column.AddView(PaperUi.EmptyState(Host, "Nothing’s playing yet."));
        column.AddView(PaperUi.SecondaryButton(Host, "Choose some music", openMusic), new LinearLayout.LayoutParams(
            ViewGroup.LayoutParams.WrapContent, ViewGroup.LayoutParams.WrapContent) { Gravity = GravityFlags.CenterHorizontal });
        return column;
    }

    /// <summary>The cover taped on big, or, turned over, the words in its place.</summary>
    private View BuildCover()
    {
        var overhang = TapedClipping.Overhang(Host);
        var size = PaperTheme.Dp(Host, DesignTokens.Notebook.CoverDp) + (2 * overhang);
        var holder = new FrameLayout(Host);
        holder.SetPadding(0, PaperTheme.Dp(Host, DesignTokens.Space.X2), 0, PaperTheme.Dp(Host, DesignTokens.Space.X3));

        View face;
        if (Side == PlayingSide.Words)
        {
            face = playback.Kind == MediaKind.Podcast ? BuildNotes() : BuildLyrics();
            face.ContentDescription = lyrics.Timed && playback.Kind != MediaKind.Podcast
                ? "The words. Tap a line to go to it."
                : PlayingSides.Said(PlayingSide.Words, words: true, songChart is not null);
        }
        else
        {
            var clipping = new TapedClipping(Host, AlbumKeyOf(playback.Controller?.MediaMetadata), taped: true);
            artwork = clipping.Window;
            artworkRefresh.Forget(); // a new window has nothing on it yet
            face = clipping;
            face.ContentDescription = PlayingSides.Said(PlayingSide.Cover, HasWords(), songChart is not null);
        }

        face.Clickable = true;
        face.Click += (_, _) => TurnOver();
        face.LongClickable = true;
        face.LongClick += (_, _) => ShowMore();
        PaperUi.NameLongPress(face, "More for this song");
        holder.AddView(face, new FrameLayout.LayoutParams(size, size, GravityFlags.CenterHorizontal));
        return holder;
    }

    /// <summary>The side on show: the one last turned to, or the nearest this song has.</summary>
    private PlayingSide Side => PlayingSides.Shown(wanted, HasWords(), songChart is not null);

    private void TurnOver()
    {
        var next = PlayingSides.Next(Side, HasWords(), songChart is not null);
        if (next != Side)
        {
            TurnTo(next);
        }
    }

    private void TurnTo(PlayingSide side)
    {
        wanted = side;
        if (side == PlayingSide.Chords || playback.Kind == MediaKind.Music)
        {
            MusicSettingsStore.PlayingSide = side; // the next song opens on the same side
        }

        Invalidate();
    }

    /// <summary>
    /// The clipping's third side (the approved board 5): the chord being played, the words with their chords following
    /// along, and where you are in the song, each on a sheet of its own.
    /// </summary>
    private LinearLayout BuildChords()
    {
        var part = MusicSettingsStore.ChartPart;
        if (following is not { } set || set.Chart != songChart || set.Words != lyrics || set.Part != part)
        {
            following = set = (songChart!, lyrics, part, FollowAlong.Of(songChart!, lyrics, part));
        }

        var column = new LinearLayout(Host) { Orientation = Orientation.Vertical };
        column.SetClipChildren(false);
        var gap = PaperTheme.Dp(Host, DesignTokens.Space.X1);
        column.SetPadding(gap, 0, gap, PaperTheme.Dp(Host, DesignTokens.Space.X4));
        column.AddView(BuildSides());
        column.AddView(BuildFrom());

        panel = new FollowPanel(Host, set.Follow, Tab, GoToLine, TurnOver, ShowMore);
        column.AddView(panel, new LinearLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, 0) { Weight = 1 });
        clock.Follow(panel);

        var sheet = new PastedSheet(Host, -0.2f);
        sheet.AddView(BuildScrubber());
        whereView = PaperUi.Secondary(Host, string.Empty);
        sheet.AddView(whereView);
        column.AddView(sheet, new LinearLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.WrapContent)
        {
            TopMargin = PaperTheme.Dp(Host, DesignTokens.Space.X3),
        });
        return column;
    }

    /// <summary>The chart of the song playing, read again when the song or the chart has changed.</summary>
    private void FindTheChart(string? song)
    {
        var asked = (song, charts.Version);
        if (asked == chartFor)
        {
            return;
        }

        var moved = chartFor.Song != song;
        chartFor = asked;
        if (song is null || playback.Kind != MediaKind.Music || !charts.Has(song))
        {
            songChart = null;
            return;
        }

        if (moved)
        {
            songChart = null; // never the last song's
        }
        _ = Task.Run(() =>
        {
            SongChart? found = null;
            try
            {
                found = charts.Load(song);
            }
            catch (Exception e)
            {
                AudioDiagnostics.LogWarning("Chart", "Opening a chart to follow failed", e);
            }

            Host.RunOnUiThread(() =>
            {
                if (chartFor == asked)
                {
                    songChart = found;
                    if (!chart.IsOpen)
                    {
                        Invalidate();
                    }
                }
            });
        });
    }

    private bool HasWords() =>
        playback.Kind == MediaKind.Podcast ? !string.IsNullOrWhiteSpace(Notes()) : !lyrics.IsEmpty;

    private View BuildScrubber()
    {
        var bar = new SeekBar(Host) { Max = 1000 };
        bar.ProgressDrawable = new PencilTrack(Host, Tab.Hue);
        var thumb = new GradientDrawable();
        thumb.SetShape(ShapeType.Oval);
        thumb.SetColor(Tab.Hue);
        var dot = PaperTheme.Dp(Host, DesignTokens.Space.X3);
        thumb.SetSize(dot, dot);
        bar.SetThumb(thumb);
        bar.SplitTrack = false;
        bar.ContentDescription = "Where you are in it";
        bar.ProgressChanged += (_, e) =>
        {
            if (e.FromUser)
            {
                ShowWhere(TimeSpan.FromMilliseconds(playback.Duration.TotalMilliseconds * e.Progress / 1000.0));
            }
        };
        bar.StartTrackingTouch += (_, _) => dragging = true;
        bar.StopTrackingTouch += (_, _) =>
        {
            dragging = false;
            SeekToFraction(bar.Progress / 1000.0);
        };
        scrubber = bar;
        return bar;
    }

    /// <summary>The next few, taped in a row; a tap plays that one.</summary>
    private View? BuildUpNext()
    {
        if (playback.Controller is not { } controller)
        {
            return null;
        }

        var queued = playback.Queued();
        var next = UpNext.Indexes(controller.CurrentMediaItemIndex, queued.Count);
        if (next.Count == 0)
        {
            return null;
        }

        var section = new LinearLayout(Host) { Orientation = Orientation.Vertical };
        section.SetPadding(0, PaperTheme.Dp(Host, DesignTokens.Space.X6), 0, 0);
        var heading = PaperUi.Heading(Host, "Up next");
        heading.SetPadding(0, 0, 0, PaperTheme.Dp(Host, DesignTokens.Space.X2));
        section.AddView(heading);

        var row = new LinearLayout(Host) { Orientation = Orientation.Horizontal };
        var overhang = TapedClipping.Overhang(Host);
        var side = PaperTheme.Dp(Host, DesignTokens.Notebook.UpNextDp);
        foreach (var index in next)
        {
            var item = queued[index];
            var cell = new LinearLayout(Host) { Orientation = Orientation.Vertical, Clickable = true };
            cell.ContentDescription = string.IsNullOrWhiteSpace(item.Subtitle) ? $"Play {item.Title}" : $"Play {item.Title}, {item.Subtitle}";
            var at = index;
            cell.Click += (_, _) => playback.PlayQueuedAt(at);

            var clipping = new TapedClipping(Host, item.Title + "|" + item.Subtitle, taped: false);
            clipping.Window.SetArtwork(QueuedArt(item, side));
            cell.AddView(clipping, new LinearLayout.LayoutParams(side + (2 * overhang), side + (2 * overhang)));
            var label = PaperUi.Label(Host, item.Title);
            label.SetMaxLines(2);
            label.SetPadding(overhang, 0, 0, 0);
            cell.AddView(label, new LinearLayout.LayoutParams(side + (2 * overhang), ViewGroup.LayoutParams.WrapContent));
            row.AddView(cell, new LinearLayout.LayoutParams(ViewGroup.LayoutParams.WrapContent, ViewGroup.LayoutParams.WrapContent)
            {
                RightMargin = PaperTheme.Dp(Host, DesignTokens.Space.X2),
            });
        }

        section.AddView(row);
        return section;
    }

    private Bitmap? QueuedArt(QueuedItem item, int sizePx) =>
        (item.FeedId is { } feed ? FeedArt(feed, sizePx) : null)
        ?? CoverCache.Get(artRefFor(item.MediaId), sizePx);

    public override View? BuildBottomBar() => chart.IsOpen ? chart.BuildBottomBar() : !HasSomething
        ? null
        : PaperUi.BottomBar(Host,
            PaperUi.SecondaryButton(Host, "Back", () => playback.Controller?.SeekToPrevious()),
            PaperUi.SecondaryButton(Host, "Skip", () => playback.Controller?.SeekToNext()),
            playPause = PaperUi.PrimaryButton(Host, playback.IsPlaying ? "Pause" : "Play", playback.TogglePlayPause));

    /// <summary>The long press on the cover: everything the page does not show.</summary>
    private void ShowMore()
    {
        if (playback.Controller is not { } controller)
        {
            return;
        }

        var actions = new List<CardAction>();
        if (playback.Kind == MediaKind.Music && chart.RowFor(playback.CurrentMediaId, "Playing", Invalidate) is { } row)
        {
            actions.Add(row);
        }

        foreach (var side in Enum.GetValues<PlayingSide>().Where(side => side != Side && PlayingSides.Shown(side, HasWords(), songChart is not null) == side))
        {
            actions.Add(new CardAction($"Show the {PlayingSides.Name(side)}", () => TurnTo(side)));
        }

        if (playback.Queued().Count > 1)
        {
            actions.Add(new CardAction("The whole queue", ShowQueue));
        }

        if (playback.Shuffles)
        {
            actions.Add(new CardAction(controller.ShuffleModeEnabled ? "Shuffle: on" : "Shuffle: off", ToggleShuffle));
            actions.Add(new CardAction(RepeatLabel(FromPlayerRepeat(controller.RepeatMode)), CycleRepeat));
        }
        if (AudioEffects.HasEqualizer && !playback.OnSpeaker) // it can't reach a speaker
        {
            actions.Add(new CardAction("Equalizer",
                () => Host.StartActivity(new Android.Content.Intent(Host, typeof(EqualizerActivity)))));
        }

        actions.Add(new CardAction("Choose the art", PickArt));
        ActionCard.Show(Host, Overlay, playback.CurrentTitle ?? "Playing", playback.CurrentArtist, [.. actions]);
    }

    private void ShowQueue()
    {
        var queued = playback.Queued();
        ActionCard.Show(Host, Overlay, "The whole queue", null,
            [.. queued.Select((item, index) => new CardAction(
                item.Title,
                () => playback.PlayQueuedAt(index),
                Lead: item.IsCurrent,
                Detail: item.IsCurrent ? "Playing now" : item.Subtitle))]);
    }

    private View BuildSpeed()
    {
        var key = playback.SettingsKey;
        var settings = settingsStore.Load();
        var current = key is null ? settings.Default : settings.For(key);

        var row = new LinearLayout(Host) { Orientation = Orientation.Vertical };

        var presets = PlaybackSettings.Presets.ToList();
        var chosen = presets.IndexOf(current.Speed);
        var picker = new AccordionPicker(
            Host,
            "Speed:",
            presets.Select(preset => new PickerOption($"{preset:0.0}×")),
            chosen < 0 ? presets.IndexOf(1.0f) : chosen);
        picker.Chosen += index => Apply(current.WithSpeed(presets[index]));
        row.AddView(picker);

        Button? trim = null;
        trim = PaperUi.QuietButton(Host, TrimLabel(current.SkipSilence), () =>
        {
            Apply(current with { SkipSilence = !current.SkipSilence });
            trim!.Text = TrimLabel(current.SkipSilence);
        });
        if (!playback.OnSpeaker) // a speaker can't trim
        {
            row.AddView(trim);
        }

        return row;

        void Apply(PlaybackSettings updated)
        {
            current = updated;
            settingsStore.Save(key is null
                ? settings with { Default = updated }
                : settings.With(key, updated));
            playback.ApplySettings(updated.Speed, updated.SkipSilence);
        }
    }

    private static string TrimLabel(bool on) => on ? "Trim silence: on" : "Trim silence: off";

    private View BuildNotes()
    {
        var scroll = new ScrollView(Host);
        scroll.AddView(PaperUi.Body(Host, Notes() ?? string.Empty));
        return scroll;
    }

    /// <summary>
    /// The words, following along when somebody has timed them (the Score card's approved board 1): the line being
    /// sung in the Serif over a band of Playing's colour, the lines before it in the soft ink, the next four in full
    /// ink, an instrumental as three quiet dots, and a tap on a timed line going to it. Untimed words are plain.
    ///
    /// Built once and then only re-set: rebuilding the panel every second to move
    /// the highlight would throw away the scroll position, which on a long song means
    /// the panel snaps back to the first verse once a second.
    /// </summary>
    private View BuildLyrics()
    {
        lyricViews.Clear();
        litLine = -1;

        var column = new LinearLayout(Host) { Orientation = Orientation.Vertical };
        for (var i = 0; i < lyrics.Lines.Count; i++)
        {
            var view = PaperUi.Body(Host, LyricsPage.Words(lyrics, i));
            if (LyricsPage.IsRest(lyrics, i))
            {
                view.ContentDescription = "Instrumental";
            }

            if (LyricsPage.GoTo(lyrics, i) is { } at)
            {
                view.Clickable = true;
                view.Click += (_, _) => GoToLine(at);
            }

            lyricViews.Add(view);
            column.AddView(view, new LinearLayout.LayoutParams(
                ViewGroup.LayoutParams.WrapContent, ViewGroup.LayoutParams.WrapContent));
        }

        lyricsScroll = new ScrollView(Host);
        lyricsScroll.AddView(column);
        SetLines(lyrics.Timed ? lyrics.LineAt(playback.Position) : -1);
        return lyricsScroll;
    }

    private void GoToLine(TimeSpan at)
    {
        if (playback.Controller is { } controller)
        {
            controller.SeekTo((long)at.TotalMilliseconds);
            LightTheLine();
        }
    }

    // Untimed words are left plain: lighting the first line for the whole song would
    // be worse than not following along at all.
    private void LightTheLine()
    {
        if (!lyrics.Timed || lyricViews.Count == 0)
        {
            return;
        }

        var at = lyrics.LineAt(playback.Position);
        if (at == litLine)
        {
            return;
        }

        SetLines(at);
        if (at < 0 || at >= lyricViews.Count)
        {
            return;
        }

        // Kept a third of the way down rather than at the top, so the next lines are
        // already readable when they arrive.
        lyricsScroll?.SmoothScrollTo(0, Math.Max(0, lyricViews[at].Top - (lyricsScroll.Height / 3)));
    }

    private void SetLines(int lit)
    {
        litLine = lit;
        for (var i = 0; i < lyricViews.Count; i++)
        {
            var view = lyricViews[i];
            var look = LyricsPage.Look(lyrics, i, lit);
            var now = look == LyricLook.Now;
            view.Typeface = now ? PaperTheme.SerifSemibold(Host) : PaperTheme.SansRegular(Host);
            view.SetTextSize(global::Android.Util.ComplexUnitType.Sp, now ? DesignTokens.TypeSp.Heading : DesignTokens.TypeSp.Body);
            view.Background = now ? PaperUi.Highlight(Host, Tab.Hue) : null;
            view.SetTextColor(look is LyricLook.Now or LyricLook.Coming or LyricLook.Plain && !LyricsPage.IsRest(lyrics, i)
                ? PaperTheme.Ink
                : PaperTheme.InkSoft);
        }
    }

    // Best-effort and quiet: no words is the ordinary case, not a failure.
    private async Task LoadLyricsAsync(string mediaId)
    {
        var found = await lyricsSource.FetchAsync(
            playback.CurrentArtist ?? string.Empty,
            playback.CurrentTitle ?? string.Empty,
            playback.CurrentAlbum,
            playback.Duration,
            CancellationToken.None);

        // The track may have moved on while the words were being fetched.
        if (lyricsFor != mediaId)
        {
            return;
        }

        lyrics = found;
        if (!found.IsEmpty)
        {
            Invalidate(); // a song opens on the side last turned to once it has it
        }
    }

    public override void OnTick()
    {
        if (chart.IsOpen)
        {
            return; // the player's own page is under the chart, and is drawn again when it closes
        }

        Render();
        if (Side == PlayingSide.Words && playback.Kind != MediaKind.Podcast)
        {
            LightTheLine();
        }
    }

    private void Render()
    {
        if (playback.Controller is not { } controller)
        {
            return;
        }

        // Something arrived on an empty page, or the page emptied: rebuild it.
        if (builtEmpty == HasSomething)
        {
            Invalidate();
            return;
        }

        // Changing track turns the clipping back to the cover and rebuilds the page: the up-next row moves with it.
        var mediaId = playback.CurrentMediaId;
        if (mediaId != lastMediaId)
        {
            lastMediaId = mediaId;
            wanted = playback.Kind == MediaKind.Music ? MusicSettingsStore.PlayingSide : PlayingSide.Cover;

            // New track, new words. Cleared before the fetch so the cover does not offer the last song's lyrics.
            lyrics = Lyrics.None;
            lyricsFor = mediaId;
            if (mediaId is not null && playback.Kind == MediaKind.Music)
            {
                _ = LoadLyricsAsync(mediaId);
            }

            FindTheChart(mediaId);
            Invalidate();
            return;
        }

        FindTheChart(mediaId);
        if (fromView is null)
        {
            return;
        }

        var metadata = controller.MediaMetadata;
        fromView.Text = PlayingWords.From(metadata?.AlbumTitle?.ToString()) ?? string.Empty;
        // Kept in the line when it is empty, since it holds the chip to the right.
        if (titleView is not null)
        {
            titleView.Text = metadata?.Title?.ToString() ?? string.Empty;
            subtitleView!.Text = Join(metadata?.Artist?.ToString(), metadata?.AlbumTitle?.ToString());
        }

        if (artwork is not null)
        {
            RenderArtwork();
        }

        if (playPause is not null)
        {
            playPause.Text = controller.IsPlaying ? "Pause" : "Play";
        }

        if (!dragging)
        {
            var position = playback.Position;
            scrubber!.Progress = (int)Math.Round(PlaybackTimeline.Fraction(position, playback.Duration) * 1000);
            ShowWhere(position);
        }
    }

    private void ShowWhere(TimeSpan position)
    {
        if (whereView is null || playback.Controller is not { } controller)
        {
            return;
        }

        whereView.Text = PlayingWords.Where(position, playback.Duration,
            controller.CurrentMediaItemIndex, controller.MediaItemCount, playback.Kind == MediaKind.Podcast,
            radio: radioLine(playback.CurrentMediaId) is not null);
    }

    // Show notes ride with the media item rather than being looked up here, so this
    // area never needs to know what an episode is.
    private string? Notes() => playback.Controller?.MediaMetadata?.Description?.ToString();

    private void RenderArtwork()
    {
        // Precedence: the owner's override for this album, then the embedded art, then the
        // podcast feed's own fetched artwork (PodcastArtworkCache — shows like NYT's and Holy
        // Post's that carry no embedded ID3 art otherwise always fell straight to the
        // bookplate, even though the feed's own image had already been fetched), then the
        // bookplate the window falls back to.
        if (artwork is null)
        {
            return;
        }

        var metadata = playback.Controller?.MediaMetadata;
        var overrideUri = artworkStore.Resolve(AlbumKeyOf(metadata));
        var data = metadata?.ArtworkData;
        var feedId = metadata?.Extras?.GetString(PodcastsArea.FeedIdExtraKey);
        var key = ArtworkRefresh.KeyOf(playback.CurrentMediaId, overrideUri, data?.Count ?? 0, feedId);
        if (!artworkRefresh.Due(key))
        {
            return;
        }

        // Decoded off the UI thread, sampled to the window's size, and shown only if the window and the cover are
        // still the ones it was decoded for.
        artworkKey = key;
        var window = artwork;
        var embedded = data is { Count: > 0 } ? data.ToArray() : null;
        var targetPx = PaperTheme.Dp(Host, DesignTokens.Notebook.CoverDp);
        var libraryArt = artRefFor(playback.CurrentMediaId);
        _ = Task.Run(() =>
        {
            var bitmap = (overrideUri is not null ? DecodeOverride(overrideUri, targetPx) : null)
                ?? (embedded is not null ? DecodeSampled(embedded, targetPx) : null)
                ?? FeedArt(feedId, targetPx)
                ?? CoverCache.Get(libraryArt, targetPx);
            Host.RunOnUiThread(() =>
            {
                if (ReferenceEquals(window, artwork) && artworkKey == key)
                {
                    window.SetArtwork(bitmap);
                }
            });
        });
    }

    private Bitmap? FeedArt(string? feedId, int targetPx)
    {
        var feedArtPath = feedId is not null ? podcastArtwork.ExistingPath(feedId) : null;
        return feedArtPath is not null ? CoverCache.Get(feedArtPath, targetPx) : null;
    }

    private static Bitmap? DecodeSampled(byte[] bytes, int targetPx)
    {
        var bounds = new BitmapFactory.Options { InJustDecodeBounds = true };
        BitmapFactory.DecodeByteArray(bytes, 0, bytes.Length, bounds);
        var options = new BitmapFactory.Options { InSampleSize = SampleSize.For(bounds.OutWidth, bounds.OutHeight, targetPx) };
        return BitmapFactory.DecodeByteArray(bytes, 0, bytes.Length, options);
    }

    private Bitmap? DecodeOverride(string uri, int targetPx)
    {
        try
        {
            var parsed = Android.Net.Uri.Parse(uri);
            var bounds = new BitmapFactory.Options { InJustDecodeBounds = true };
            using (var measuring = Host.ContentResolver!.OpenInputStream(parsed))
            {
                BitmapFactory.DecodeStream(measuring, null, bounds);
            }
            var options = new BitmapFactory.Options { InSampleSize = SampleSize.For(bounds.OutWidth, bounds.OutHeight, targetPx) };
            using var stream = Host.ContentResolver!.OpenInputStream(parsed);
            return BitmapFactory.DecodeStream(stream, null, options);
        }
        catch (Exception e) when (e is Java.IO.FileNotFoundException or Java.Lang.SecurityException or Java.IO.IOException)
        {
            // A revoked or missing override just falls through to the embedded art.
            return null;
        }
    }

    private static string AlbumKeyOf(MediaMetadata? metadata) => ArtworkOverrides.AlbumKey(
        metadata?.AlbumArtist?.ToString() ?? metadata?.Artist?.ToString() ?? string.Empty,
        metadata?.AlbumTitle?.ToString() ?? string.Empty);

    private void PickArt()
    {
        pendingAlbumKey = AlbumKeyOf(playback.Controller?.MediaMetadata);
        var intent = new Android.Content.Intent(Android.Content.Intent.ActionOpenDocument);
        intent.AddCategory(Android.Content.Intent.CategoryOpenable!);
        intent.SetType("image/*");
        Host.StartActivityForResult(intent, PickArtCode);
    }

    public override void OnActivityResult(
        int requestCode, Android.App.Result resultCode, Android.Content.Intent? data)
    {
        if (requestCode != PickArtCode || resultCode != Android.App.Result.Ok
            || data?.Data is not { } uri || pendingAlbumKey is null)
        {
            return;
        }

        try
        {
            Host.ContentResolver!.TakePersistableUriPermission(uri, Android.Content.ActivityFlags.GrantReadUriPermission);
        }
        catch (Java.Lang.SecurityException)
        {
            // Some providers don't grant persistable access; the override still works for this session.
        }

        artworkStore.Set(pendingAlbumKey, uri.ToString());
        Render();
    }

    private void SeekToFraction(double fraction)
    {
        if (playback.Controller is not { } controller || playback.Duration == TimeSpan.Zero)
        {
            return;
        }

        controller.SeekTo((long)(playback.Duration.TotalMilliseconds * fraction));
    }

    private void ToggleShuffle()
    {
        if (playback.Controller is { } controller)
        {
            controller.ShuffleModeEnabled = !controller.ShuffleModeEnabled;
            Render();
        }
    }

    private void CycleRepeat()
    {
        if (playback.Controller is { } controller)
        {
            var next = FromPlayerRepeat(controller.RepeatMode) switch
            {
                RepeatMode.Off => RepeatMode.All,
                RepeatMode.All => RepeatMode.One,
                _ => RepeatMode.Off,
            };
            controller.RepeatMode = ToPlayerRepeat(next);
            Render();
        }
    }

    private static string Join(string? artist, string? album) =>
        string.Join(" · ", new[] { artist, album }.Where(part => !string.IsNullOrWhiteSpace(part)));

    private static string RepeatLabel(RepeatMode mode) => mode switch
    {
        RepeatMode.One => "Repeat: one",
        RepeatMode.All => "Repeat: all",
        _ => "Repeat: off",
    };

    private const int RepeatOff = 0;
    private const int RepeatOne = 1;
    private const int RepeatAll = 2;

    private static int ToPlayerRepeat(RepeatMode mode) => mode switch
    {
        RepeatMode.One => RepeatOne,
        RepeatMode.All => RepeatAll,
        _ => RepeatOff,
    };

    private static RepeatMode FromPlayerRepeat(int repeat) => repeat switch
    {
        RepeatOne => RepeatMode.One,
        RepeatAll => RepeatMode.All,
        _ => RepeatMode.Off,
    };
}
