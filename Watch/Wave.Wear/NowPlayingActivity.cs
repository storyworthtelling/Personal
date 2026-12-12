using Android.App;
using Android.Content;
using Android.OS;
using Android.Views;
using Android.Widget;
using Watch.Domain;
using Watch.Domain.Design;
using Watch.Domain.Kit;
using Watch.Domain.Wave;
using Watch.Ui.Wear;

[assembly: Application(Label = "Wave", Icon = "@mipmap/ic_launcher", AllowBackup = false, Theme = "@android:style/Theme.DeviceDefault.NoActionBar")] // not copy: the app's name, which only the watch's settings and app list show (A48)

namespace Wave.Wear;

/// <summary>
/// Now playing, Wave's home screen (W-6.1.1, A19, A72, A73; mock: screens-r1.html, Wave, round 2): the time at the top, the
/// wave across the face (bright as far as the item has played, its height the volume, flat when paused, dimmed when it
/// cannot play), the title, the artist and the one quiet line under it. A tap on the wave pauses or plays, the left edge goes
/// back and the right edge skips, the crown sets the volume, and a tap on the quiet line moves playback to the other device.
/// What shows and what a touch does are <see cref="NowPlayingScreen"/>'s and <see cref="WaveTaps"/>'s; this only draws,
/// asks the phone on the pool every few seconds while it is on screen and the watch is not the player, and carries a touch
/// out. Nothing here is written down or logged beyond plain lines.
/// </summary>
[Activity(Name = WatchIdentity.WaveNowPlayingName, MainLauncher = true, Exported = true, Icon = "@mipmap/ic_launcher")]
public sealed class NowPlayingActivity : Activity
{
    private static readonly Lock Gathering = new();
    private static Task? gathering;

    private float radius;
    private FrameLayout root = null!;
    private WaveView wave = null!;
    private WatchTextView title = null!;
    private WatchTextView artist = null!;
    private WatchTextView line = null!;
    private WatchTextView sentence = null!;
    private Handler handler = null!;
    private Java.Lang.Runnable ticker = null!;
    private WaveScene? scene;
    private NowPlayingFace? face;
    private WaveReach reach = new(null, false);
    private bool finding = true;
    private bool asking;
    private DateTimeOffset askedAt = DateTimeOffset.MinValue;
    private DateTimeOffset crownUntil = DateTimeOffset.MinValue;
    private double resting = WaveVolume.AmplitudeFor(WaveVolume.Middle);
    private double? ghost;
    private int? crownLevel;
    private DateTimeOffset crownLevelUntil = DateTimeOffset.MinValue;
    private WaveRemote? pendingVolume;
    private bool sendingVolume;

