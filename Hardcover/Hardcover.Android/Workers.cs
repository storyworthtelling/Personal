using Android.Content;
using AndroidX.Work;
using Codex.Ui;
using Hardcover.Domain;

namespace Hardcover;

/// <summary>
/// The policy pass every six hours (plan §5.2): passive until Hardcover is the owner, and before that the one place
/// the lockdown file is read again once the passphrase has arrived.
/// </summary>
[global::Android.Runtime.Register(HardcoverIdentity.PolicyWorkerName)]
public class PolicyWorker : Worker
{
    public PolicyWorker(Context context, WorkerParameters parameters) : base(context, parameters)
    {
    }

    public override void OnStopped() => HeadDiagnostics.Stopped(nameof(PolicyWorker), StopReason);

    public override Result DoWork() => HeadDiagnostics.Worker(nameof(PolicyWorker), Work);

    private Result Work()
    {
        PolicyManager.ApplyCurrentPolicy(ApplicationContext);
        var line = LockdownReader.ReadAsync(ApplicationContext, CancellationToken.None).GetAwaiter().GetResult();
        HeadLog.Info("HardcoverLockdown", "LOCKDOWN read: " + (new HardcoverState(ApplicationContext).FileRead ? "done" : "not yet"));
        _ = line; // the words are for the Admin screen; the log gets only whether it was read
        return Result.InvokeSuccess()!;
    }

    public static void Schedule(Context context)
    {
        var constraints = new Constraints.Builder().SetRequiredNetworkType(NetworkType.Connected!)!.Build()!;
        var request = new PeriodicWorkRequest.Builder(typeof(PolicyWorker), TimeSpan.FromHours(6))
            .SetConstraints(constraints)!
            .AddTag(HardcoverIdentity.PolicyWorkName)!
            .Build();
        WorkManager.GetInstance(context)
            .EnqueueUniquePeriodicWork(HardcoverIdentity.PolicyWorkName, ExistingPeriodicWorkPolicy.Keep!, (PeriodicWorkRequest)request);
    }
}

/// <summary>
/// The update custodian's worker (plan §5.6). Scheduled from release 2 under its frozen names and skipped until
/// Hardcover is the owner (R9); from the transfer it installs for the whole suite (<see cref="UpdateService"/>) and
/// re-reads the Play ratings that are due, in the same six-hourly, network-gated run.
/// </summary>
[global::Android.Runtime.Register(HardcoverIdentity.UpdateWorkerName)]
public class UpdateWorker : Worker
{
    public UpdateWorker(Context context, WorkerParameters parameters) : base(context, parameters)
    {
    }

    public override void OnStopped() => HeadDiagnostics.Stopped(nameof(UpdateWorker), StopReason);

    public override Result DoWork() => HeadDiagnostics.Worker(nameof(UpdateWorker), Work);

    private Result Work()
    {
        if (!PolicyManager.IsDeviceOwner(ApplicationContext))
        {
            HeadDiagnostics.Skipped(nameof(UpdateWorker), "not owner");
            return Result.InvokeSuccess()!;
        }
        try
        {
            var result = UpdateService.CheckAndInstallAsync(ApplicationContext).GetAwaiter().GetResult();
            try
            {
                PlayRatings.RefreshAsync(ApplicationContext).GetAwaiter().GetResult();
            }
            catch (Exception e)
            {
                HeadLog.Warn("HardcoverRatings", "The rating refresh failed; it runs again next period", e);
            }
            // A transient fetch failure is retried before the next six hours; a failed install retries next cycle.
            return result.State == Storyworthtelling.Updates.UpdateRunState.FetchFailed ? Result.InvokeRetry()! : Result.InvokeSuccess()!;
        }
        catch (Exception e)
        {
            HeadLog.Warn("HardcoverUpdate", "The update check failed; it runs again next period", e);
            return Result.InvokeRetry()!;
        }
    }

    public static void Schedule(Context context)
    {
        var constraints = new Constraints.Builder().SetRequiredNetworkType(NetworkType.Connected!)!.Build()!;
        var request = new PeriodicWorkRequest.Builder(typeof(UpdateWorker), TimeSpan.FromHours(6))
            .SetConstraints(constraints)!
            .AddTag(HardcoverIdentity.UpdateWorkName)!
            .Build();
        WorkManager.GetInstance(context)
            .EnqueueUniquePeriodicWork(HardcoverIdentity.UpdateWorkName, ExistingPeriodicWorkPolicy.Keep!, (PeriodicWorkRequest)request);
    }
}
