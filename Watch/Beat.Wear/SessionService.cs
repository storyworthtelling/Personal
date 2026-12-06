using Android.App;
using Android.Content;
using Android.Content.PM;
using Android.OS;
using AndroidX.Core.App;
using AndroidX.Wear.Ongoing;
using Watch.Domain;
using Watch.Domain.Beat;
using Watch.Domain.Design;
using Watch.Domain.Touch;
using Watch.Ui.Wear;

namespace Beat.Wear;

/// <summary>
/// The session's live work (P14 release D fix round, part 2). The session used to live only while its screen was on: the screen
/// kept the watch awake, and when it went the tick stopped, and with it the rest's buzz, the gap in readings and the beat told to
/// Wave. Wear OS reads the heart in the background only for a foreground service of type health, so the session now runs here,
/// from Start to Done: the tick (<see cref="SessionKeep.Ticker"/>, as often as the screen draws while it is watched, else once a
/// second), Health Services' callback and Ease off, Do Not Disturb following the set, a checkpoint every minute
/// (<see cref="SessionCheckpoints"/>), and the hand-back at Done. The screen only draws (<see cref="SessionActivity"/>).
/// <para>
/// Foreground when the heart or the steps are granted (<see cref="SessionKeep.CanBeForeground"/>, the platform's own
/// prerequisite for the type), shown on the watch face and in recents as an Ongoing Activity with a stopwatch from Start; a
/// partial wake lock, bounded by the longest session, keeps the rest's end on time with the screen off. Without either
/// permission, or when the platform refuses, the session runs on as a plain service, logged. A set left past
/// <see cref="SessionKeep.SetIdle"/> puts Do Not Disturb back; a session past <see cref="BeatLimits.Session"/> ends as stopped;
/// and a service that stops before Done (the process kept, the service let go) checkpoints the session, puts Do Not Disturb back
/// and ends its exercise, so nothing is left on.
/// </para>
/// </summary>
[Service(Name = WatchIdentity.BeatSessionServiceName, Exported = false, ForegroundServiceType = ForegroundService.TypeHealth)]
public sealed class SessionService : Service
{
    private const string WakeTag = "beat:session"; // not copy: a wake lock's tag, read only by the platform's power dumps

    private static volatile bool kept;
    private static volatile bool watched;
    private static SessionService? running;

    private readonly Handler ticker = new(Looper.MainLooper!);
    private LiveSession? session;
    private PowerManager.WakeLock? wake;
    private RunStep shownStep = RunStep.Ready;
    private DateTimeOffset? lastCheckpoint;
    private bool handedOver;
    private bool begun;

    /// <summary>Whether a service keeps the live session: asked to start, or running, until it stops.</summary>
    public static bool Kept => kept;

    /// <summary>Called on the main thread whenever the session moved, so the screen draws it again.</summary>
    public static Action? Changed { get; set; }

    /// <summary>Starts the service for the session Start just began, from Today's screen.</summary>
    public static void Begin(Context context)
    {
        kept = true;
        var intent = new Intent(context, typeof(SessionService));
        if (Foregroundable(context))
        {
            try
            {
                context.StartForegroundService(intent);
                return;
            }
            catch (Java.Lang.Exception failure)
            {
                // The platform refused a foreground start: the session starts as a plain service, from the screen in front.
                BeatLog.Quiet("BEAT the session’s service couldn’t start in the foreground", failure);
            }
        }
        context.StartService(intent);
    }

    /// <summary>The screen is watched, or not: the tick follows it (<see cref="SessionKeep.Ticker"/>).</summary>
    public static void Watched(bool now)
    {
        watched = now;
        Nudge();
    }

    /// <summary>The screen moved the run (a tap, Stop): the service looks at it now rather than at its next tick.</summary>
    public static void Nudge()
    {
        if (running is { } service)
        {
            service.ticker.RemoveCallbacks(service.Tick);
            service.ticker.Post(service.Tick);
        }
    }