    protected override void OnCreate(Bundle? savedInstanceState)
    {
        base.OnCreate(savedInstanceState);
        var metrics = Resources!.DisplayMetrics!;
        radius = Math.Min(metrics.WidthPixels, metrics.HeightPixels) / 2f;

        root = new FrameLayout(this);
        root.SetBackgroundColor(WatchPaints.Of(WatchTokens.Ground));

        var time = new WatchTimeView(this);
        root.AddView(time, At(ViewGroup.LayoutParams.WrapContent, ViewGroup.LayoutParams.WrapContent, Px(WaveLayout.TimeCentre) - time.LineHeight / 2));

        wave = new WaveView(this) { MarkHold = WaveLayout.MarkHold };
        wave.Tapped += (_, target) => Carry(scene is { } shown && face is { } drawn ? WaveTaps.Tap(shown, drawn, target, WaveSession.NewAct()) : null);
        wave.CrownTurned += (_, _) => Crowned();
        root.AddView(wave, At(ViewGroup.LayoutParams.MatchParent, WaveHeight(), 0));

        title = Words(WatchType.Glance, WatchWeight.SemiBold, 1);
        artist = Words(WatchType.Line, WatchWeight.Regular, 1);
        line = Words(WatchType.Small, WatchWeight.Regular, 1);
        sentence = Words(WatchType.Line, WatchWeight.Regular, WatchText.MaxLines);
        line.Clickable = true;
        line.Focusable = true;
        line.SetMinHeight((int)Math.Ceiling(WatchPaints.TouchTarget(this)));
        line.Click += (_, _) => Carry(scene is { } shown && face is { } drawn ? WaveTaps.Line(shown, drawn, WaveSession.NewAct()) : null);
        // A tap on the title or the artist opens Browse (P14 C4).
        title.Clickable = true;
        artist.Clickable = true;
        title.Click += (_, _) => StartActivity(BrowseActivity.For(this));
        artist.Click += (_, _) => StartActivity(BrowseActivity.For(this));
        root.AddView(title, At(Px(WaveLayout.TextWidth), ViewGroup.LayoutParams.WrapContent, 0));
        root.AddView(artist, At(Px(WaveLayout.TextWidth), ViewGroup.LayoutParams.WrapContent, Px(WaveLayout.ArtistCentre) - artist.LineHeight / 2));
        root.AddView(line, At(Px(WaveLayout.LineWidth), (int)Math.Ceiling(WatchPaints.TouchTarget(this)), Px(WaveLayout.LineCentre) - (int)Math.Ceiling(WatchPaints.TouchTarget(this)) / 2));
        // No mockup draws a sentence on Now playing: it takes the artist's and the line's places, two lines at most.
        root.AddView(sentence, At(Px(WaveLayout.TextWidth), ViewGroup.LayoutParams.WrapContent, Px(WaveLayout.ArtistCentre) - sentence.LineHeight / 2));

        // Library (Phase 2, release 1): the landing page's way into Browse, where it can be seen. The title and artist still lead
        // there too; the controls on the wave are unchanged.
        var library = new WatchPillView(this) { App = WatchApp.Wave, Label = WaveWords.Library, DrawnHeight = Px(WaveLayout.LibraryHeight) };
        library.SetMinWidth(Px(WaveLayout.LibraryWidth / 2));
        library.Click += (_, _) => StartActivity(BrowseActivity.For(this));
        var touch = (int)Math.Ceiling(WatchPaints.TouchTarget(this));
        root.AddView(library, new FrameLayout.LayoutParams(ViewGroup.LayoutParams.WrapContent, touch, GravityFlags.Top | GravityFlags.CenterHorizontal)
        {
            TopMargin = Px(WaveLayout.LibraryCentre) - touch / 2,
        });

        SetContentView(root);
        // The crown reaches the wave: the rotary input goes to the focused view.
        wave.Focusable = true;
        wave.FocusableInTouchMode = true;
        wave.RequestFocus();

        handler = new Handler(Looper.MainLooper!);
        ticker = new Java.Lang.Runnable(Tick);
    }

    protected override void OnResume()
    {
        base.OnResume();
        Draw();
        Ask();
        handler.PostDelayed(ticker, (long)WaveWaits.Redraw.TotalMilliseconds);
    }

    protected override void OnPause()
    {
        handler.RemoveCallbacks(ticker);
        base.OnPause();
    }

    private void Tick()
    {
        Draw();
        if (DateTimeOffset.UtcNow - askedAt >= WaveWaits.PositionEvery)
        {
            Ask();
        }
        handler.PostDelayed(ticker, (long)WaveWaits.Redraw.TotalMilliseconds);
    }

    // ---- drawing ----

