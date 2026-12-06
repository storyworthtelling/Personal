using Android.App;
using Android.OS;
using Android.Views;
using Android.Widget;
using AndroidX.Activity;
using AndroidX.Wear.Ambient;
using Watch.Domain;
using Watch.Domain.Beat;
using Watch.Domain.Design;
using Watch.Domain.Touch;
using Watch.Ui.Wear;

namespace Beat.Wear;

/// <summary>
/// The session (P14 D3, W-7.1.3, A23, A26; mock: A set, Rest, Done). A set shows the exercise, "Set 2 of 3", the reps or the
/// time to hold, and "Tap anywhere when done"; a tap anywhere ends it. A rest is the ring running down with the time left and
/// what comes next; when it runs out the watch buzzes once (<see cref="WatchTokens.Haptics.RestEnd"/>, O4) and the next set
/// begins, and a tap cuts it short. Stop, at the foot, is undo-first: the ring empties and the session ends as stopped unless
/// it is tapped. Done says how long it took and how many exercises, nothing to praise or score (A29), and the session goes to
/// Constitution (<see cref="HandBack"/>), said as Sending, then Sent, or Waiting when it stays held on the watch. The screen does
/// not swipe away (its theme). Texts are held during a set through the watch's own Do Not Disturb, as far as the owner has
/// allowed it (<see cref="QuietHold"/>).
/// <para>
/// Since D4 (W-7.1.4 to W-7.1.6): the session's exercise runs in Health Services (<see cref="HealthSession"/>), started here off
/// the main thread. A set shows the heart rate under its unit once one is in; a run, a walk, the treadmill, a ride and a row
/// show the run screen instead (mock: A run): the time gone, then cadence, heart rate and distance. What the permissions or the
/// watch left out is one sentence where the heart would be. Ease off (A24) buzzes its own shape at the request-to-talk usage, so
/// it sounds through a set's Do Not Disturb, and shows the words and the heart for <see cref="EaseOffScreen.Shown"/> or until a
/// tap. Every few seconds the beat goes to Wave (<see cref="TempoCourier"/>). A tap during a moving session runs the undo ring
/// before it ends the session as done, since a run is one long set a stray tap would otherwise finish.
/// </para>
/// <para>
/// Since the release D fix round, part 2, the screen only draws: the tick, the readings, the buzzes, the beat to Wave, Do Not
/// Disturb, the checkpoints and the hand-back are the session's foreground service's (<see cref="SessionService"/>), so a screen
/// that goes no longer stops them. A tap or Stop moves the run and nudges the service. It no longer keeps the screen on: when
/// the wrist drops it goes to ambient mode (<c>AmbientLifecycleObserver</c>) and draws once a minute, rather than giving way to
/// the watch face.
/// </para>
/// </summary>
[Activity(Name = WatchIdentity.BeatSessionActivityName, Exported = false, Theme = "@style/BeatSession")]
public sealed class SessionActivity : ComponentActivity
{
    private readonly Handler ticker = new(Looper.MainLooper!);
    private IAmbientLifecycleObserver? ambient;
    private LiveSession? session;
    private FrameLayout root = null!;
    private WatchTextView setName = null!;
    private WatchTextView setLine = null!;
    private WatchTextView setBig = null!;
    private WatchTextView setUnit = null!;
    private WatchTextView setPrompt = null!;
    private WatchTextView setHeart = null!;
    private WatchTextView movingClock = null!;
    private readonly List<(WatchTextView Value, WatchTextView Unit)> movingColumns = [];
    private WatchTextView movingNote = null!;
    private WatchTextView easeOffTitle = null!;
    private WatchTextView easeOffLine = null!;
    private bool finishing;
    private RingView restRing = null!;
    private WatchTextView restHeading = null!;
    private WatchTextView restClock = null!;
    private WatchTextView restNext = null!;
    private WatchTextView stop = null!;
    private UndoRingView stopRing = null!;
    private WatchTextView stopHeading = null!;
    private WatchTextView stopPrompt = null!;
    private BeatGlyphView doneGlyph = null!;
    private WatchTextView doneTitle = null!;
    private WatchTextView doneSummary = null!;
    private WatchTextView doneLine = null!;
    private DateTimeOffset? stoppedAt;
    private bool drawing;