    /// <summary>
    /// A live session no service keeps (Today found it after its service went): checkpointed, its exercise ended, and let go; the
    /// next hand-back pass hands the checkpoint back as the stopped session it is.
    /// </summary>
    internal static void LetGo(Context context, LiveSession stale)
    {
        BeatLog.Warn(BeatLogLines.Wrist(BeatWristEvent.Abandoned));
        WriteCheckpoint(context, stale);
        if (stale.Health is { } health)
        {
            Screens.Unwatched(Task.Run(() => health.EndAsync(context)));
        }
        LiveSession.End(stale);
    }

    public override IBinder? OnBind(Intent? intent) => null;

    // The platform's prerequisite for a foreground service of type health: the heart or activity recognition actually held,
    // whatever the session asked for.
    private static bool Foregroundable(Context context) =>
        SessionKeep.CanBeForeground(
            context.CheckSelfPermission(SensorAccess.Heart) == Permission.Granted,
            context.CheckSelfPermission(SensorAccess.Steps) == Permission.Granted);

    public override StartCommandResult OnStartCommand(Intent? intent, StartCommandFlags flags, int startId)
    {
        session ??= LiveSession.Current;
        if (session is null)
        {
            // Started again after its session went (the platform restarting it, or a stale start): nothing to keep.
            kept = false;
            StopSelf();
            return StartCommandResult.NotSticky;
        }
        if (!begun)
        {
            begun = true;
            running = this;
            Foreground(session);
            Awake();
            Listen(session);
            ticker.Post(Tick);
        }
        return StartCommandResult.NotSticky;
    }

    // Foreground of type health with an Ongoing Activity when the platform's prerequisite is held; else a plain service.
    private void Foreground(LiveSession live)
    {
        if (!Foregroundable(this))
        {
            BeatLog.Warn(BeatLogLines.Wrist(BeatWristEvent.NotForeground));
            return;
        }
        try
        {
            var manager = (NotificationManager)GetSystemService(NotificationService)!;
            manager.CreateNotificationChannel(new NotificationChannel(WatchIdentity.BeatSessionChannel, BeatWords.Channel, NotificationImportance.Low));
            var open = PendingIntent.GetActivity(
                this, 0, new Intent(this, typeof(SessionActivity)).AddFlags(ActivityFlags.NewTask | ActivityFlags.SingleTop), PendingIntentFlags.Immutable | PendingIntentFlags.UpdateCurrent);
            var title = BeatWords.Title(live.Workout.Kind);
            var notice = new NotificationCompat.Builder(this, WatchIdentity.BeatSessionChannel);
            notice.SetSmallIcon(Resource.Mipmap.ic_launcher);
            notice.SetContentTitle(title);
            notice.SetContentText(BeatWords.UnderWay);
            notice.SetCategory(NotificationCompat.CategoryWorkout);
            notice.SetOngoing(true);
            notice.SetSilent(true);
            notice.SetContentIntent(open);
            var ongoing = new OngoingActivity.Builder(this, WatchIdentity.BeatSessionNotificationId, notice);
            ongoing.SetStaticIcon(Resource.Mipmap.ic_launcher);
            ongoing.SetTouchIntent(open);
            ongoing.SetTitle(title);
            ongoing.SetStatus(Status.ForPart(new Status.StopwatchPart(live.StartedBoot)));
            ongoing.Build()!.Apply(this);
            StartForeground(WatchIdentity.BeatSessionNotificationId, notice.Build()!, ForegroundService.TypeHealth);
        }
        catch (Java.Lang.Exception failure)
        {
            // The platform refused the type's prerequisite, or the notification: the session runs on as a plain service.
            BeatLog.Quiet("BEAT the session couldn’t be foreground", failure);
            BeatLog.Warn(BeatLogLines.Wrist(BeatWristEvent.NotForeground));
        }
    }

    // A partial wake lock for the session, bounded by the longest one: the rest's end buzzes on time with the screen off.
    private void Awake()
    {
        if (GetSystemService(PowerService) is PowerManager power)
        {
            wake = power.NewWakeLock(WakeLockFlags.Partial, WakeTag);
            wake!.SetReferenceCounted(false);
            wake.Acquire((long)BeatLimits.Session.TotalMilliseconds);
        }
    }

