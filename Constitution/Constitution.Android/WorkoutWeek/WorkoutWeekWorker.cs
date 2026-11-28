using Storyworthtelling.Diagnostics;
using Codex.Ui;
using Android.Content;
using Android.Runtime;
using AndroidX.Work;
using Constitution.Body;
using Constitution.Domain;
using Constitution.Domain.Workouts.Pipeline;

namespace Constitution.WorkoutWeek;

/// <summary>
/// The daily workout-week run (P13): the week planned, placed and sent a quarter to seven on the owner's clock, after Foreword's
/// delivery and before the read-back. All the work is <see cref="WorkoutWeekServices"/>; this is the WorkManager door to it.
///
/// <para><b>Both names are frozen</b> (<see cref="ConstitutionIdentity.WorkoutWeekWorkerName"/>,
/// <see cref="ConstitutionIdentity.WorkoutWeekWorkName"/>), for the reason the read-back's are: WorkManager persists the row by
/// Java class name and the work is enqueued with <c>Keep</c>. A guard reads this file by content.</para>
///
/// <para>Device-gated: nothing here has run on a phone. The decisions it leans on are unit-tested.</para>
/// </summary>
[Register(ConstitutionIdentity.WorkoutWeekWorkerName)]
public class WorkoutWeekWorker : Worker
{
    private static readonly TimeSpan Interval = TimeSpan.FromHours(24);


    public WorkoutWeekWorker(Context context, WorkerParameters parameters)
        : base(context, parameters)
    {
    }

    // A run stopped before it returned leaves a line, not a lone "started" (audit 08 §20).
    public override void OnStopped() => HeadDiagnostics.Stopped(nameof(WorkoutWeekWorker), StopReason);

    public override Result DoWork() => HeadDiagnostics.Worker(nameof(WorkoutWeekWorker), Work);

    private Result Work()
    {
        var context = ApplicationContext!;
        Constitution.Waiting.NoticePoster.Attach(context);
        // The household Foreword owns is met first, so the week is planned for who lives here now (never throws).
        Constitution.Household.ConstitutionPeople.For(ApplicationContext!).RefreshAsync(CancellationToken.None).GetAwaiter().GetResult();
        try
        {
            // WorkManager calls this on its own background thread, so waiting here blocks nothing the owner sees.
            WorkoutWeekServices.RunAsync(context, CancellationToken.None).GetAwaiter().GetResult();
            Waiting.RunFailures.Finished(Constitution.Domain.Notices.RunFailureCauses.Workout);
            return Result.InvokeSuccess();
        }
        catch (Exception e)
        {
            // The type name is the whole report; the next morning tries again on its own.
            new BodyLog(context).Outcome($"workout week worker failed: {e.GetType().Name}");
            Waiting.RunFailures.Failed(e, Constitution.Domain.Notices.RunFailureCauses.Workout);
            HeadDiagnostics.Current?.Quiet(LogSources.Worker, "WorkoutWeekWorker failed", e);
            return Result.InvokeFailure();
        }
    }

    /// <summary>
    /// Queues the daily run under the frozen unique name, first at the time <see cref="WorkoutWeekSchedule"/> gives.
    /// <c>Keep</c> means a relaunch never disturbs the pending run. Called from the activity at start.
    /// </summary>
    public static void Schedule(Context context)
    {
        var constraints = new Constraints.Builder()
            .SetRequiredNetworkType(NetworkType.Connected!)!
            .Build()!;
        var delay = (long)WorkoutWeekSchedule.DelayUntilNext(DateTimeOffset.Now, TimeZoneInfo.Local).TotalMilliseconds;
        var request = new PeriodicWorkRequest.Builder(typeof(WorkoutWeekWorker), Interval)
            .SetConstraints(constraints)!
            .SetInitialDelay(delay, Java.Util.Concurrent.TimeUnit.Milliseconds!)!
            .AddTag(ConstitutionIdentity.WorkoutWeekWorkName)!
            .Build();

        WorkManager.GetInstance(context)
            .EnqueueUniquePeriodicWork(ConstitutionIdentity.WorkoutWeekWorkName, ExistingPeriodicWorkPolicy.Keep!, (PeriodicWorkRequest)request);
    }
}
