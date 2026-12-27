using Android.App;
using Android.Graphics.Drawables;
using Android.OS;
using Android.Views;
using Android.Widget;
using AndroidX.Media3.Common;
using Codex.Domain.Charts;
using Codex.Domain.Design;
using Codex.Domain.Music;
using Codex.Infrastructure.Music;
using Codex.Tablet;
using Codex.Ui;
using Codex.Ui.Http;

namespace Score;

/// <summary>
/// A song's chart, a level below Playing (the owner's approved boards 2 to 4 and 6 to 12, Dec 2026): a streamed song heard
/// through the microphone first, what Score is doing while the chart is worked out, then the chords for piano, guitar or singing, the bass line, the tune for alto sax and the piano
/// score, on sheets pasted on the score paper. A piece for one piano opens on its score, and one for many players is a sketch (board 15). A tap on a
/// chord puts it right, a tap on a section's name renames it, and each change is kept at once and undone from the dog-ear.
/// A classical piece is looked for among the published scores first (<see cref="PublishedPage"/>, board 14).
/// </summary>
public sealed class ChartPage
{
    private const string ReadyKey = "chart-ready"; // not copy: a notice key
    private const string NotSentKey = "chart-not-sent"; // not copy: a notice key
    private const int PassageCheckMs = 100;
    private const int LongestStartMs = 15_000;

    private readonly Activity host;
    private readonly MusicLibrary library;
    private readonly ScorePlayback playback;
    private readonly ILyricsSource lyrics = new LrcLibClient(HeadHttp.Shared);
    private readonly Handler handler = new(Looper.MainLooper!);
    private readonly ChartListening listening;
    private readonly SongClock beat;
    private readonly PublishedPage published;

    private Track? track;
    private SongChart? chart;
    private Lyrics words = Lyrics.None;
    private bool lookingForWords;
    private Task<Lyrics> findingWords = Task.FromResult(Lyrics.None);
    private string? problem;
    private Action? leave;
    private FrameLayout overlay = null!;
    private BinderArea tab = null!;
    private int passage;

    // The piano score, a level below the chart.
    private bool onPianoScore;
    private (SongChart Chart, Lyrics Words, ChartPart Part, WrittenScore Score)? written;
    private (SongChart Chart, IReadOnlyList<SketchSection> Sections)? sketched;

    // Where the page was, so a changed chord doesn't send it back to the top.
    private ScrollView? scroll;
    private bool keepPlace;

    public ChartPage(Activity host, MusicLibrary library, ScorePlayback playback)
    {
        this.host = host;
        this.library = library;
        this.playback = playback;
        listening = new ChartListening(host, library, playback);
        beat = new SongClock(playback, FollowSheet);
        published = new PublishedPage(host, library.Charts, () => Changed?.Invoke())
        {
            Send = SendPublished,
            ChartIt = ChartInstead,
        };
        listening.Changed += () => Changed?.Invoke();
        listening.Ticked += ShowHeard;
        listening.Ready += (song, heard) => ChartJob.Start(host, library.Charts, song, heard);
    }

    /// <summary>The page should be drawn again.</summary>
    public event Action? Changed;

    /// <summary>Turns the binder to Playing, where a chart is shown whichever tab asked for it.</summary>
    public Action? TurnToPlaying { get; set; }

    /// <summary>Turns the binder to Settings, where the reMarkable is paired.</summary>
    public Action? TurnToSettings { get; set; }

    /// <summary>Turns Playing's clipping to its chords, for a part that is followed there.</summary>
    public Action? ShowChords { get; set; }

    public bool IsOpen => track is not null;

    private bool IsListening => track is { } song && listening.Song?.Id == song.Id;

    public string Title => published.IsOpen ? track!.DisplayTitle : IsListening ? ListeningWords.Title : onPianoScore ? ChartPages.PianoScore : track?.DisplayTitle ?? string.Empty;

    /// <summary>What the header's way back is named for, or null while it listens, when the way out is to stop.</summary>
    public string? HeaderBack => IsListening && listening.Now == ChartListening.Phase.Hearing ? null : BackTo;

    /// <summary>What back is named for.</summary>
    private string BackTo => published.IsOpen ? published.BackTo ?? from : onPianoScore ? ChartPages.TheChart : fromPublished ? PublishedWords.TheScore : from;

    private string from = string.Empty;

    // The chart was asked for on the published score's page, so back goes there.
    private bool fromPublished;

    public string? HeaderLine => published.IsOpen ? published.HeaderLine : chart is { } made
        ? onPianoScore ? ChartPages.PianoScoreLine(track!.DisplayTitle) : ChartPages.Line(Written(made), PartOf(made))
        : IsListening ? listening.Now switch
        {
            ChartListening.Phase.Asking => ListeningWords.SongFinished,
            ChartListening.Phase.Stopped => ListeningWords.Interrupted,
            _ => ListeningWords.KeepNear,
        }
        : IsWorking ? ChartWords.Working : track?.DisplayArtist;

    private bool IsWorking => track is { } song && ChartJob.Current?.Track.Id == song.Id;

    /// <summary>The song's row on Playing's long press, or null when there is no chart to offer.</summary>
    public CardAction? RowFor(string? mediaId, string from, Action back) =>
        mediaId is not null && library.Catalog.Songs().FirstOrDefault(song => song.Id == mediaId) is { } song && library.Charts.Row(song) is { } row
            ? new CardAction(row.Words, () => Open(song, from, back), Lead: true, Detail: row.Detail)
            : null;

    /// <summary>Opens a song's chart, or starts making it. A song too long to hold, or asked for while another is being
    /// made, shows the reason its row already gave.</summary>
    /// <param name="from">What the header's back is named for.</param>
    /// <param name="back">Where back goes.</param>
    public void Open(Track song, string from, Action back)
    {
        listening.PutAway();
        track = song;
        this.from = from;
        leave = back;
        onPianoScore = false;
        chart = null;
        problem = null;
        words = Lyrics.None;
        keepPlace = false;
        fromPublished = false;
        published.Close();

        // A score already found is the first thing to open. One being charted, or charted before, isn't looked for again.
        if (WorkName.Of(song) is { } work && ChartJob.Current?.Track.Id != song.Id && (library.Charts.Scores.Has(song.Id) || !library.Charts.Has(song.Id)))
        {
            published.Open(song, work);
        }
        else
        {
            OpenChart(song);
        }
        TurnToPlaying?.Invoke();
        Changed?.Invoke();
    }