    // The session's exercise in Health Services: started once a session, off the main thread; its callbacks arrive on the main
    // executor and go straight to the session's readings.
    private void Listen(LiveSession live)
    {
        if (live.Health is { } health)
        {
            Hear(health);
            return;
        }
        if (live.HealthAsked)
        {
            return;
        }
        live.HealthAsked = true;
        var context = ApplicationContext!;
        OnMain(Task.Run(() => HealthSession.StartAsync(context, live)), new HealthStart(null, SensorTrouble.Unavailable), start =>
        {
            live.Trouble = start.Trouble;
            live.Health = start.Health;
            if (start.Health is { } begunHealth)
            {
                if (live.Run.Step == RunStep.Done || !ReferenceEquals(session, live))
                {
                    // The session ended while Health Services was starting: its exercise ends too.
                    Screens.Unwatched(Task.Run(() => begunHealth.EndAsync(context)));
                    return;
                }
                Hear(begunHealth);
            }
            Changed?.Invoke();
        });
    }

    private void Hear(HealthSession health)
    {
        health.EaseOff = EaseOff;
        health.EndedBySystem = () => Changed?.Invoke();
    }

    // Ease off (A24): the strongest shape, at the request-to-talk usage so it sounds through a set's Do Not Disturb, and the
    // words over the session with the heart under them.
    private void EaseOff(EaseOffReason why)
    {
        if (session is not { } live || live.Run.Step == RunStep.Done)
        {
            return;
        }
        var buzzed = WatchBuzz.Play(this, WatchTokens.Haptics.EaseOff, BuzzUsage.CommunicationRequest);
        BeatLog.Info(BeatLogLines.Wrist(buzzed ? BeatWristEvent.EaseOffBuzzed : BeatWristEvent.EaseOffNotBuzzed));
        live.EaseOffUntil = live.Elapsed() + EaseOffScreen.Shown;
        Changed?.Invoke();
    }

    private void Tick()
    {
        if (session is not { } live || handedOver)
        {
            return;
        }
        var now = DateTimeOffset.Now;
        var elapsed = live.Elapsed();
        if (live.Run.Step is RunStep.Set or RunStep.Rest && SessionKeep.Overdue(elapsed))
        {
            // Past the longest session: it ends as stopped, and goes to Constitution as one.
            BeatLog.Warn(BeatLogLines.Wrist(BeatWristEvent.Overdue));
            live.Run.Stop(now);
        }
        if (live.Run.Tick(now))
        {
            // The rest ran out: its one buzz (O4), then the next set.
            var buzzed = WatchBuzz.Play(this, WatchTokens.Haptics.RestEnd, BuzzUsage.Notification);
            BeatLog.Info(BeatLogLines.Wrist(buzzed ? BeatWristEvent.RestBuzzed : BeatWristEvent.RestNotBuzzed));
        }
        switch (live.Readings.Look(elapsed))
        {
            case ReadingGap.Began:
                BeatLog.Info(BeatLogLines.Health(BeatHealthEvent.ReadingGap));
                break;
            case ReadingGap.Ended:
                BeatLog.Info(BeatLogLines.Health(BeatHealthEvent.ReadingsBack));
                break;
        }
        if (BeatTempo.For(live.Workout, live.Run, live.Readings.LastCadence) is { } beat && live.Tempo.Due(beat, elapsed)
            && live.Courier.Tell(this, beat))
        {
            live.TempoTold++;
        }
        Moved(live);
        if (live.Run.Step == RunStep.Done)
        {
            HandOver(live);
            Changed?.Invoke();
            return;
        }
        Idle(live, elapsed);
        if (SessionCheckpoints.Due(lastCheckpoint, now))
        {
            lastCheckpoint = now;
            var checkpoint = live.Checkpoint(now);
            var context = ApplicationContext!;
            Screens.Unwatched(Task.Run(() => Seal(context, checkpoint)));
        }
        if (live.EaseOffUntil is { } until && elapsed >= until)
        {
            live.EaseOffUntil = null;
        }
        Changed?.Invoke();
        ticker.PostDelayed(Tick, (long)SessionKeep.Ticker(watched).TotalMilliseconds);
    }

