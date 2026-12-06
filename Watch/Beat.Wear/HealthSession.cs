using Android.Content;
using AndroidX.Core.Content;
using AndroidX.Health.Services.Client;
using AndroidX.Health.Services.Client.Data;
using Google.Common.Util.Concurrent;
using Watch.Domain.Beat;

namespace Beat.Wear;

/// <summary>What a start in Health Services came to.</summary>
internal sealed record HealthStart(HealthSession? Health, SensorTrouble Trouble);

/// <summary>
/// The session's exercise in Health Services (P14 D4, W-7.1.1, W-7.1.4, A23, A64): an exercise of the session's kind through
/// <c>ExerciseClient</c>, asking for heart rate always, steps a minute and distance on foot, distance on a ride and a row, heart
/// rate alone for strength and mobility (<see cref="HealthPlan"/>), with GPS off, so never a route. Readings arrive on the
/// main thread (the main executor) and go straight to <see cref="SessionReadings"/>, so Ease off is judged as they come.
/// Every call is waited for at most <see cref="BeatWaits.Health"/>, off the main thread; a call past it, or a refusal, leaves the
/// session running without readings. Every outcome is logged by a word and a count (<see cref="BeatLogLines.Health"/>), never a
/// reading. Since the release D fix round, part 2, the session's foreground service of type health starts it and hears it
/// (<see cref="SessionService"/>), so the heart is read with the screen off; an exercise a dead process left running is ended
/// the next time Today opens (<see cref="EndLeftOverAsync"/>).
/// </summary>
internal sealed class HealthSession : Java.Lang.Object, IExerciseUpdateCallback
{
    private readonly IExerciseClient client;
    private readonly LiveSession session;
    // Set on the main executor when the system ends the exercise, and on the pool when Beat does: no reading counts after.
    private volatile bool ended;
    private int endAsked;

    private HealthSession(IExerciseClient client, LiveSession session)
    {
        this.client = client;
        this.session = session;
    }

    /// <summary>Ease off was judged on a reading: the screen buzzes and shows it.</summary>
    public Action<EaseOffReason>? EaseOff { get; set; }

    /// <summary>The system ended the exercise: the screen stops showing readings.</summary>
    public Action? EndedBySystem { get; set; }

    /// <summary>
    /// Starts the session's exercise. Runs on the pool. Asks what the watch can measure for the kind first, so nothing is asked for
    /// that it can't; takes the place of another app's exercise (the owner tapped Start), and says so in the log.
    /// </summary>
    public static async Task<HealthStart> StartAsync(Context context, LiveSession session)
    {
        var kind = session.Workout.Kind;
        IExerciseClient client;
        try
        {
            client = HealthServices.GetClient(context).ExerciseClient;
        }
        catch (Exception failure)
        {
            BeatLog.Warn(BeatLogLines.Health(BeatHealthEvent.Unavailable));
            BeatLog.Quiet("BEAT Health Services couldn’t be reached", failure);
            return new HealthStart(null, SensorTrouble.Unavailable);
        }

        HealthSession? health = null;
        try
        {
            var type = Exercise(HealthPlan.ExerciseFor(kind));
            var capabilities = (ExerciseCapabilities)(await HealthWaitAsync(context, client.CapabilitiesAsync, BeatWaits.Health))!;
            if (!capabilities.SupportedExerciseTypes.Contains(type))
            {
                BeatLog.Warn(BeatLogLines.Health(BeatHealthEvent.TypeUnsupported));
                return new HealthStart(null, SensorTrouble.Unavailable);
            }

            var offered = capabilities.GetExerciseTypeCapabilities(type).SupportedDataTypes.Select(Metric).OfType<HealthMetric>();
            var request = HealthPlan.For(kind, offered);
            if (request.Unsupported.Count > 0)
            {
                BeatLog.Info(BeatLogLines.Health(BeatHealthEvent.MetricUnsupported, request.Unsupported.Count));
            }

            // What the permissions refused is not asked for: Health Services would refuse the whole exercise for it.
            var allowed = request.Metrics.Where(metric => session.Allowed.Contains(metric)).ToList();

            var current = (ExerciseInfo)(await HealthWaitAsync(context, client.CurrentExerciseInfoAsync, BeatWaits.Health))!;
            if (current.ExerciseTrackedStatus == ExerciseTrackedStatus.OtherAppInProgress)
            {
                BeatLog.Info(BeatLogLines.Health(BeatHealthEvent.OtherAppExercising));
            }

            health = new HealthSession(client, session);
            client.SetUpdateCallback(ContextCompat.GetMainExecutor(context)!, health);
            var config = new ExerciseConfig.Builder(type)
                .SetDataTypes(allowed.Select(Type).ToList())!
                .SetIsAutoPauseAndResumeEnabled(false)!
                .SetIsGpsEnabled(false)!
                .Build()!;
            await HealthWaitAsync(context, client.StartExerciseAsync(config), BeatWaits.Health);
            BeatLog.Info(BeatLogLines.Health(BeatHealthEvent.Started));
            return new HealthStart(health, session.Trouble);
        }
        catch (Exception failure)
        {
            BeatLog.Warn(BeatLogLines.Health(BeatHealthEvent.NotStarted));
            BeatLog.Quiet("BEAT the exercise didn’t start", failure);
            if (health is not null)
            {
                // The start may have gone through after the wait gave up on it (release D fix round): ended and its callback
                // cleared, so no exercise runs on with nobody reading it.
                await AbandonStartAsync(context, client, health);
            }
            return new HealthStart(null, SensorTrouble.Unavailable);
        }
    }

