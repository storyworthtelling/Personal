using Storyworthtelling.Diagnostics;
using Codex.Ui;
using Android.Content;
using Android.Runtime;
using AndroidX.Work;
using Constitution.Body;
using Constitution.Domain;
using Constitution.Domain.Meals.Pipeline;

namespace Constitution.WeeklyMeals;

/// <summary>
/// The meal side's background pass (P13): once an hour, and once when the app opens, it asks <see cref="MealPassPlan"/> what is due and does only that. A pass
/// with nothing due reads three small local files and stops (no household file, calendar, tablet or network, no trail line); a due one runs the weekly meal run
/// (plan the coming week, place it, send the sheet) and then the Sunday-8:00 deadline step, each through the one run gate the workout run uses. All the work is
/// <see cref="MealWeekServices.PassAsync"/>; this is the WorkManager door to it. The pass also sends the week in progress a recipe inside its hour (D120), which is why this worker
/// is enqueued twice, half an hour apart.
///
/// <para><b>Three names are frozen</b> (<see cref="ConstitutionIdentity.MealWeekWorkerName"/>, <see cref="ConstitutionIdentity.MealWeekWorkName"/>, and the second request's
/// <see cref="ConstitutionIdentity.MealRecipeHourWorkName"/>), for the reason the workout worker's are: WorkManager persists the row by Java class name and the work is enqueued with <c>Keep</c>. A guard reads this file by content.</para>
///
/// <para><b>Errors.</b> The pass types everything it can (a busy gate, an unreadable household file, a calendar that would not answer are all outcomes, not throws);
/// what is left is a bug or a full disk. Each part's failure is kept, logged by type name only, and the other part still runs; the worker then fails the pass
/// with the original exception (stack and all). Nothing here is swallowed: this worker is the end of the line, so the trail line and the failed result are the report.</para>
///
/// <para>Device-gated: WorkManager has not yet woken this worker on a phone. The decisions it leans on are unit-tested.</para>
/// </summary>
[Register(ConstitutionIdentity.MealWeekWorkerName)]
public class MealWeekWorker : Worker
{
    public MealWeekWorker(Context context, WorkerParameters parameters)
        : base(context, parameters)
    {
    }

    // A run stopped before it returned leaves a line, not a lone "started" (audit 08 §20).
    public override void OnStopped() => HeadDiagnostics.Stopped(nameof(MealWeekWorker), StopReason);

    public override Result DoWork() => HeadDiagnostics.Worker(nameof(MealWeekWorker), Work);

    private Result Work()
    {
        var context = ApplicationContext!;
        Constitution.Waiting.NoticePoster.Attach(context);
        // The household Foreword owns is met first, so the week is planned for who lives here now (never throws).
        Constitution.Household.ConstitutionPeople.For(ApplicationContext!).RefreshAsync(CancellationToken.None).GetAwaiter().GetResult();
        try
        {
            // WorkManager calls this on its own background thread, so waiting here blocks nothing the owner sees.
            MealWeekServices.PassAsync(context, MealPassTrigger.Scheduled, CancellationToken.None).GetAwaiter().GetResult().ThrowIfFaulted();
            Waiting.RunFailures.Finished(Constitution.Domain.Notices.RunFailureCauses.Meals);
            return Result.InvokeSuccess();
        }
        catch (Exception e)
        {
            // The type name is the whole report; the next hour tries again on its own.
            new MealsLog(context).Outcome($"meal week worker failed: {e.GetType().Name}");
            Waiting.RunFailures.Failed(e, Constitution.Domain.Notices.RunFailureCauses.Meals);
            HeadDiagnostics.Current?.Quiet(LogSources.Worker, "MealWeekWorker failed", e);
            return Result.InvokeFailure();
        }
    }

    /// <summary>
    /// Queues the two hourly requests of this worker under their frozen unique names, both with <c>Keep</c> so a relaunch never disturbs a pending run: the first at five past the next
    /// hour on the household's clock (<see cref="MealPassSchedule.DelayUntilNext"/>) and the second at thirty-five past (<see cref="MealPassSchedule.DelayUntilNextRecipeLook"/>, D120).
    /// Together they are a pass every half hour, which is what puts two of them inside any recipe's hour: the hourly one alone leaves a single pass in the window with a minute to spare at
    /// worst, and WorkManager is not exact. Each runs the whole pass, which is cheap when nothing is due, so the second needs no worker of its own. Called from the activity at start,
    /// before the workout worker's.
    /// </summary>
    public static void Schedule(Context context)
    {
        var manager = WorkManager.GetInstance(context);
        var hourly = Request(MealPassSchedule.DelayUntilNext(DateTimeOffset.Now, TimeZoneInfo.Local), ConstitutionIdentity.MealWeekWorkName);
        var recipes = Request(MealPassSchedule.DelayUntilNextRecipeLook(DateTimeOffset.Now, TimeZoneInfo.Local), ConstitutionIdentity.MealRecipeHourWorkName);

        manager.EnqueueUniquePeriodicWork(ConstitutionIdentity.MealWeekWorkName, ExistingPeriodicWorkPolicy.Keep!, hourly);
        manager.EnqueueUniquePeriodicWork(ConstitutionIdentity.MealRecipeHourWorkName, ExistingPeriodicWorkPolicy.Keep!, recipes);
    }

    private static PeriodicWorkRequest Request(TimeSpan firstDelay, string tag)
    {
        var constraints = new Constraints.Builder()
            .SetRequiredNetworkType(NetworkType.Connected!)!
            .Build()!;
        var request = new PeriodicWorkRequest.Builder(typeof(MealWeekWorker), MealPassSchedule.Interval)
            .SetConstraints(constraints)!
            .SetInitialDelay((long)firstDelay.TotalMilliseconds, Java.Util.Concurrent.TimeUnit.Milliseconds!)!
            .AddTag(tag)!
            .Build();
        return (PeriodicWorkRequest)request;
    }

    /// <summary>
    /// The pass on app open. Off the main thread: it may read calendars and the tablet. There is no in-memory debounce here: the stamp the pass keeps is the debounce,
    /// so an open after a day that planned (or found this phone is not the planner) is the three local reads and nothing else, and an open after a plan that could
    /// not settle tries again at once, for whoever has just set something up.
    /// </summary>
    public static void RunOnOpen(Context context)
    {
        var application = context.ApplicationContext!;
        Waiting.NoticePoster.Attach(application);
        _ = Task.Run(async () =>
        {
            try
            {
                var pass = await MealWeekServices.PassAsync(application, MealPassTrigger.Opened, CancellationToken.None);
                pass.ThrowIfFaulted();
                new MealsLog(application).Outcome(pass.NothingRan ? "meal pass on open: nothing due" : "meal pass on open: ran");
                Waiting.RunFailures.Finished(Constitution.Domain.Notices.RunFailureCauses.Meals);
            }
            catch (Exception e)
            {
                new MealsLog(application).Outcome($"meal week worker failed: {e.GetType().Name}");
                Waiting.RunFailures.Failed(e, Constitution.Domain.Notices.RunFailureCauses.Meals);
                HeadDiagnostics.Current?.Quiet(LogSources.Worker, "MealWeekWorker failed", e);
            }
        });
    }
}