    // The step moved: Do Not Disturb follows the set (A26), and the heart's watch the rest (ExertionWatch).
    private void Moved(LiveSession live)
    {
        var step = live.Run.Step;
        if (step == shownStep)
        {
            return;
        }
        if (step == RunStep.Rest)
        {
            live.Pulse.RestBegan(live.Elapsed());
        }
        else if (shownStep == RunStep.Rest)
        {
            live.Pulse.RestEnded(live.Elapsed());
        }
        shownStep = step;
        live.SetBegan = step == RunStep.Set ? live.Elapsed() : null;
        live.QuietIdle = false;
        QuietHold.Moved(this, step == RunStep.Set);
    }

    // A set left waiting for its tap past SetIdle: the owner has gone, so Do Not Disturb is put back; the session runs on.
    private void Idle(LiveSession live, TimeSpan elapsed)
    {
        if (live.QuietIdle || live.Run.Step != RunStep.Set || live.SetBegan is not { } began
            || !SessionKeep.SetIdle(live.Workout.Exercises[live.Run.Exercise], elapsed - began))
        {
            return;
        }
        live.QuietIdle = true;
        BeatLog.Info(BeatLogLines.Wrist(BeatWristEvent.QuietIdle));
        QuietHold.Moved(this, false);
    }

    // Done or stopped: the session is written down and goes to Constitution, once; then the service goes.
    private void HandOver(LiveSession finished)
    {
        handedOver = true;
        ticker.RemoveCallbacks(Tick);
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
        LiveSession.End(finished);
        OnMain(Task.Run(() => HandBack.FinishAsync(context, record)), HandBackResult.Held, result =>
        {
            finished.Outcome = result;
            Changed?.Invoke();
            StopForeground(StopForegroundFlags.Remove);
            StopSelf();
        });
    }

    public override void OnDestroy()
    {
        ticker.RemoveCallbacks(Tick);
        if (session is { } live && !handedOver && live.Run.Step != RunStep.Done)
        {
            // The service stopped before Done: the session is checkpointed, Do Not Disturb put back and the exercise ended, so
            // nothing is left on; the checkpoint is handed back as the stopped session at the next open.
            BeatLog.Warn(BeatLogLines.Wrist(BeatWristEvent.Abandoned));
            var context = ApplicationContext!;
            var checkpoint = live.Checkpoint(DateTimeOffset.Now);
            var sealing = Task.Run(() => Seal(context, checkpoint));
            if (!sealing.Wait(BeatWaits.Checkpoint))
            {
                Screens.Unwatched(sealing);
            }
            QuietHold.Moved(this, false);
            if (live.Health is { } health)
            {
                Screens.Unwatched(Task.Run(() => health.EndAsync(context)));
            }
            LiveSession.End(live);
        }
        if (wake is { IsHeld: true } held)
        {
            held.Release();
        }
        if (ReferenceEquals(running, this))
        {
            running = null;
        }
        kept = false;
        session = null;
        Changed?.Invoke();
        base.OnDestroy();
    }

    // The checkpoint, sealed and written down off the main thread.
    private static void WriteCheckpoint(Context context, LiveSession live)
    {
        if (live.Run.Started is null)
        {
            return;
        }
        var checkpoint = live.Checkpoint(DateTimeOffset.Now);
        Screens.Unwatched(Task.Run(() => Seal(context, checkpoint)));
    }

    private static void Seal(Context context, BeatSession checkpoint)
    {
        try
        {
            PendingSessions.Shared.PutCheckpoint(context, checkpoint);
        }
        catch (Exception failure)
        {
            // Sealing or writing failed: the last checkpoint stands, and the next minute tries again.
            BeatLog.Quiet("BEAT a checkpoint wouldn’t seal", failure);
            BeatLog.Warn(BeatLogLines.Wrist(BeatWristEvent.CheckpointNotSealed));
        }
    }

    // Work off the main thread, its answer brought back to it; a failure is logged by its shape and the fallback used.
    private void OnMain<T>(Task<T> working, T fallback, Action<T> then) =>
        working.ContinueWith(
            done =>
            {
                var result = fallback;
                if (done.IsFaulted)
                {
                    BeatLog.Quiet("BEAT work for the session stopped", done.Exception!.GetBaseException());
                }
                else
                {
                    result = done.Result;
                }
                ticker.Post(() => then(result));
            },
            CancellationToken.None,
            TaskContinuationOptions.None,
            TaskScheduler.Default);
}