    private void Draw()
    {
        var now = DateTimeOffset.UtcNow;
        var phone = WaveSession.Playback.Phone(now);
        scene = new WaveScene(
            WavePlayerService.Current?.Now(), phone.Now, phone.HeardAgo,
            WaveSession.Playback.Queue(WaveMedium.Music), WaveSession.Playback.Queue(WaveMedium.Podcast), WaveSession.Library,
            reach.Near, reach.Reachable, WatchAudio.Headphones(this), WatchAudio.Level(this), finding, WaveSession.Said);
        var drawn = NowPlayingScreen.Of(scene);
        face = drawn;

        var crowning = now < crownUntil;
        wave.Paused = drawn.Flat;
        wave.Progress = drawn.Progress;
        wave.Away = drawn.Dim;
        if (!crowning)
        {
            var level = crownLevel is { } turned && now < crownLevelUntil ? turned : drawn.Volume;
            wave.Amplitude = WaveVolume.AmplitudeFor(level);
            resting = wave.Amplitude;
        }
        wave.Ghost = crowning ? ghost : null;
        Place(wave, Px(crowning ? WaveLayout.CrownWaveCentre : WaveLayout.WaveCentre) - WaveHeight() / 2);

        Show(title, drawn.Title);
        title.SetTextColor(WatchPaints.Of(drawn.Quiet ? WatchTokens.Neutral.Soft : WatchTokens.Neutral.Ink));
        Place(title, Px(crowning ? WaveLayout.CrownTitleCentre : WaveLayout.TitleCentre) - title.LineHeight / 2);

        // A sentence of the quiet line's own words keeps the line's place; any other takes the artist's and the line's.
        var words = drawn.Sentence ?? WaveWords.For(drawn.Line);
        var inLine = words is WaveWords.PlayOnPhone or WaveWords.PlayingOnPhone or WaveWords.NeedsPhone;
        Show(sentence, inLine ? null : words);
        Show(artist, crowning || (!inLine && words is not null) ? null : drawn.Artist);
        Show(line, inLine ? words : null);
        line.SetTextColor(WatchPaints.Of(WatchTokens.Neutral.Soft, words == WaveWords.NeedsPhone ? WatchTokens.Light.WaveNeed : WatchTokens.Light.WaveLine));
        line.Clickable = PlaybackOwner.Tap(drawn.Line) is not null;
        sentence.SetTextColor(WatchPaints.Of(WatchTokens.Neutral.Soft));
    }

    private static void Show(WatchTextView view, string? words)
    {
        if (string.IsNullOrEmpty(words))
        {
            view.Visibility = ViewStates.Gone;
            return;
        }
        view.Label = words;
        view.Visibility = ViewStates.Visible;
    }

    // ---- asking the phone, on the pool ----

    private void Ask()
    {
        if (asking)
        {
            return;
        }
        asking = true;
        askedAt = DateTimeOffset.UtcNow;
        var watchPlays = WavePlayerService.Current?.Now() is { Playing: true };
        var context = ApplicationContext!;
        var asked = Task.Run(async () =>
        {
            var found = await WaveSession.Link.ReachAsync(context);
            if (!found.Reachable)
            {
                return found;
            }
            foreach (var medium in new[] { WaveMedium.Music, WaveMedium.Podcast })
            {
                if ((await WaveSession.Link.AskAsync(context, new QueueAsk(medium))).Answer is WaveQueue queue)
                {
                    WaveSession.Playback.Heard(queue);
                }
            }
            if (!watchPlays && (await WaveSession.Link.AskAsync(context, new PositionAsk())).Answer is WavePosition report)
            {
                WaveSession.Playback.Heard(report, DateTimeOffset.UtcNow);
            }
            Gather(context);
            if ((await WaveSession.Link.AskAsync(context, new SettingsAsk())).Answer is WaveSettings settings)
            {
                WaveSession.Playback.Settings = settings;
            }
            var head = WaveSession.Playback.Queue(WaveMedium.Music).Items.Count > 0 ? WaveMedium.Music : WaveMedium.Podcast;
            WristStarter.Ahead(context, head, null);
            await WaveLogRelay.Paced(context, found);
            return found;
        });
        asked.ContinueWith(
            done =>
            {
                if (done.IsFaulted)
                {
                    WaveLog.Quiet("WAVE asking the phone stopped", done.Exception!.GetBaseException());
                }
                RunOnUiThread(() =>
                {
                    asking = false;
                    finding = false;
                    reach = done.IsCompletedSuccessfully ? done.Result : new WaveReach(null, false);
                    if (!IsFinishing && !IsDestroyed)
                    {
                        Draw();
                    }
                });
            },
            CancellationToken.None,
            TaskContinuationOptions.None,
            TaskScheduler.Default);
    }

