using Android.App;
using Android.OS;
using Android.Views;
using Android.Widget;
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
/// Constitution (<see cref="HandBack"/>), said as Sending, then Sent, or Waiting when it stays held on the watch. The screen
/// stays on while the session runs and does not swipe away (its theme). Texts are held during a set through the watch's own Do
/// Not Disturb, as far as the owner has allowed it (<see cref="QuietHold"/>).
/// <para>
/// Since D4 (W-7.1.4 to W-7.1.6): the session's exercise runs in Health Services (<see cref="HealthSession"/>), started here off
/// the main thread. A set shows the heart rate under its unit once one is in; a run, a walk, the treadmill, a ride and a row
/// show the run screen instead (mock: A run): the time gone, then cadence, heart rate and distance. What the permissions or the
/// watch left out is one sentence where the heart would be. Ease off (A24) buzzes its own shape at the request-to-talk usage, so
/// it sounds through a set's Do Not Disturb, and shows the words and the heart for <see cref="EaseOffScreen.Shown"/> or until a
/// tap. Every few seconds the beat goes to Wave (<see cref="TempoCourier"/>). A tap during a moving session runs the undo ring
/// before it ends the session as done, since a run is one long set a stray tap would otherwise finish.
/// </para>
/// </summary>
[Activity(Name = WatchIdentity.BeatSessionActivityName, Exported = false, Theme = "@style/BeatSession")]
public sealed class SessionActivity : Activity
{
    private readonly Handler ticker = new(Looper.MainLooper!);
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
    private TimeSpan? easeOffUntil;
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
    private RunStep shownStep = RunStep.Ready;
    private DateTimeOffset? stoppedAt;
    private bool handedBack;
    private bool ticking;

    protected override void OnCreate(Bundle? savedInstanceState)
    {
        base.OnCreate(savedInstanceState);
        session = LiveSession.Current;
        if (session is null)
        {
            Finish();
            return;
        }
        Window!.AddFlags(WindowManagerFlags.KeepScreenOn);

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

        Listen();
        Render();
    }

    // The session's exercise in Health Services: started once a session, off the main thread; a screen made again (the watch
    // turned, the process kept) takes its readings over.
    private void Listen()
    {
        if (session is null)
        {
            return;
        }
        if (session.Health is { } health)
        {
            Hear(health);
            return;
        }
        if (session.HealthAsked)
        {
            return;
        }
        session.HealthAsked = true;
        var started = session;
        var context = ApplicationContext!;
        Screens.WhenDone(this, Task.Run(() => HealthSession.StartAsync(context, started)), new HealthStart(null, SensorTrouble.Unavailable), start =>
        {
            started.Trouble = start.Trouble;
            started.Health = start.Health;
            if (start.Health is { } begun)
            {
                if (started.Run.Step == RunStep.Done)
                {
                    // The session ended while Health Services was starting: its exercise ends too.
                    Screens.Unwatched(Task.Run(() => begun.EndAsync(context)));
                    return;
                }
                Hear(begun);
            }
            Render();
        });
    }

    private void Hear(HealthSession health)
    {
        health.EaseOff = EaseOff;
        health.EndedBySystem = Render;
    }

    // Ease off (A24): the strongest shape, at the request-to-talk usage so it sounds through a set's Do Not Disturb, and the
    // words over the session with the heart under them.
    private void EaseOff(EaseOffReason why)
    {
        if (session is null || session.Run.Step == RunStep.Done)
        {
            return;
        }
        var buzzed = WatchBuzz.Play(this, WatchTokens.Haptics.EaseOff, BuzzUsage.CommunicationRequest);
        BeatLog.Info(BeatLogLines.Wrist(buzzed ? BeatWristEvent.EaseOffBuzzed : BeatWristEvent.EaseOffNotBuzzed));
        easeOffUntil = session.Elapsed() + EaseOffScreen.Shown;
        Render();
    }