    protected override void OnCreate(Bundle? savedInstanceState)
    {
        base.OnCreate(savedInstanceState);
        session = LiveSession.Current;
        if (session is null)
        {
            Finish();
            return;
        }

        ambient = AmbientLifecycleObserverKt.AmbientLifecycleObserver(this, new Ambient(this));
        Lifecycle.AddObserver(ambient);

        var round = new Round(this);
        root = Screens.Build(this, round);
        root.Clickable = true;
        root.ContentDescription = BeatWords.TapWhenDone;
        root.Click += (_, _) => Tapped();

        restRing = new RingView(this) { App = WatchApp.Beat };
        root.AddView(restRing, new FrameLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.MatchParent));

        setName = Screens.Line(this, root, round, BeatLayout.SetName);
        setName.Weight = WatchWeight.SemiBold;
        setLine = Screens.Line(this, root, round, BeatLayout.SetLine, WatchType.Small, WatchTone.Soft);
        setBig = Screens.Line(this, root, round, BeatLayout.SetBig, WatchType.Glance);
        setBig.Weight = WatchWeight.SemiBold;
        setUnit = Screens.Line(this, root, round, BeatLayout.SetUnit, WatchType.Small, WatchTone.Soft);
        setPrompt = Screens.Line(this, root, round, BeatLayout.SetPrompt, WatchType.Small, WatchTone.Soft);
        setHeart = Screens.Line(this, root, round, BeatLayout.SetHeart, WatchType.Small, WatchTone.Soft);

        movingClock = Screens.Line(this, root, round, BeatLayout.MovingClock, WatchType.Glance);
        movingClock.Weight = WatchWeight.SemiBold;
        var columns = MovingScreen.Of(session.Workout.Kind, TimeSpan.Zero, null, null, 0).Columns;
        var centres = MovingScreen.Centres(columns.Count);
        for (var column = 0; column < columns.Count; column++)
        {
            var value = Screens.Cell(this, root, round, centres[column], BeatLayout.MovingValue, WatchType.Line);
            value.Weight = WatchWeight.SemiBold;
            if (columns[column].Lit)
            {
                value.SetTextColor(WatchPaints.Of(WatchPaints.Glass(WatchApp.Beat, WatchPaints.Now())));
            }
            var unit = Screens.Cell(this, root, round, centres[column], BeatLayout.MovingUnit, WatchType.Small, WatchTone.Soft);
            unit.Label = columns[column].Unit;
            movingColumns.Add((value, unit));
        }
        movingNote = Screens.Line(this, root, round, BeatLayout.MovingNote, WatchType.Small, WatchTone.Soft);

        restHeading = Screens.Line(this, root, round, BeatLayout.RestHeading, WatchType.Small, WatchTone.Soft);
        restHeading.Label = SessionScreen.RestHeading;
        restClock = Screens.Line(this, root, round, BeatLayout.RestClock, WatchType.Glance);
        restClock.Weight = WatchWeight.SemiBold;
        restNext = Screens.Line(this, root, round, BeatLayout.RestNext, WatchType.Small, WatchTone.Soft);

        stop = Screens.Choice(this, root, round, BeatWords.Stop, BeatLayout.Stop);
        stop.Click += (_, _) => AskToStop(false);

        doneGlyph = Screens.Glyph(this, root, round);
        doneTitle = Screens.Line(this, root, round, BeatLayout.DoneTitle, WatchType.Glance);
        doneTitle.Weight = WatchWeight.SemiBold;
        doneSummary = Screens.Line(this, root, round, BeatLayout.DoneSummary, tone: WatchTone.Soft);
        doneLine = Screens.Line(this, root, round, BeatLayout.DoneLine, WatchType.Small, WatchTone.Soft);