    // The library's words (P14 C4, W-6.1.6): each part looked at every LibraryRefresh.Every while Wave is open, and gathered
    // whole only when Score's edition of it changed; what was held stays until the new part is whole.
    private static void Gather(Context context)
    {
        lock (Gathering)
        {
            if (gathering is { IsCompleted: false } || !LibraryRefresh.Due(WaveSession.LibraryCheckedAt, DateTimeOffset.UtcNow))
            {
                return;
            }
            WaveSession.LibraryCheckedAt = DateTimeOffset.UtcNow;
            gathering = Task.Run(async () =>
            {
                foreach (var part in LibraryRefresh.Parts)
                {
                    var looked = await LibraryRefresh.RefreshAsync(WaveSession.Library, part, async ask =>
                    {
                        var reply = await WaveSession.Link.AskAsync(context, ask);
                        return new LibraryAnswer(reply.Answer, reply.Trouble);
                    });
                    if (looked.Outcome == RefreshOutcome.Trouble)
                    {
                        // Looked at again at once next time, not in ten minutes.
                        WaveSession.LibraryCheckedAt = null;
                        WaveLog.Warn("WAVE the library wasn’t gathered; it is asked for again next time");
                        return;
                    }
                }
            });
        }
    }

    // ---- touches ----

    private void Crowned()
    {
        var now = DateTimeOffset.UtcNow;
        if (now >= crownUntil)
        {
            ghost = resting;
        }
        crownUntil = now + WaveLayout.CrownHold;
        var level = WaveVolume.LevelFor(wave.Amplitude);
        crownLevel = level;
        crownLevelUntil = now + WaveLayout.CrownHold + WaveWaits.PositionEvery;
        Carry(scene is { } shown && face is { } drawn ? WaveTaps.Crown(shown, drawn, level, WaveSession.NewAct()) : null);
        handler.PostDelayed(Draw, (long)WaveLayout.CrownHold.TotalMilliseconds + 1);
        Draw();
    }

    private void Carry(WaveAct? act)
    {
        var context = ApplicationContext!;
        switch (act)
        {
            case null:
                return;
            case SayWhy say:
                WaveSession.Said = say.Sentence;
                break;
            case ActHere here:
                WaveSession.Said = null;
                WavePlayerService.Current?.Act(here.Command);
                break;
            case VolumeHere volume:
                WatchAudio.SetLevel(this, volume.Level);
                break;
            case TellPhone { Remote.Command: RemoteCommand.Volume } tell:
                SendVolume(tell.Remote);
                break;
            case TellPhone tell:
                WaveSession.Said = null;
                Then(async () => Plainly(await WaveSession.Link.AskAsync(context, tell.Remote)));
                break;
            case StartHere start:
                WaveSession.Said = WaveWords.Finding;
                Then(() => WristStarter.StartAsync(context, start));
                break;
            case MoveToPhone move:
                var report = WaveSession.Playback.Report(WavePlayerService.Current?.Now(), DateTimeOffset.UtcNow);
                WaveSession.Said = null;
                Then(async () =>
                {
                    await WaveSession.Link.TellAsync(context, report);
                    var reply = await WaveSession.Link.AskAsync(context, move.Remote);
                    if (reply.Answer is RemoteDone { Outcome: RemoteOutcome.Done })
                    {
                        await WristStarter.OnMainAsync(() => WavePlayerService.Current?.HandedToPhone());
                    }
                    return Plainly(reply);
                });
                break;
            case MoveHere move:
                var tappedAt = DateTimeOffset.UtcNow;
                var heardAgo = face?.HeardAgo ?? TimeSpan.Zero;
                WaveSession.Said = null;
                Then(async () =>
                {
                    var reply = await WaveSession.Link.AskAsync(context, move.Remote);
                    if (reply.Answer is not RemoteDone { Outcome: RemoteOutcome.Done })
                    {
                        return Plainly(reply);
                    }
                    return await WristStarter.StartAsync(context, WaveTaps.Arrived(move, heardAgo + (DateTimeOffset.UtcNow - tappedAt)));
                });
                break;
        }
        Draw();
    }

