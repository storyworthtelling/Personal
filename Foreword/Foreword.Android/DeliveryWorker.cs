using Storyworthtelling.Maui.Diagnostics;
using Android.Content;
using AndroidX.Work;
using Microsoft.Extensions.DependencyInjection;
using Foreword.Domain.Calendar;
using Foreword.Domain.Delivery;
using Foreword.Domain.Identity;
using Foreword.Infrastructure.Delivery;

namespace Foreword.Android;

// WorkManager persists the JAVA class name of a scheduled worker, and Schedule enqueues with
// ExistingPeriodicWorkPolicy.Keep — so a phone that already has work scheduled keeps a row
// naming this class. If the rename moved it, WorkManager would wake up, fail to instantiate a
// class that no longer exists, and the mornings would simply stop: no crash the owner sees, and
// no log they can reach after the cutover. So the registered name keeps "dailyloader" in it
// forever, even though everything around it now says Foreword. It is an address, not a
// description.
[global::Android.Runtime.Register(ForewordIdentity.ApplicationId + ".DeliveryWorker")]
public class DeliveryWorker : Worker
{
    public DeliveryWorker(Context context, WorkerParameters parameters)
        : base(context, parameters)
    {
    }
    // Persisted WorkManager unique-work identity — deliberately kept as-is through the
    // "morning brief" rename; changing it would orphan the scheduled work or double-schedule.
    private const string WorkName = "crossword-delivery";

    // When the morning goes out, in local time. Public so Settings can SHOW the time the
    // schedule actually uses rather than a number typed into a label, which is how a screen
    // ends up confidently stating something the app does not do.
    public const int DeliveryHour = 6;
    public const int DeliveryMinute = 30;

    private bool retrying;

    // A run stopped before it returned leaves a line, not a lone "started" (audit 08 §20).
    public override void OnStopped() => MauiLogLoop.Stopped(nameof(DeliveryWorker), StopReason);

    public override Result DoWork() => MauiLogLoop.Worker(nameof(DeliveryWorker), () =>
    {
        retrying = false;
        try
        {
            var result = Work();
            // Queue tomorrow from the wall clock now, unless this run is going round again. Doing it
            // here rather than relying on a periodic request is the fix for mornings drifting to the
            // afternoon: a periodic request re-anchors to when each run finished.
            if (!retrying)
                Enqueue(ApplicationContext, ExistingWorkPolicy.AppendOrReplace);
            return result;
        }
        finally
        {
            // In a finally: when the work throws, the logs that would explain it are the ones that must go (audit 08 §21).
            UploadLogs();
        }
    });

    // The log loop's upload rides this worker (LOG-LOOP-PLAN.md §3.3): it acts only inside the Saturday window,
    // until a run is confirmed, and never fails the worker's own work.
    private static void UploadLogs()
    {
        try
        {
            MauiLogLoop.UploadIfDueAsync(CancellationToken.None).GetAwaiter().GetResult();
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            MauiLog.Current?.Write("LogUpload", Microsoft.Extensions.Logging.LogLevel.Warning, "The log upload threw.", e);
        }
    }

    private Result Work()
    {
        if (!CredentialStore.IsConfigured)
            return Result.InvokeSuccess();

        try
        {
            using var scope = IPlatformApplication.Current!.Services.CreateScope();
            var today = DateOnly.FromDateTime(DateTime.Today);
            if (Morning.HeldWhileAway(scope.ServiceProvider, today).GetAwaiter().GetResult())
                return Result.InvokeSuccess();

            var outcome = Morning.Deliver(scope.ServiceProvider, today).GetAwaiter().GetResult();

            // A document still missing goes round again — only it, since what landed is marked for the day — until the
            // retries run out. Bounded: tomorrow is queued behind this run.
            if (!outcome.AnyFailed || !DeliverySchedule.ShouldRetry(RunAttemptCount))
                return Result.InvokeSuccess();
            retrying = true;
            return Result.InvokeRetry();
        }
        catch (Exception ex)
        {
            CredentialStore.LastDeliveryOutcome = $"Failed: {MorningRun.Reason(ex)}";
            CredentialStore.LastDeliveryAtUtc = DateTime.UtcNow;
            if (!DeliverySchedule.ShouldRetry(RunAttemptCount))
                return Result.InvokeSuccess();
            retrying = true;
            return Result.InvokeRetry();
        }
    }

    public static void Schedule(Context context)
    {
        // Keep so app re-launches don't reset the initial delay on a
        // pending-but-never-run job — that would starve a fresh install whose owner opens the app
        // after the morning window, pushing the first delivery to tomorrow again and again.
        //
        // What Keep also freezes is the TIME. A phone that has run an older build holds a row
        // scheduled for that build's hour, and moving the constant moves nothing: the schedule
        // goes on firing at the old time while Settings prints the new one. So the app remembers
        // the time the work was actually scheduled for, and replaces the work only when the two
        // disagree — which keeps Keep's protection and thaws what Keep froze.
        var wanted = DeliverySchedule.Stamp(DeliveryHour, DeliveryMinute);
        var replacing = DeliverySchedule.Decide(DeliveryHour, DeliveryMinute,
            CredentialStore.ScheduledDeliveryTime) == SchedulePolicy.Replace;

        if (replacing)
        {
            // The old periodic request lives under the same unique name; cancel it so it cannot
            // go on firing at its drifted hour beside the chain.
            WorkManager.GetInstance(context).CancelUniqueWork(WorkName);
        }

        Enqueue(context, replacing ? ExistingWorkPolicy.Replace : ExistingWorkPolicy.Keep);

        // Written after the enqueue, so a throw above leaves the stamp disagreeing and the next
        // launch tries again rather than recording a schedule that was never made.
        CredentialStore.ScheduledDeliveryTime = wanted;
    }

    // One-time work aimed at the next 6:30 on the phone's clock. Each run queues the next, so the
    // hour is recomputed every day instead of inherited from whenever the last run finished.
    private static void Enqueue(Context context, ExistingWorkPolicy policy)
    {
        // It waits for a network and backs off from five minutes, so Wi-Fi coming up late does not lose the morning
        // (audit 11 §7). The morning is due at 6:30 whatever the network does; the constraint only holds it until there is one.
        var constraints = new Constraints.Builder()
            .SetRequiredNetworkType(NetworkType.Connected!)!
            .Build();
        var request = (OneTimeWorkRequest) new OneTimeWorkRequest.Builder(Java.Lang.Class.FromType(typeof(DeliveryWorker)))
            .SetInitialDelay(DelayUntilNext(DeliveryHour, DeliveryMinute), Java.Util.Concurrent.TimeUnit.Milliseconds!)
            .SetConstraints(constraints)
            .SetBackoffCriteria(BackoffPolicy.Exponential!, (long)DeliverySchedule.RetryBackoff.TotalMilliseconds, Java.Util.Concurrent.TimeUnit.Milliseconds!)
            .AddTag(WorkName)
            .Build();

        WorkManager.GetInstance(context).EnqueueUniqueWork(WorkName, policy, request);
    }

    // The phone's own clock, so the hour means the hour the owner reads on the Settings screen.
    // DeliverySchedule.DelayUntilNext carries the reasoning and the tests.
    private static long DelayUntilNext(int hour, int minute) =>
        (long) DeliverySchedule.DelayUntilNext(DateTimeOffset.Now, hour, minute).TotalMilliseconds;
}