    private void OpenChart(Track song)
    {
        if (library.Charts.Has(song.Id))
        {
            Load(song);
        }
        else if (song.Duration > ChartWords.Longest)
        {
            problem = ChartWords.TooLong + ".";
        }
        else if (ChartJob.Current is { Problem: null } other && other.Track.Id != song.Id)
        {
            problem = $"Score is still charting {other.Track.DisplayTitle}. Ask again when it’s done.";
        }
        else if (ChartJob.Current?.Track.Id != song.Id)
        {
            Make(song);
        }
    }

    /// <summary>From the published score's page: the chart, or what makes one.</summary>
    private void ChartInstead()
    {
        fromPublished = published.HasScore;
        published.Close();
        OpenChart(track!);
        Changed?.Invoke();
    }

    private void BackToPublished(Track song)
    {
        listening.PutAway();
        if (ChartJob.Current is { Problem: not null })
        {
            ChartJob.Stop();
        }
        passage++;
        (chart, problem, fromPublished) = (null, null, false);
        published.Open(song, WorkName.Of(song)!);
        Changed?.Invoke();
    }

    // From the owner's own file, else by listening to it.
    private void Make(Track song)
    {
        if (song.Availability == TrackAvailability.Local)
        {
            ChartJob.Start(host, library.Charts, song);
        }
        else
        {
            listening.Begin(song);
        }
    }

    /// <summary>The answer to being asked for the microphone.</summary>
    public void OnMicrophone(bool allowed) => listening.OnPermission(allowed);

    public bool GoBack()
    {
        if (!IsOpen)
        {
            return false;
        }

        if (published.IsOpen && published.GoBack())
        {
            return true;
        }

        if (onPianoScore)
        {
            onPianoScore = false;
            Changed?.Invoke();
            return true;
        }

        if (fromPublished)
        {
            BackToPublished(track!);
            return true;
        }

        var back = leave;
        Close();
        back?.Invoke();
        return true;
    }

    private void Close()
    {
        passage++;
        listening.PutAway();
        published.Close();
        fromPublished = false;
        if (ChartJob.Current is { Problem: not null })
        {
            ChartJob.Stop();
        }

        track = null;
        chart = null;
        written = null;
        sketched = null;
        scroll = null;
        followed.Clear();
        leave = null;
        onPianoScore = false;
    }

    public void Resume(FrameLayout page)
    {
        overlay = page;
        ChartJob.Changed -= OnJob;
        ChartJob.Changed += OnJob;
        ChartSend.Changed -= OnSend;
        ChartSend.Changed += OnSend;
        beat.Go();
        OnJob();
        OnSend();
    }

    public void Pause()
    {
        listening.Left();
        beat.Hold();
        ChartJob.Changed -= OnJob;
        ChartSend.Changed -= OnSend;
    }

    private void OnJob()
    {
        if (ChartJob.Finished is { } done)
        {
            ChartJob.Finished = null;
            if (track?.Id == done.Id && !published.IsOpen)
            {
                Load(done);
            }
            else
            {
                var (headline, detail) = ChartWords.Ready(done.DisplayTitle);
                DogEar.SetNotice(host, overlay, ReadyKey, new DogEar.Notice(headline, detail, DogEar.Hues.Resolved, ChartWords.Open, () =>
                {
                    DogEar.SetNotice(host, overlay, ReadyKey, null);
                    Open(done, "Playing", () => Changed?.Invoke());
                    if (published.IsOpen)
                    {
                        ChartInstead();
                    }
                }));
            }
        }

        if (IsOpen && chart is null && !published.IsOpen)
        {
            Changed?.Invoke();
        }
    }

    private void Load(Track song)
    {
        lookingForWords = true;
        findingWords = Task.Run(async () =>
        {
            SongChart? made = null;
            try
            {
                made = library.Charts.Load(song.Id);
            }
            catch (Exception e)
            {
                AudioDiagnostics.LogWarning("Chart", "Opening a chart failed", e);
            }

            Show(() =>
            {
                chart = made;
                onPianoScore = made?.Piece == PieceKind.Piano;
                problem = made is null ? "This chart couldn’t be opened." : null;
            });
            var found = made is null
                ? Lyrics.None
                : await lyrics.FetchAsync(song.ArtistName, song.Title, song.AlbumName, song.Duration, CancellationToken.None);
            Show(() =>
            {
                (words, lookingForWords, keepPlace) = (found, false, true);
                if (chart is { } open)
                {
                    var named = SectionFinder.Named(open, found) ?? open;
                    named = named with { Piece = PieceFinder.Of(song, named, found) ?? named.Piece };
                    if (named != open)
                    {
                        chart = named;
                        Save(song, named);
                    }
                }
            });
            return found;
        });

        void Show(Action change) => host.RunOnUiThread(() =>
        {
            if (track?.Id == song.Id)
            {
                change();
                Changed?.Invoke();
            }
        });
    }

    // ---- The page ----

    public View BuildView(FrameLayout page, BinderArea area)
    {
        (overlay, tab, drawnPlaying) = (page, area, IsPlayingHere);
        followed.Clear();
        if (published.IsOpen)
        {
            return published.BuildView(tab);
        }

        var column = new LinearLayout(host) { Orientation = Orientation.Vertical };
        var gap = PaperTheme.Dp(host, DesignTokens.Space.X1);
        column.SetPadding(gap, 0, gap, PaperTheme.Dp(host, DesignTokens.Space.X6));
        if (chart is { } made)
        {
            var part = onPianoScore ? ChartPart.Piano : PartOf(made);
            if (!onPianoScore)
            {
                column.AddView(PartChips(ChartPages.Parts(made), part));
            }
            switch (part)
            {
                case ChartPart.Piano when onPianoScore:
                    Paste(column, Sheet(made, part, null, ScoreSheet.PianoSpaceDp), 0.2f);
                    break;
                case ChartPart.Bass:
                    Paste(column, Sheet(made, part, ChartPages.BassHeading, ScoreSheet.LineSpaceDp), -0.3f);
                    break;
                case ChartPart.AltoSax:
                    Paste(column, Sheet(made, part, ChartPages.AltoHeading, ScoreSheet.LineSpaceDp), 0.3f);
                    break;
                case ChartPart.Guitar:
                    BuildGuitar(column, made);
                    break;
                case ChartPart.Singing:
                    BuildSinging(column, made);
                    break;
                case ChartPart.Piano when Sketch.Is(made):
                    BuildSketch(column, made);
                    break;
                default:
                    Paste(column, Bars(made, ChartPart.Piano, hint: true), -0.4f);
                    Paste(column, PianoChords(made), 0.3f);
                    break;
            }
        }
        else if (IsListening)
        {
            BuildListening(column);
        }
        else if (IsWorking)
        {
            BuildWorking(column, ChartJob.Current!);
        }
        else
        {
            column.AddView(problem is { } said ? PaperUi.ProblemLine(host, said) : PaperUi.StatusLine(host, "Opening the chart"));
        }

        var at = keepPlace ? scroll?.ScrollY ?? 0 : 0;
        keepPlace = false;
        scroll = new ScrollView(host);
        scroll.AddView(column);
        if (at > 0)
        {
            var turned = scroll;
            turned.Post(() => turned.ScrollTo(0, at));
        }
        return scroll;
    }