    // The crown's level to the phone: the latest only, one at a time, so a fast turn sends what it ended on.
    private void SendVolume(WaveRemote remote)
    {
        pendingVolume = remote;
        if (sendingVolume)
        {
            return;
        }
        sendingVolume = true;
        SendNextVolume();
    }

    private void SendNextVolume()
    {
        if (pendingVolume is not { } next)
        {
            sendingVolume = false;
            return;
        }
        pendingVolume = null;
        var context = ApplicationContext!;
        Task.Run(() => WaveSession.Link.AskAsync(context, next)).ContinueWith(
            done =>
            {
                if (done.IsFaulted)
                {
                    WaveLog.Quiet("WAVE setting the phone's volume stopped", done.Exception!.GetBaseException());
                }
                RunOnUiThread(SendNextVolume);
            },
            CancellationToken.None,
            TaskContinuationOptions.None,
            TaskScheduler.Default);
    }

    // Work on the pool whose sentence the quiet line says, then the phone is asked again.
    private void Then(Func<Task<string?>> work) =>
        Task.Run(work).ContinueWith(
            done =>
            {
                if (done.IsFaulted)
                {
                    WaveLog.Quiet("WAVE carrying out a touch stopped", done.Exception!.GetBaseException());
                }
                WaveSession.Said = done.IsCompletedSuccessfully ? done.Result : WaveWords.CantPlay;
                RunOnUiThread(() =>
                {
                    if (!IsFinishing && !IsDestroyed)
                    {
                        askedAt = DateTimeOffset.MinValue;
                        Draw();
                        Ask();
                    }
                });
            },
            CancellationToken.None,
            TaskContinuationOptions.None,
            TaskScheduler.Default);

    // A control's answer, said plainly: nothing when it went or there was nothing to do.
    private static string? Plainly(WaveReply reply) => reply switch
    {
        { Answer: RemoteDone { Outcome: RemoteOutcome.Done or RemoteOutcome.Nothing } } => null,
        { Trouble: WaveTrouble.NoPhone } => WaveWords.NeedsPhone,
        _ => WaveWords.CantPlay,
    };

    // ---- layout ----

    private WatchTextView Words(WatchType type, WatchWeight weight, int lines)
    {
        var view = new WatchTextView(this) { Type = type, Weight = weight, Tone = WatchTone.Soft, Visibility = ViewStates.Gone };
        view.SetMaxLines(lines);
        return view;
    }

    // The wave's box: the face's width, tall enough for the tallest wave, its stroke and its glow either side of the middle.
    private int WaveHeight() => (int)Math.Ceiling(2 * radius * (WaveGeometry.Loudest + WaveGeometry.Stroke / 2 + WaveGeometry.Glow));

    private int Px(double fraction) => (int)Math.Round(fraction * radius);

    private static FrameLayout.LayoutParams At(int width, int height, int top) =>
        new(width, height, GravityFlags.Top | GravityFlags.CenterHorizontal) { TopMargin = Math.Max(0, top) };

    private static void Place(View view, int top)
    {
        if (view.LayoutParameters is FrameLayout.LayoutParams placed && placed.TopMargin != Math.Max(0, top))
        {
            placed.TopMargin = Math.Max(0, top);
            view.LayoutParameters = placed;
        }
    }
}