    // A start the session no longer counts on: no reading counts after, the exercise is ended if it began, and the callback is
    // cleared. Each wait is bounded; a failure is logged by its shape and never thrown.
    private static async Task AbandonStartAsync(Context context, IExerciseClient client, HealthSession callback)
    {
        callback.ended = true;
        Interlocked.Exchange(ref callback.endAsked, 1);
        try
        {
            await HealthWaitAsync(context, client.EndExerciseAsync(), BeatWaits.Health);
            BeatLog.Info(BeatLogLines.Health(BeatHealthEvent.Ended));
        }
        catch (Exception failure)
        {
            BeatLog.Warn(BeatLogLines.Health(BeatHealthEvent.NotEnded));
            BeatLog.Quiet("BEAT the exercise that didn’t start didn’t end", failure);
        }
        await ClearAsync(context, client, callback);
    }

    /// <summary>Ends the exercise and lets go of its readings. Runs on the pool; once only.</summary>
    public async Task EndAsync(Context context)
    {
        if (Interlocked.Exchange(ref endAsked, 1) == 1)
        {
            return;
        }
        var endedAlready = ended;
        ended = true;
        if (!endedAlready)
        {
            try
            {
                await HealthWaitAsync(context, client.EndExerciseAsync(), BeatWaits.Health);
                BeatLog.Info(BeatLogLines.Health(BeatHealthEvent.Ended));
            }
            catch (Exception failure)
            {
                BeatLog.Warn(BeatLogLines.Health(BeatHealthEvent.NotEnded));
                BeatLog.Quiet("BEAT the exercise didn’t end", failure);
            }
        }
        await ClearAsync(context, client, this);
    }

    /// <summary>
    /// An exercise of Beat's own still running with no session on the wrist (a process that died mid-session): ended, so the
    /// watch's sensors don't run on for nothing. Runs on the pool, when Today opens with no session.
    /// </summary>
    public static async Task EndLeftOverAsync(Context context)
    {
        try
        {
            var client = HealthServices.GetClient(context).ExerciseClient;
            var current = (ExerciseInfo)(await HealthWaitAsync(context, client.CurrentExerciseInfoAsync, BeatWaits.Health))!;
            if (current.ExerciseTrackedStatus != ExerciseTrackedStatus.OwnedExerciseInProgress)
            {
                return;
            }
            await HealthWaitAsync(context, client.EndExerciseAsync(), BeatWaits.Health);
            BeatLog.Info(BeatLogLines.Health(BeatHealthEvent.LeftOverEnded));
        }
        catch (Exception failure)
        {
            BeatLog.Warn(BeatLogLines.Health(BeatHealthEvent.NotEnded));
            BeatLog.Quiet("BEAT the exercise didn’t end", failure);
        }
    }

    // ---- IExerciseUpdateCallback, on the main executor ----

    public void OnRegistered()
    {
        // Registering is the start's own business; its outcome is the start's line.
    }

    public void OnRegistrationFailed(Java.Lang.Throwable throwable)
    {
        BeatLog.Warn(BeatLogLines.Health(BeatHealthEvent.RegistrationFailed));
        BeatLog.Quiet("BEAT the readings didn’t register", throwable);
    }

    public void OnAvailabilityChanged(DataType dataType, IAvailability availability)
    {
        if (ended || !dataType.Equals(DataType.HeartRateBpm))
        {
            return;
        }
        if (availability.Id == DataTypeAvailability.UnavailableDeviceOffBody.Id)
        {
            BeatLog.Info(BeatLogLines.Health(BeatHealthEvent.OffBody));
        }
        else if (availability.Id == DataTypeAvailability.Available.Id)
        {
            BeatLog.Info(BeatLogLines.Health(BeatHealthEvent.HeartAvailable));
        }
    }