    private static ChartPart PartOf(SongChart made)
    {
        var parts = ChartPages.Parts(made);
        return parts.Contains(MusicSettingsStore.ChartPart) ? MusicSettingsStore.ChartPart : parts[0];
    }

    // A part engraved on a sheet of its own.
    private PastedSheet Sheet(SongChart kept, ChartPart part, string? heading, float space)
    {
        var made = Written(kept);
        if (written is not { } set || set.Chart != made || set.Words != words || set.Part != part)
        {
            written = set = (made, words, part, part switch
            {
                ChartPart.Bass => ScoreParts.Bass(made),
                ChartPart.AltoSax => ScoreParts.Alto(made),
                _ => ScoreParts.Piano(made, words),
            });
        }

        var pasted = new PastedSheet(host, 0);
        if (heading is not null)
        {
            pasted.AddView(PaperUi.Heading(host, heading));
        }
        SayAsRecorded(pasted, made != kept);
        AddMusic(pasted, set.Score, space);
        beat.Follow(pasted);
        return pasted;
    }

    private void SayAsRecorded(PastedSheet pasted, bool moved)
    {
        if (moved)
        {
            pasted.AddView(PaperUi.Secondary(host, ChartPages.WrittenAsRecorded));
        }
    }

    private void AddMusic(PastedSheet pasted, WrittenScore score, float space)
    {
        var music = new ScoreSheet(host, score, space, tab.Hue);
        pasted.AddView(music, new LinearLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.WrapContent));
        followed.Add(music.Follow);
    }

    // Many players (board 15): the tune written out where one is heard, and bars where only the chords are.
    private void BuildSketch(LinearLayout column, SongChart kept)
    {
        var said = new PastedSheet(host, 0);
        said.AddView(PaperUi.Heading(host, Sketch.Heading));
        said.AddView(PaperUi.Secondary(host, Sketch.Why));
        Paste(column, said, -0.3f);

        var made = Written(kept);
        if (sketched is not { } set || set.Chart != made)
        {
            sketched = set = (made, Sketch.Of(made));
        }

        var pasted = new PastedSheet(host, 0);
        SayAsRecorded(pasted, made != kept);
        var grids = BarGrid.Of(made);
        foreach (var section in set.Sections)
        {
            pasted.AddView(SectionName(made, section.Section));
            if (section.Music is { } music)
            {
                AddMusic(pasted, music, ScoreSheet.PianoSpaceDp);
            }
            else
            {
                AddBars(pasted, made, ChartPart.Piano, grids[section.Section], follows: true);
            }
        }
        Paste(column, pasted, 0.2f);
        beat.Follow(pasted);
    }

    // ---- Following along (boards 5 and 9 to 11) ----

    // Each moves its band to the bar it is told and hands back the line it has just reached, if it has.
    private readonly List<Func<int, View?>> followed = [];
    private bool drawnPlaying;

    /// <summary>Whether the page is written music, or the sketch that stands in for it, and so follows the song where it is.</summary>
    private bool IsEngraved(SongChart made) => onPianoScore || PartOf(made) is ChartPart.Bass or ChartPart.AltoSax
        || (PartOf(made) == ChartPart.Piano && Sketch.Is(made));

    private bool IsThisSongOn => track is { } song && playback.CurrentMediaId == song.Id;

    // Asked of what the player was told rather than what it is doing, so a moment's loading doesn't turn the page over and back.
    private bool IsPlayingHere => IsThisSongOn && playback.Controller is
    {
        PlayWhenReady: true, PlaybackState: BasePlayer.InterfaceConsts.StateReady or BasePlayer.InterfaceConsts.StateBuffering,
    };

    /// <summary>The chart an engraved part is written from: in the recording's own key while it plays, since that can't be moved.</summary>
    private SongChart Written(SongChart made) => IsEngraved(made) && IsPlayingHere ? ChartPages.AsRecorded(made) : made;

    // The band goes to the bar being played, and the page to the line it is on.
    private void FollowSheet(double time)
    {
        if (followed.Count == 0 || scroll is not { Height: > 0 } page || chart is not { } made)
        {
            return;
        }

        if (drawnPlaying != IsPlayingHere)
        {
            keepPlace = true;
            Changed?.Invoke();
            return;
        }

        var at = IsThisSongOn ? made.Grid.BeatAt(time) : -1;
        var bar = at < 0 ? -1 : at / made.Grid.BeatsInBar;
        if (followed.Select(follow => follow(bar)).ToList().OfType<View>().LastOrDefault() is { } line && drawnPlaying)
        {
            using var box = new Android.Graphics.Rect(0, 0, line.Width, line.Height);
            page.OffsetDescendantRectToMyCoords(line, box);
            page.SmoothScrollTo(0, Math.Max(0, box.Top - (page.Height / 3)));
        }
    }

    /// <summary>Plays the song with the page following it: the written parts here, the chords on Playing.</summary>
    private void StartFollowing()
    {
        var song = track!;
        passage++; // a bar being heard would stop it at the bar's end
        if (!IsThisSongOn)
        {
            library.PlayPassage(song, TimeSpan.Zero);
        }
        else if (playback.Controller is { } controller)
        {
            if (controller.PlaybackState == BasePlayer.InterfaceConsts.StateEnded)
            {
                controller.SeekTo(0);
            }
            controller.Play();
        }

        if (IsEngraved(chart!))
        {
            return; // the clock sees it start, and draws the page again
        }

        Close();
        ShowChords?.Invoke();
        TurnToPlaying?.Invoke();
        Changed?.Invoke();
    }

    public View? BuildBottomBar()
    {
        if (published.IsOpen)
        {
            var sent = SentNow;
            return published.BuildBottomBar(sent is { Sending: true }) is { } acts ? Said(sent, acts) : null;
        }

        if (chart is { } made)
        {
            return ChartBar(made);
        }

        if (IsListening)
        {
            return ListeningBar(track!);
        }

        if (!IsWorking)
        {
            return null;
        }

        return ChartJob.Current!.Problem is null
            ? PaperUi.BottomBar(host,
                PaperUi.SecondaryButton(host, "Stop", () =>
                {
                    GoBack();
                    ChartJob.Stop();
                }),
                PaperUi.PrimaryButton(host, "Back to " + BackTo, () => GoBack()))
            : PaperUi.BottomBar(host, PaperUi.PrimaryButton(host, "Try again", () =>
            {
                // What was heard is still held, so only a recording with nothing in it has to be heard again.
                var (song, heard, silent) = (track!, ChartJob.Current!.Heard, ChartJob.Current.Problem == ChartWords.NothingHeard);
                ChartJob.Stop();
                if (heard is null || silent)
                {
                    Make(song);
                }
                else
                {
                    ChartJob.Start(host, library.Charts, song, heard);
                }
            }));
    }

    // The send, and what became of the last one over it.
    private View ChartBar(SongChart made)
    {
        var sent = SentNow;
        var send = PaperUi.SecondaryButton(host, TabletPages.Send, AskWhichParts);
        send.Enabled = sent is not { Sending: true };
        var engraved = IsEngraved(made);
        var bar = PaperUi.BottomBar(host, send,
            !engraved && PartOf(made) == ChartPart.Piano ? PaperUi.PrimaryButton(host, ChartPages.PianoScore, () =>
            {
                onPianoScore = true;
                Changed?.Invoke();
            })
            : engraved && drawnPlaying ? PaperUi.PrimaryButton(host, "Pause", () => playback.Controller?.Pause())
            : PaperUi.PrimaryButton(host, ChartPages.FollowAlong, StartFollowing));
        return Said(sent, bar);
    }

    private ChartSend.State? SentNow => ChartSend.Current is { } last && last.Track.Id == track!.Id ? last : null;

    private View Said(ChartSend.State? sent, View bar)
    {
        if (sent is null)
        {
            return bar;
        }

        var column = new LinearLayout(host) { Orientation = Orientation.Vertical };
        var said = PaperUi.StatusLine(host, sent.Said);
        var edge = PaperTheme.Dp(host, DesignTokens.Shape.ScreenEdgeDp);
        said.SetPadding(edge, PaperTheme.Dp(host, DesignTokens.Space.X2), edge, 0);
        column.AddView(said);
        column.AddView(bar);
        return column;
    }

    // ---- To the reMarkable (board 13) ----

    private bool IsPaired()
    {
        if (!TabletPairing.IsPaired)
        {
            ActionCard.Show(host, overlay, TabletPages.NotPairedTitle, TabletPages.NotPaired,
                new CardAction("Open Settings", () => TurnToSettings?.Invoke(), Lead: true));
            return false;
        }
        return true;
    }

    // As it is: no parts to choose from.
    private void SendPublished(string pages)
    {
        if (IsPaired())
        {
            ChartSend.StartPublished(track!, pages);
        }
    }

    private void AskWhichParts()
    {
        if (!IsPaired())
        {
            return;
        }

        var (song, made) = (track!, chart!);
        var parts = TabletPages.Parts(made);
        var last = MusicSettingsStore.TabletParts;
        ActionCard.ChooseMany(host, overlay, TabletPages.Send, TabletPages.Which,
            [.. parts.Select(part => TabletPages.Name(part, words.Timed, Sketch.Is(made)))], "Send", picked =>
            {
                if (picked.Count == 0)
                {
                    return;
                }
                List<TabletPart> chosen = [.. picked.Select(at => parts[at])];
                MusicSettingsStore.TabletParts = chosen;
                ChartSend.Start(song, made, findingWords, chosen);
            }, [.. parts.Select(part => last is null || last.Contains(part))]);
    }

    private void OnSend()
    {
        if (ChartSend.Current is { Problem: { } said } failed)
        {
            ChartSend.PutAway();
            DogEar.SetNotice(host, overlay, NotSentKey, new DogEar.Notice(
                failed.NotSent, said, DogEar.Hues.Problem, "Try again", () =>
                {
                    DogEar.SetNotice(host, overlay, NotSentKey, null);
                    ChartSend.Again(failed);
                }));
        }
        if (IsOpen && (chart is not null || published.IsOpen))
        {
            keepPlace = true;
            Changed?.Invoke();
        }
    }

    // ---- Listening (boards 2 and 3) ----

    private TextView? saying;
    private LoudnessView? hearing;
    private TextView? clock;

    private void BuildListening(LinearLayout column)
    {
        (saying, hearing, clock) = (null, null, null);
        AddSong(column, track!);
        var phase = listening.Now;
        var sheet = new PastedSheet(host, 0.4f);
        sheet.AddView(phase switch
        {
            ChartListening.Phase.Hearing => saying = PaperUi.StatusLine(host, ListeningWords.Say(listening.Room, listening.HasStarted)),
            ChartListening.Phase.Waiting => PaperUi.StatusLine(host, listening.Say),
            _ => PaperUi.ProblemLine(host, listening.Say),
        });
        if (phase is ChartListening.Phase.Hearing or ChartListening.Phase.Asking)
        {
            sheet.AddView(hearing = new LoudnessView(host, listening.Strokes, Loudness.Strokes, tab.Hue), new LinearLayout.LayoutParams(
                ViewGroup.LayoutParams.MatchParent, PaperTheme.Dp(host, LoudnessView.HeightDp)));
            sheet.AddView(clock = PaperUi.Secondary(host, ListeningWords.At(listening.At, track!.Duration)));
        }
        Paste(column, sheet);

        if (phase != ChartListening.Phase.Stopped)
        {
            var told = new PastedSheet(host, -0.3f);
            told.AddView(PaperUi.Body(host, phase != ChartListening.Phase.Asking ? ListeningWords.HowItWorks
                : listening.Loud.Count > 0 ? ListeningWords.LoudChoice : ListeningWords.FaintChoice));
            Paste(column, told);
        }
    }

    // A little more has been heard: the page's own views change, so nothing is redrawn or read out again.
    private void ShowHeard()
    {
        if (!IsListening)
        {
            return;
        }

        var said = ListeningWords.Say(listening.Room, listening.HasStarted);
        if (saying is { } line && line.Text != said)
        {
            line.Text = said;
        }
        hearing?.Show(listening.Strokes);
        if (clock is { } time)
        {
            time.Text = ListeningWords.At(listening.At, track!.Duration);
        }
    }

    private View ListeningBar(Track song) => listening.Now switch
    {
        ChartListening.Phase.Hearing => PaperUi.BottomBar(host, PaperUi.PrimaryButton(host, ListeningWords.Stop, () => GoBack())),
        ChartListening.Phase.Asking => PaperUi.BottomBar(host,
            PaperUi.SecondaryButton(host, ListeningWords.MakeAnyway, listening.MakeAnyway),
            PaperUi.PrimaryButton(host, ListeningWords.Again, () => listening.Begin(song))),
        ChartListening.Phase.Waiting => PaperUi.BottomBar(host, PaperUi.PrimaryButton(host, ListeningWords.Begin, () => listening.Begin(song))),
        _ => PaperUi.BottomBar(host, PaperUi.PrimaryButton(host, ListeningWords.Again, () => listening.Begin(song))),
    };

    // The song on its slip, with its cover taped beside it.
    private void AddSong(LinearLayout column, Track song)
    {
        var row = new LinearLayout(host) { Orientation = Orientation.Horizontal };
        row.SetClipChildren(false);
        var slip = new PastedSheet(host, -0.5f);
        slip.AddView(PaperUi.Title(host, song.DisplayTitle));
        slip.AddView(PaperUi.Secondary(host, song.DisplayArtist));
        row.AddView(slip, Fills());
        var cover = new TapedClipping(host, song.DisplayAlbum, taped: true, acrossTheTop: true) { ImportantForAccessibility = ImportantForAccessibility.NoHideDescendants };
        var size = PaperTheme.Dp(host, DesignTokens.Notebook.UpNextDp) + (2 * TapedClipping.Overhang(host));
        cover.Window.SetArtwork(CoverCache.Get(song.ArtRef, size));
        row.AddView(cover, new LinearLayout.LayoutParams(size, size));
        Paste(column, row);
    }

    private void BuildWorking(LinearLayout column, ChartJob.State job)
    {
        AddSong(column, job.Track);
        var doing = new PastedSheet(host, 0.4f);
        doing.AddView(job.Problem is { } said ? PaperUi.ProblemLine(host, said) : PaperUi.StatusLine(host, ChartWords.Doing(job.Step)));
        if (job.Strokes is { } strokes)
        {
            doing.AddView(new LoudnessView(host, strokes, tab.Hue), new LinearLayout.LayoutParams(
                ViewGroup.LayoutParams.MatchParent, PaperTheme.Dp(host, LoudnessView.HeightDp)));
        }
        if (job.Track.Duration > TimeSpan.Zero)
        {
            doing.AddView(PaperUi.Secondary(host, $"The whole song, {PlaybackTimeline.Elapsed(job.Track.Duration)}"));
        }
        Paste(column, doing);
        if (job.Problem is not null)
        {
            return;
        }

        var steps = new PastedSheet(host, -0.3f);
        for (var at = job.Heard is null ? 0 : 1; at < ChartWords.Steps.Count; at++)
        {
            var row = Row();
            var state = ChartWords.State(at, job.Step);
            row.AddView(PaperUi.Body(host, ChartWords.Steps[at]), Fills());
            if (state is not null)
            {
                var label = PaperUi.Label(host, state);
                label.SetTextColor(tab.Hue);
                row.AddView(label);
            }
            steps.AddView(row);
        }
        Paste(column, steps);
    }

    private View PartChips(IReadOnlyList<ChartPart> parts, ChartPart on)
    {
        var chips = new WrapRow(host, PaperTheme.Dp(host, DesignTokens.Space.X2));
        foreach (var part in parts)
        {
            chips.AddView(Chip(ChartPages.PartName(part), part == on, () =>
            {
                MusicSettingsStore.ChartPart = part;
                Changed?.Invoke();
            }));
        }
        return chips;
    }

    private Button Chip(string label, bool on, Action pick)
    {
        var chip = PaperUi.QuietButton(host, label, pick);
        chip.Background = PaperUi.FilterChip(host, tab.Hue, tab.Hue, on);
        chip.SetTextColor(PaperTheme.Ink);
        chip.Selected = on;
        var x = PaperTheme.Dp(host, DesignTokens.Space.X3);
        chip.SetPadding(x, 0, x, 0);
        return chip;
    }

    private void BuildGuitar(LinearLayout column, SongChart made)
    {
        var capo = ChartPages.CapoOf(made);
        Paste(column, Stepper(ChartPages.CapoHeading(capo), ChartPages.CapoLine(made),
            capo > 0 ? ("Move the capo down a fret", () => Keep(made with { Capo = capo - 1 })) : null,
            capo < Capo.Highest ? ("Move the capo up a fret", () => Keep(made with { Capo = capo + 1 })) : null), 0.3f);
        Paste(column, Bars(made, ChartPart.Guitar, hint: true), -0.4f);

        var shapes = new PastedSheet(host, 0.2f);
        foreach (var three in ChartPages.Used(made).Chunk(3))
        {
            var row = new LinearLayout(host) { Orientation = Orientation.Horizontal };
            for (var at = 0; at < 3; at++)
            {
                var cell = new LinearLayout(host) { Orientation = Orientation.Vertical };
                cell.SetGravity(GravityFlags.CenterHorizontal);
                if (at < three.Length)
                {
                    var name = three[at].Moved(-capo).Name(made.PlayedKey.Moved(-capo));
                    var heading = ChordName(name);
                    heading.ImportantForAccessibility = ImportantForAccessibility.No; // the diagram says it
                    cell.AddView(heading);
                    cell.AddView(new FretView(host, GuitarShapes.For(three[at].Moved(-capo)), name, tab.Hue), new LinearLayout.LayoutParams(
                        PaperTheme.Dp(host, FretView.WidthDp), PaperTheme.Dp(host, FretView.HeightDp)));
                }
                row.AddView(cell, Fills());
            }
            shapes.AddView(row, new LinearLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.WrapContent)
            {
                BottomMargin = PaperTheme.Dp(host, DesignTokens.Space.X2),
            });
        }
        Paste(column, shapes);
    }

    private void BuildSinging(LinearLayout column, SongChart made)
    {
        Paste(column, Stepper($"In {made.PlayedKey.Name}", ChartPages.MovedLine(made.Moved),
            made.Moved > -ChartPages.FurthestMove ? ("Move the key down a half step", () => Keep(made with { Moved = made.Moved - 1 })) : null,
            made.Moved < ChartPages.FurthestMove ? ("Move the key up a half step", () => Keep(made with { Moved = made.Moved + 1 })) : null), -0.3f);

        if (!words.Timed)
        {
            column.AddView(PaperUi.StatusLine(host, lookingForWords ? "Looking for the words" : ChartPages.NoTimedWords));
            Paste(column, Bars(made, ChartPart.Singing, hint: true), 0.3f);
            return;
        }

        var sheet = new PastedSheet(host, 0.3f);
        var grids = BarGrid.Of(made);
        foreach (var section in SungLines.Find(made, words))
        {
            sheet.AddView(SectionName(made, section.Section));
            if (section.Lines.Count == 0)
            {
                AddBars(sheet, made, ChartPart.Singing, grids[section.Section]);
                continue;
            }

            foreach (var line in section.Lines)
            {
                sheet.AddView(SungLineRow(made, line), new LinearLayout.LayoutParams(
                    ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.WrapContent)
                {
                    BottomMargin = PaperTheme.Dp(host, DesignTokens.Space.X3),
                });
            }
        }
        Paste(column, sheet);
    }

    private View SungLineRow(SongChart made, SungLine line)
    {
        var row = new WrapRow(host, PaperTheme.Dp(host, DesignTokens.Space.X1));
        foreach (var piece in line.Pieces)
        {
            var name = piece.Chord is { } at ? ChartPages.Name(made, ChartPart.Singing, made.Chords[at].Chord) : string.Empty;
            var over = ChordName(name);
            over.SetTextColor(tab.Hue);
            var under = PaperUi.Body(host, piece.Text);
            under.SetTextSize(Android.Util.ComplexUnitType.Sp, DesignTokens.TypeSp.Heading);
            var cell = new LinearLayout(host) { Orientation = Orientation.Vertical };
            cell.AddView(over);
            cell.AddView(under);
            cell.SetPadding(0, 0, PaperTheme.Dp(host, DesignTokens.Space.X1), 0);
            if (piece.Chord is { } chord)
            {
                cell.SetMinimumWidth(PaperTheme.Dp(host, DesignTokens.Shape.TouchTargetDp));
                cell.Clickable = true;
                cell.Click += (_, _) => AskChord(chord, made.Chords[chord].Beat / made.Grid.BeatsInBar, overWords: true);
                cell.ContentDescription = $"{name}{(made.Chords[chord].Sure ? string.Empty : ", not sure")}. {piece.Text}";
            }
            row.AddView(cell);
        }
        return row;
    }

    // ---- The bars ----

    private View Bars(SongChart made, ChartPart part, bool hint)
    {
        var sheet = new PastedSheet(host, 0);
        foreach (var grid in BarGrid.Of(made))
        {
            sheet.AddView(SectionName(made, grid.Section));
            AddBars(sheet, made, part, grid);
        }
        if (hint)
        {
            var said = PaperUi.Secondary(host, made.Chords.Any(chord => !chord.Sure) ? ChartPages.UnsureHint : ChartPages.TapHint);
            said.SetPadding(0, PaperTheme.Dp(host, DesignTokens.Space.X2), 0, 0);
            sheet.AddView(said);
        }
        return sheet;
    }

    /// <param name="follows">Whether the band moves over the bars as the song plays.</param>
    private void AddBars(LinearLayout sheet, SongChart made, ChartPart part, BarGrid grid, bool follows = false)
    {
        for (var line = 0; line < grid.Rows.Count; line++)
        {
            var row = new LinearLayout(host) { Orientation = Orientation.Horizontal, WeightSum = BarGrid.BarsInALine };
            for (var at = 0; at < grid.Rows[line].Count; at++)
            {
                row.AddView(BarCellView(made, part, grid.Rows[line][at], top: line == 0, last: at == grid.Rows[line].Count - 1),
                    new LinearLayout.LayoutParams(0, PaperTheme.Dp(host, DesignTokens.Shape.TouchTargetDp)) { Weight = 1 });
            }
            if (follows)
            {
                followed.Add(FollowRow(row, grid.Rows[line][0].Bar));
            }
            sheet.AddView(row);
        }
    }

    // Its band goes behind the bar's own rules, by drawing the cell over it.
    private Func<int, View?> FollowRow(LinearLayout row, int first)
    {
        var on = -1;
        return bar =>
        {
            var here = bar >= first && bar < first + row.ChildCount ? bar - first : -1;
            if (here == on)
            {
                return null;
            }

            if (row.GetChildAt(on) is { Background: LayerDrawable banded } before)
            {
                before.Background = banded.GetDrawable(1);
            }
            if (row.GetChildAt(here) is { Background: { } rules } cell)
            {
                cell.Background = new LayerDrawable([PaperUi.Highlight(host, tab.Hue), rules]);
            }
            var arrived = on < 0;
            on = here;
            return here >= 0 && arrived ? row : null;
        };
    }

    private TextView BarCellView(SongChart made, ChartPart part, BarCell bar, bool top, bool last)
    {
        var names = bar.Chords.Select(at => ChartPages.Name(made, part, made.Chords[at].Chord)).ToList();
        var said = bar.Blank ? ChartPages.BarNotHeard : string.Join(' ', names);
        var cell = ChordName(said);
        cell.Gravity = GravityFlags.Center;
        cell.SetMaxLines(2);
        if (bar.Blank || names.Count > 1 || said.Length > 5)
        {
            cell.SetTextSize(Android.Util.ComplexUnitType.Sp, DesignTokens.TypeSp.Label);
        }
        if (bar.Blank)
        {
            cell.Typeface = PaperTheme.SansRegular(host);
            cell.SetTextColor(PaperTheme.ProblemText);
        }

        var unsure = !bar.Blank && bar.Chords.Any(at => !made.Chords[at].Sure);
        cell.Background = new BarRules(host, top, last, unsure);
        cell.ContentDescription = $"Bar {bar.Bar + 1}, {(bar.Blank ? "not heard" : names.Count == 0 ? "no chord" : string.Join(", ", names))}{(unsure ? ", not sure" : string.Empty)}";
        cell.Clickable = true;
        cell.Click += (_, _) => AskBar(bar);
        return cell;
    }

    private View SectionName(SongChart made, int section)
    {
        var name = made.Sections[section].Name;
        var heading = PaperUi.Heading(host, name);
        heading.Gravity = GravityFlags.CenterVertical;
        heading.SetMinimumHeight(PaperTheme.Dp(host, DesignTokens.Shape.TouchTargetDp));
        heading.ContentDescription = $"{name}, tap to rename";
        heading.Clickable = true;
        heading.Click += (_, _) => ActionCard.AskText(host, overlay, "Name this section", $"From bar {made.Sections[section].Bar + 1}", "Verse 1", name, "Rename", typed =>
        {
            if (typed.Trim().Length == 0)
            {
                return "Give it a name first.";
            }

            Change(ChartEdits.Rename(chart!, section, typed), $"Renamed to {typed.Trim()}.");
            return null;
        });
        return heading;
    }

    private View PianoChords(SongChart made)
    {
        var sheet = new PastedSheet(host, 0);
        var chords = ChartPages.Used(made);
        var positions = PianoHands.Positions(chords);
        for (var at = 0; at < chords.Count; at++)
        {
            sheet.AddView(KeyboardRow(chords[at], made.PlayedKey, positions[at]));
        }
        return sheet;
    }

    private LinearLayout KeyboardRow(Chord chord, MusicKey key, IReadOnlyList<int> position)
    {
        var (name, notes) = (chord.Name(key), ChartPages.Notes(chord, key, position));
        var row = Row();
        var said = new LinearLayout(host) { Orientation = Orientation.Vertical };
        said.AddView(ChordName(name));
        said.AddView(PaperUi.Secondary(host, notes));
        row.AddView(said, Fills());
        var keys = new KeyboardView(host, position, $"{name}, {notes}", tab) { ImportantForAccessibility = ImportantForAccessibility.No };
        row.AddView(keys, new LinearLayout.LayoutParams(PaperTheme.Dp(host, KeyboardView.WidthDp), PaperTheme.Dp(host, KeyboardView.HeightDp)));
        return row;
    }

    // ---- Putting it right (board 12) ----

    private void AskBar(BarCell bar)
    {
        if (bar.Blank || bar.Chords.Count == 0)
        {
            ActionCard.Show(host, overlay, $"Bar {bar.Bar + 1}", bar.Blank ? ChartPages.NotHeard : null,
                new CardAction("Put in a chord", () => PickChord(bar.Bar, null, chord => ChartEdits.Fill(chart!, bar.Bar, chord)), Lead: true),
                new CardAction("Play this bar", () => PlayBar(bar.Bar)));
            return;
        }

        if (bar.Chords.Count == 1)
        {
            AskChord(bar.Chords[0], bar.Bar, overWords: false);
            return;
        }

        var part = MusicSettingsStore.ChartPart;
        ActionCard.Show(host, overlay, $"Bar {bar.Bar + 1}", "Which chord?",
            [.. bar.Chords.Select(at => new CardAction(ChartPages.Name(chart!, part, chart!.Chords[at].Chord), () => AskChord(at, bar.Bar, overWords: false)))]);
    }

    private void AskChord(int index, int bar, bool overWords)
    {
        var (made, part) = (chart!, MusicSettingsStore.ChartPart);
        var placed = made.Chords[index];
        var rows = new LinearLayout(host) { Orientation = Orientation.Vertical };
        foreach (var heard in placed.Others.Prepend(placed.Chord).Distinct().Take(3))
        {
            rows.AddView(ChoiceRow(made, part, heard, () => Put(ChartEdits.Fix(chart!, bar, index, heard), made, part, heard)));
        }

        AddRow("Another chord", () => PickChord(bar, placed.Chord, chord => ChartEdits.Fix(chart!, bar, index, chord)));
        if (overWords)
        {
            if (SungLines.CanMove(made, words, index, -1))
            {
                AddRow("Move it a word earlier", () => Change(ChartEdits.MoveWords(chart!, index, -1), "Moved a word earlier."));
            }
            if (SungLines.CanMove(made, words, index, 1))
            {
                AddRow("Move it a word later", () => Change(ChartEdits.MoveWords(chart!, index, 1), "Moved a word later."));
            }
        }
        AddRow("Play this bar", () => PlayBar(bar));
        ActionCard.ShowBody(host, overlay, $"Bar {bar + 1}", ChartPages.Heard(placed, ChartPages.Name(made, part, placed.Chord)), rows);

        void AddRow(string label, Action act)
        {
            var row = PaperUi.Body(host, label);
            row.Gravity = GravityFlags.CenterVertical;
            row.SetMinimumHeight(PaperTheme.Dp(host, DesignTokens.Shape.TouchTargetDp));
            Presses(row, act);
            rows.AddView(row);
        }
    }

    // A likely chord with how it is played: the keys, or the guitar's shape.
    private View ChoiceRow(SongChart made, ChartPart part, Chord heard, Action choose)
    {
        var by = ChartPages.Shift(made, part);
        var (chord, key) = (heard.Moved(by), made.Key.Moved(by));
        LinearLayout row;
        if (part == ChartPart.Guitar)
        {
            row = Row();
            row.AddView(ChordName(chord.Name(key)), Fills());
            row.AddView(new FretView(host, GuitarShapes.For(chord), chord.Name(key), tab.Hue), new LinearLayout.LayoutParams(
                PaperTheme.Dp(host, FretView.WidthDp), PaperTheme.Dp(host, FretView.HeightDp)));
        }
        else
        {
            row = KeyboardRow(chord, key, PianoHands.Positions([chord])[0]);
        }
        Presses(row, choose);
        return row;
    }

    /// <summary>Any chord at all: its root, its kind, and the note under it when that isn't the root.</summary>
    private void PickChord(int bar, Chord? now, Func<Chord, SongChart> put)
    {
        var (made, part) = (chart!, MusicSettingsStore.ChartPart);
        var by = ChartPages.Shift(made, part);
        var key = made.Key.Moved(by);
        var picked = now?.Moved(by) ?? new Chord(key.Tonic, key.Minor ? ChordKind.Minor : ChordKind.Major);
        var body = new LinearLayout(host) { Orientation = Orientation.Vertical };
        Fill();
        ActionCard.ShowBody(host, overlay, "Another chord", $"Bar {bar + 1}", body,
            new CardButton("Cancel", () => { }),
            new CardButton("Put it in", () => Put(put(picked.Moved(-by)), made, part, picked.Moved(-by)), Primary: true));

        void Fill()
        {
            body.RemoveAllViews();
            body.AddView(KeyboardRow(picked, key, PianoHands.Positions([picked])[0]));
            var notes = Enumerable.Range(0, 12).Select(step => (key.Tonic + step) % 12).ToList();
            Group("Root", notes.Select(note => (new Chord(note, ChordKind.Major).Name(key), note == picked.Root, picked with { Root = note, Bass = null })));
            Group("Kind", Enum.GetValues<ChordKind>().Select(kind => (ChartPages.KindName(kind), kind == picked.Kind, picked with { Kind = kind })));
            Group("Bass note", notes.Select(note => (picked.NoteName(key, note), note == picked.Lowest, picked with { Bass = note == picked.Root ? null : note })));
        }

        void Group(string name, IEnumerable<(string Name, bool On, Chord Chord)> choices)
        {
            var label = PaperUi.Label(host, name);
            label.SetPadding(0, PaperTheme.Dp(host, DesignTokens.Space.X2), 0, PaperTheme.Dp(host, DesignTokens.Space.X1));
            body.AddView(label);
            var chips = new WrapRow(host, PaperTheme.Dp(host, DesignTokens.Space.X1));
            foreach (var (choice, on, chord) in choices)
            {
                chips.AddView(Chip(choice, on, () =>
                {
                    picked = chord;
                    Fill();
                }));
            }
            body.AddView(chips);
        }
    }

    private void Put(SongChart changed, SongChart before, ChartPart part, Chord chord) =>
        Change(changed, $"Changed to {ChartPages.Name(before, part, chord)}.");

    /// <summary>A change of the owner's, kept at once with its undo in the dog-ear.</summary>
    private void Change(SongChart changed, string said)
    {
        var (song, before) = (track!, chart!);
        Keep(changed);
        DogEar.Show(host, overlay, said, () =>
        {
            if (track?.Id == song.Id)
            {
                Keep(before);
            }
            else
            {
                Save(song, before);
            }
        });
    }

    private void Keep(SongChart changed)
    {
        chart = changed;
        Save(track!, changed);
        keepPlace = true;
        Changed?.Invoke();
    }

    private Task saving = Task.CompletedTask;

    // One after another, so the last change made is the one that stays.
    private void Save(Track song, SongChart changed) => saving = saving.ContinueWith(_ =>
    {
        try
        {
            library.Charts.Save(song.Id, changed);
        }
        catch (Exception e)
        {
            AudioDiagnostics.LogWarning("Chart", "Keeping a changed chart failed", e);
            host.RunOnUiThread(() => DogEar.SetNotice(host, overlay, "chart-not-kept", new DogEar.Notice( // not copy: a notice key
                "That change wasn’t kept.", "Score couldn’t write the chart to the phone. Check there’s room, then make the change again.", DogEar.Hues.Problem)));
        }
    }, TaskScheduler.Default);

    // ---- Hearing a bar ----

    private void PlayBar(int bar)
    {
        var (song, grid) = (track!, chart!.Grid);
        var from = TimeSpan.FromSeconds(grid.BarStart(bar));
        var until = TimeSpan.FromSeconds(grid.Beats[(bar + 1) * grid.BeatsInBar]);
        if (playback.CurrentMediaId == song.Id && playback.Controller is { } controller)
        {
            controller.SeekTo((long)from.TotalMilliseconds);
            controller.Play();
        }
        else
        {
            library.PlayPassage(song, from);
        }

        var mine = ++passage;
        var begun = false;
        var waited = 0;
        handler.PostDelayed(Check, PassageCheckMs);

        // Stops at the bar's end, unless the owner has gone on to something else.
        void Check()
        {
            var here = playback.CurrentMediaId == song.Id;
            var at = playback.Position;
            begun = begun || (here && playback.IsPlaying);
            waited += PassageCheckMs;
            if (mine != passage || (begun ? !here || playback.Controller is { PlayWhenReady: false } : waited > LongestStartMs))
            {
                return;
            }

            if (here && begun && at >= until)
            {
                playback.Controller?.Pause();
                return;
            }
            handler.PostDelayed(Check, PassageCheckMs);
        }
    }

    // ---- Pieces ----

    private View Stepper(string heading, string line, (string Said, Action Act)? down, (string Said, Action Act)? up)
    {
        var sheet = new PastedSheet(host, 0);
        var row = Row();
        var said = new LinearLayout(host) { Orientation = Orientation.Vertical };
        said.AddView(PaperUi.Heading(host, heading));
        said.AddView(PaperUi.Secondary(host, line));
        row.AddView(said, Fills());
        Step("−", down, "Can’t go lower");
        Step("+", up, "Can’t go higher");
        sheet.AddView(row);
        return sheet;

        void Step(string glyph, (string Said, Action Act)? step, string atTheEnd)
        {
            var button = PaperUi.IconButton(host, glyph, step?.Said ?? atTheEnd, () => step?.Act());
            button.Background = PaperUi.Chip(host, step is null ? PaperTheme.Hairline : tab.Hue);
            button.Enabled = step is not null;
            row.AddView(button, new LinearLayout.LayoutParams(ViewGroup.LayoutParams.WrapContent, ViewGroup.LayoutParams.WrapContent)
            {
                MarginStart = PaperTheme.Dp(host, DesignTokens.Space.X2),
            });
        }
    }

    // A chord's name: the Serif, but a label rather than a heading of the page.
    private TextView ChordName(string name)
    {
        var view = PaperUi.Heading(host, name);
        view.AccessibilityHeading = false;
        return view;
    }

    private void Presses(View row, Action act)
    {
        row.Clickable = true;
        row.Click += (_, _) =>
        {
            ActionCard.Dismiss(overlay);
            act();
        };
    }

    private LinearLayout Row()
    {
        var row = new LinearLayout(host) { Orientation = Orientation.Horizontal };
        row.SetGravity(GravityFlags.CenterVertical);
        row.SetMinimumHeight(PaperTheme.Dp(host, DesignTokens.Shape.TouchTargetDp));
        var y = PaperTheme.Dp(host, DesignTokens.Space.X1);
        row.SetPadding(0, y, 0, y);
        return row;
    }

    private static LinearLayout.LayoutParams Fills() => new(0, ViewGroup.LayoutParams.WrapContent) { Weight = 1 };

    private void Paste(LinearLayout column, View sheet, float? tilt = null)
    {
        if (tilt is { } turned)
        {
            sheet.Rotation = turned;
        }
        column.AddView(sheet, new LinearLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.WrapContent)
        {
            TopMargin = PaperTheme.Dp(host, DesignTokens.Space.X3),
        });
    }
}