    protected override void OnResume()
    {
        base.OnResume();
        if (session is not null && !ticking)
        {
            ticking = true;
            ticker.PostDelayed(Tick, (long)BeatWaits.Ticker.TotalMilliseconds);
        }
    }

    protected override void OnPause()
    {
        // The clock is read again on the way back, so a rest that ran out while the screen was away ends then.
        ticking = false;
        ticker.RemoveCallbacks(Tick);
        base.OnPause();
    }

    protected override void OnDestroy()
    {
        ticker.RemoveCallbacks(Tick);
        base.OnDestroy();
    }

    private void Tick()
    {
        if (!ticking || session is null)
        {
            return;
        }
        if (session.Run.Tick(DateTimeOffset.Now))
        {
            // The rest ran out: its one buzz (O4), then the next set.
            var buzzed = WatchBuzz.Play(this, WatchTokens.Haptics.RestEnd, BuzzUsage.Notification);
            BeatLog.Info(BeatLogLines.Wrist(buzzed ? BeatWristEvent.RestBuzzed : BeatWristEvent.RestNotBuzzed));
        }
        var elapsed = session.Elapsed();
        switch (session.Readings.Look(elapsed))
        {
            case ReadingGap.Began:
                BeatLog.Info(BeatLogLines.Health(BeatHealthEvent.ReadingGap));
                break;
            case ReadingGap.Ended:
                BeatLog.Info(BeatLogLines.Health(BeatHealthEvent.ReadingsBack));
                break;
        }
        if (BeatTempo.For(session.Workout, session.Run, session.Readings.LastCadence) is { } beat && session.Tempo.Due(beat, elapsed)
            && session.Courier.Tell(this, beat))
        {
            session.TempoTold++;
        }
        Render();
        ticker.PostDelayed(Tick, (long)BeatWaits.Ticker.TotalMilliseconds);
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
        if (easeOffUntil is not null)
        {
            // The first tap takes Ease off away; the session goes on.
            easeOffUntil = null;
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
        Moved(run.Step);

        var elapsed = session.Elapsed();
        if (easeOffUntil is { } until && (elapsed >= until || run.Step == RunStep.Done))
        {
            easeOffUntil = null;
        }
        var stopping = stoppedAt is not null;
        var easing = easeOffUntil is not null && !stopping;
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
            HandOver();
        }
    }

    // The step moved: Do Not Disturb follows the set (A26), and the heart's watch the rest (ExertionWatch).
    private void Moved(RunStep step)
    {
        if (session is null || step == shownStep)
        {
            return;
        }
        if (step == RunStep.Rest)
        {
            session.Pulse.RestBegan(session.Elapsed());
        }
        else if (shownStep == RunStep.Rest)
        {
            session.Pulse.RestEnded(session.Elapsed());
        }
        shownStep = step;
        QuietHold.Moved(this, step == RunStep.Set);
    }

    // Done or stopped: the session is written down and goes to Constitution, once; the screen says how it went.
    private void HandOver()
    {
        if (session is null || handedBack)
        {
            return;
        }
        handedBack = true;
        ticking = false;
        ticker.RemoveCallbacks(Tick);
        Window!.ClearFlags(WindowManagerFlags.KeepScreenOn);
        var finished = session;
        LiveSession.End(finished);
        doneLine.Label = BeatWords.Sending;
        var context = ApplicationContext!;
        if (finished.Health is { } health)
        {
            Screens.Unwatched(Task.Run(() => health.EndAsync(context)));
        }
        if (finished.TempoTold > 0)
        {
            BeatLog.Info(BeatLogLines.Wrist(BeatWristEvent.TempoSent, finished.TempoTold));
        }
        var record = finished.Record();
        Screens.WhenDone(this, Task.Run(() => HandBack.FinishAsync(context, record)), HandBackResult.Held, result =>
            doneLine.Label = result == HandBackResult.Kept ? BeatWords.Sent : BeatWords.Waiting);
    }
}