    public void OnExerciseUpdateReceived(ExerciseUpdate update)
    {
        if (ended)
        {
            return;
        }
        var metrics = update.LatestMetrics;
        foreach (var point in metrics.SampleDataPoints)
        {
            var at = session.SinceBoot(point.TimeDurationFromBoot.ToMillis());
            var value = Number(point.Value);
            if (point.DataType.Equals(DataType.HeartRateBpm))
            {
                if (session.Readings.Heart(at, value) is { } why)
                {
                    EaseOff?.Invoke(why);
                }
            }
            else if (point.DataType.Equals(DataType.StepsPerMinute))
            {
                session.Readings.Cadence(at, value);
            }
        }
        foreach (var point in metrics.CumulativeDataPoints)
        {
            if (point.DataType.Equals(DataType.DistanceTotal))
            {
                session.Readings.Distance(Number(point.Total));
            }
        }

        var state = update.ExerciseStateInfo;
        if (state.State.IsEnded && state.EndReason != ExerciseEndReason.UserEnd)
        {
            ended = true;
            BeatLog.Warn(BeatLogLines.Health(HealthEnds.Said(Why(state.EndReason))));
            EndedBySystem?.Invoke();
        }
    }

    public void OnLapSummaryReceived(ExerciseLapSummary lapSummary)
    {
        // Beat marks no laps.
    }

    public void OnExerciseEventReceived(ExerciseEvent e)
    {
        // Beat asks for no exercise events (golf swings and the like).
    }

    // ---- the rest ----

    private static async Task ClearAsync(Context context, IExerciseClient client, IExerciseUpdateCallback callback)
    {
        try
        {
            await HealthWaitAsync(context, client.ClearUpdateCallbackAsync(callback), BeatWaits.Health);
        }
        catch (Exception failure)
        {
            BeatLog.Quiet("BEAT the readings’ callback didn’t clear", failure);
        }
    }

    // One Health Services answer, waited for at most its bound. The future calls back on the main executor, where Get() no
    // longer blocks; a future past its bound is cancelled, and its late failure is never thrown into nothing.
    private static async Task<Java.Lang.Object?> HealthWaitAsync(Context context, IListenableFuture future, TimeSpan wait)
    {
        var answer = new TaskCompletionSource<Java.Lang.Object?>(TaskCreationOptions.RunContinuationsAsynchronously);
        future.AddListener(new Java.Lang.Runnable(() =>
        {
            try
            {
                answer.TrySetResult(future.Get());
            }
            catch (Exception failure)
            {
                answer.TrySetException(failure);
            }
        }), ContextCompat.GetMainExecutor(context));
        try
        {
            return await answer.Task.WaitAsync(wait);
        }
        catch (TimeoutException)
        {
            future.Cancel(false);
            Observe(answer.Task);
            throw;
        }
    }

    // A call the wrist stopped waiting for: a failure that comes later is logged by its type, never thrown into nothing.
    private static void Observe(Task abandoned) =>
        abandoned.ContinueWith(
            static task => BeatLog.Quiet("BEAT a Health Services call the wrist stopped waiting for failed later", task.Exception!.GetBaseException()),
            CancellationToken.None,
            TaskContinuationOptions.OnlyOnFaulted | TaskContinuationOptions.ExecuteSynchronously,
            TaskScheduler.Default);

    private static ExerciseType Exercise(HealthExercise exercise) => exercise switch
    {
        HealthExercise.Running => ExerciseType.Running,
        HealthExercise.RunningTreadmill => ExerciseType.RunningTreadmill,
        HealthExercise.Walking => ExerciseType.Walking,
        HealthExercise.BikingStationary => ExerciseType.BikingStationary,
        HealthExercise.RowingMachine => ExerciseType.RowingMachine,
        HealthExercise.StrengthTraining => ExerciseType.StrengthTraining,
        HealthExercise.Stretching => ExerciseType.Stretching,
        _ => throw new ArgumentOutOfRangeException(nameof(exercise), exercise, "Not an exercise Beat asks for."),
    };

    private static DataType Type(HealthMetric metric) => metric switch
    {
        HealthMetric.HeartRate => DataType.HeartRateBpm,
        HealthMetric.Cadence => DataType.StepsPerMinute,
        HealthMetric.Distance => DataType.DistanceTotal,
        _ => throw new ArgumentOutOfRangeException(nameof(metric), metric, "Not a metric Beat asks for."),
    };

    private static HealthMetric? Metric(DataType type) =>
        type.Equals(DataType.HeartRateBpm) ? HealthMetric.HeartRate
        : type.Equals(DataType.StepsPerMinute) ? HealthMetric.Cadence
        : type.Equals(DataType.DistanceTotal) ? HealthMetric.Distance
        : null;

    private static SystemEnd Why(int endReason) =>
        endReason == ExerciseEndReason.AutoEndPermissionLost ? SystemEnd.PermissionLost
        : endReason == ExerciseEndReason.AutoEndPauseExpired ? SystemEnd.PauseExpired
        : endReason == ExerciseEndReason.AutoEndMissingListener ? SystemEnd.MissingListener
        : endReason == ExerciseEndReason.AutoEndSuperseded ? SystemEnd.Superseded
        : SystemEnd.Unknown;

    private static double Number(Java.Lang.Object? value) => value is Java.Lang.Number number ? number.DoubleValue() : double.NaN;
}