        stopRing = new UndoRingView(this) { App = WatchApp.Beat, GlyphCentre = Watch.Domain.Dash.DashLayout.UndoGlyphCentre, Visibility = ViewStates.Gone };
        root.AddView(stopRing, new FrameLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.MatchParent));
        stopHeading = Screens.Line(this, root, round, BeatLayout.DoneTitle, WatchType.Glance);
        stopHeading.Label = BeatWords.Stopping;
        stopPrompt = Screens.Line(this, root, round, BeatLayout.DoneLine, WatchType.Small, WatchTone.Soft);
        stopPrompt.Label = BeatWords.TapToUndo;
        Screens.Show(false, stopHeading, stopPrompt);

        easeOffTitle = Screens.Line(this, root, round, BeatLayout.EaseOffTitle, WatchType.Glance);
        easeOffTitle.Weight = WatchWeight.SemiBold;
        easeOffTitle.Label = BeatWords.EaseOff;
        easeOffLine = Screens.Line(this, root, round, BeatLayout.EaseOffLine, WatchType.Small, WatchTone.Soft);
        Screens.Show(false, easeOffTitle, easeOffLine);

        Render();
    }

    protected override void OnResume()
    {
        base.OnResume();
        SessionService.Changed = Render;
        Watching(true);
        Render();
    }

    protected override void OnPause()
    {
        // The service goes on without the screen: the rest's end, the readings and the beat to Wave are its.
        Watching(false);
        if (SessionService.Changed == Render)
        {
            SessionService.Changed = null;
        }
        base.OnPause();
    }

    protected override void OnDestroy()
    {
        ticker.RemoveCallbacks(Draw);
        base.OnDestroy();
    }

    // Watched (on screen, not ambient): the screen draws as often as the service ticks; else only when the service says.
    private void Watching(bool on)
    {
        var now = on && ambient?.IsAmbient != true;
        SessionService.Watched(now);
        ticker.RemoveCallbacks(Draw);
        drawing = now;
        if (now)
        {
            ticker.PostDelayed(Draw, (long)BeatWaits.Ticker.TotalMilliseconds);
        }
    }

    private void Draw()
    {
        if (!drawing)
        {
            return;
        }
        Render();
        ticker.PostDelayed(Draw, (long)BeatWaits.Ticker.TotalMilliseconds);
    }

    // A tap anywhere (A23): the set is done, or the rest is cut short; on Done, the screen goes.
    private void Tapped()
    {
        if (session is null)
        {
            return;
        }
        if (session.Run.Step == RunStep.Done)
        {
            Finish();
            return;
        }
        if (session.EaseOffUntil is not null)
        {
            // The first tap takes Ease off away; the session goes on.
            session.EaseOffUntil = null;
            Render();
            return;
        }
        if (stoppedAt is not null)
        {
            return;
        }
        if (HealthPlan.Moving(session.Workout.Kind) && session.Run.Step == RunStep.Set)
        {
            AskToStop(true);
            return;
        }
        session.Run.Tap(DateTimeOffset.Now);
        SessionService.Nudge();
        Render();
    }

    // Stop is undo-first (WD §9): the ring runs, a tap takes it back, and when it empties the session ends as it stood when
    // Stop was tapped. A moving session's end is undo-first too (P14 D4): there it ends as done.
    private void AskToStop(bool done)
    {
        if (session is null || stoppedAt is not null || session.Run.Step is not (RunStep.Set or RunStep.Rest))
        {
            return;
        }
        stoppedAt = DateTimeOffset.Now;
        finishing = done;
        Screens.Show(true, stopRing, stopHeading, stopPrompt);
        stopRing.Open(
            () =>
            {
                stoppedAt = null;
                Screens.Show(false, stopRing, stopHeading, stopPrompt);
                Render();
            },
            () =>
            {
                Screens.Show(false, stopRing, stopHeading, stopPrompt);
                if (stoppedAt is { } at)
                {
                    if (finishing)
                    {
                        session.Run.Tap(at);
                    }
                    else
                    {
                        session.Run.Stop(at);
                    }
                }
                stoppedAt = null;
                SessionService.Nudge();
                Render();
            });
        Render();
    }

    private void Render()
    {
        if (session is null)
        {
            return;
        }
        var run = session.Run;
        var now = DateTimeOffset.Now;
        var elapsed = session.Elapsed();
        var stopping = stoppedAt is not null;
        var easing = session.EaseOffUntil is { } until && elapsed < until && run.Step != RunStep.Done && !stopping;
        var moving = HealthPlan.Moving(session.Workout.Kind);
        var inSet = run.Step == RunStep.Set && !stopping && !easing && !moving;
        var inRun = run.Step == RunStep.Set && !stopping && !easing && moving;
        var inRest = run.Step == RunStep.Rest && !stopping && !easing;
        var done = run.Step == RunStep.Done;
        Screens.Show(inSet, setName, setLine, setBig, setUnit, setPrompt, setHeart);
        Screens.Show(inRun, movingClock, movingNote);
        foreach (var (value, unit) in movingColumns)
        {
            Screens.Show(inRun, value, unit);
        }
        Screens.Show(inRest, restRing, restHeading, restClock, restNext);
        Screens.Show(!done && !stopping && !easing, stop);
        Screens.Show(easing, easeOffTitle, easeOffLine);
        Screens.Show(done, doneGlyph, doneTitle, doneSummary, doneLine);

        // What the permissions or the watch left out, said where the heart would be (A23).
        var missing = BeatWords.For(session.Trouble);
        if (easing)
        {
            var easeOff = EaseOffScreen.Of(session.Pulse.Last);
            easeOffLine.Label = easeOff.Line ?? string.Empty;
            Screens.Show(easeOff.Line is not null, easeOffLine);
        }
        else if (inRun)
        {
            var screen = MovingScreen.Of(session.Workout.Kind, elapsed, session.Readings.LastCadence, session.Pulse.Last, session.Readings.Metres);
            movingClock.Label = screen.Elapsed;
            for (var column = 0; column < movingColumns.Count && column < screen.Columns.Count; column++)
            {
                movingColumns[column].Value.Label = screen.Columns[column].Value;
            }
            movingNote.Label = missing ?? string.Empty;
            Screens.Show(missing is not null, movingNote);
        }
        else if (inSet)
        {
            var heart = SessionScreen.Heart(session.Pulse.Last) ?? missing;
            setHeart.Label = heart ?? string.Empty;
            Screens.Show(heart is not null, setHeart);
        }

        if (inSet)
        {
            var set = SessionScreen.Set(session.Workout, run);
            setName.Label = set.Name;
            setLine.Label = set.SetLine;
            setBig.Label = set.Big ?? string.Empty;
            setUnit.Label = set.Unit ?? string.Empty;
            Screens.Show(set.Big is not null, setBig);
            Screens.Show(set.Unit is not null, setUnit);
            setPrompt.Label = set.Prompt;
        }
        else if (inRest)
        {
            var rest = SessionScreen.Rest(session.Workout, run, now);
            restRing.Fraction = rest.Fraction;
            restClock.Label = rest.Clock;
            restNext.Label = rest.Next ?? string.Empty;
            Screens.Show(rest.Next is not null, restNext);
        }
        else if (done)
        {
            var screen = SessionScreen.Done(session.Workout, run.Started!.Value, run.Ended!.Value);
            doneTitle.Label = screen.Title;
            doneSummary.Label = screen.Summary;
            doneLine.Label = session.Outcome switch
            {
                HandBackResult.Kept => BeatWords.Sent,
                HandBackResult.Held => BeatWords.Waiting,
                _ => BeatWords.Sending,
            };
        }
    }


    // Ambient mode (release D fix round, part 2): the screen stays the session's when the wrist drops, drawn once a minute, and
    // the service ticks once a second for it.
    private sealed class Ambient(SessionActivity screen) : Java.Lang.Object, IAmbientLifecycleObserverAmbientLifecycleCallback
    {
        public void OnEnterAmbient(AmbientLifecycleObserverAmbientDetails ambientDetails)
        {
            screen.drawing = false;
            screen.ticker.RemoveCallbacks(screen.Draw);
            SessionService.Watched(false);
            screen.Render();
        }

        public void OnExitAmbient()
        {
            screen.Watching(true);
            screen.Render();
        }

        public void OnUpdateAmbient() => screen.Render();
    }
}
