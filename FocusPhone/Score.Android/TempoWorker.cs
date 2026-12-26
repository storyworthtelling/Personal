using Android.Content;
using Android.Net;
using AndroidX.Work;
using Codex.Domain.Music;
using Codex.Infrastructure.Music;
using Codex.Ui;
using Codex.Ui.Http;
using Score.Google;

namespace Score;

/// <summary>
/// Finds the tempos the files' tags don't give (<see cref="TempoRun"/>): after each finished scan, when a song is saved, and
/// when Workout asks. A worker of its own rather than the scan's last act, because a scan that used its time up left none for
/// this. The catalog is asked on any connection; listening fetches a megabyte or so of each song, so it waits for Wi-Fi.
/// </summary>
[Android.Runtime.Register("com.storyworthtelling.focusphone.audio.TempoWorker")]
public class TempoWorker : Worker
{
    public const string WorkName = "music-tempos";
    private const string WifiWorkName = "music-tempos-wifi";

    public const string ProgressDone = "done";
    public const string ProgressTotal = "total";
    public const string Found = "found";
    public const string Waiting = "waiting";

    // Under the ten minutes WorkManager allows, with room for the song in hand.
    private static readonly TimeSpan TimeBudget = TimeSpan.FromMinutes(7);

    // The two requests may come due together, and would do the same songs side by side.
    private static readonly SemaphoreSlim OneAtATime = new(1, 1);

    private readonly CancellationTokenSource stop = new();

    public TempoWorker(Context context, WorkerParameters parameters) : base(context, parameters)
    {
    }

    public static IOperation Enqueue(Context context) => Enqueue(context, WorkName, NetworkType.Connected!);

    private static IOperation Enqueue(Context context, string name, NetworkType network)
    {
        var constraints = new Constraints.Builder()
            .SetRequiredNetworkType(network)!
            .SetRequiresBatteryNotLow(network == NetworkType.Unmetered)!
            .Build()!;
        var request = (OneTimeWorkRequest)new OneTimeWorkRequest.Builder(typeof(TempoWorker))
            .SetConstraints(constraints)!
            .SetBackoffCriteria(BackoffPolicy.Linear!, TimeSpan.FromSeconds(10))!
            .AddTag(name)!
            .Build();
        return WorkManager.GetInstance(context).EnqueueUniqueWork(name, ExistingWorkPolicy.Keep!, request);
    }

    public override void OnStopped()
    {
        HeadDiagnostics.Stopped(nameof(TempoWorker), StopReason);
        stop.Cancel();
        base.OnStopped();
    }

    public override Result DoWork() => HeadDiagnostics.Worker(nameof(TempoWorker), Work);

    private Result Work()
    {
        if (!OneAtATime.Wait(0))
        {
            return Result.InvokeRetry();
        }

        try
        {
            var result = RunAsync().GetAwaiter().GetResult();
            AudioDiagnostics.LogInfo("Tempo", result.Line());
            if (result.GoOn)
            {
                return Result.InvokeRetry();
            }

            if (result.WaitingForWifi > 0)
            {
                Enqueue(ApplicationContext!, WifiWorkName, NetworkType.Unmetered!);
            }
            return Result.InvokeSuccess(new Data.Builder()
                .PutInt(Found, result.Found)!
                .PutInt(Waiting, result.WaitingForWifi)!
                .Build()!);
        }
        catch (OperationCanceledException)
        {
            return Result.InvokeRetry(); // stopped early; every tempo found so far is saved
        }
        catch (Exception e)
        {
            AudioDiagnostics.LogWarning("Tempo", "Finding tempos failed", e);
            return Result.InvokeFailure();
        }
        finally
        {
            OneAtATime.Release();
        }
    }

    private async Task<TempoRunResult> RunAsync()
    {
        var context = ApplicationContext!;
        using var database = MusicDatabase.Open(context);
        var tracks = LibraryMerge.Merge(database.Catalog.LoadAll(), new SavedTidalTracksStore(context).Load());
        var connectivity = (ConnectivityManager?)context.GetSystemService(Context.ConnectivityService);
        return await new TempoRun(
            database.Catalog.Tempos,
            new DeezerTempoClient(HeadHttp.Shared),
            new DriveTempoListener(new DeviceAccountTokenProvider(), database.Catalog.LoadVersions()),
            TimeProvider.System).RunAsync(
                tracks,
                mayListen: connectivity is { IsActiveNetworkMetered: false },
                TimeBudget,
                (done, total) => SetProgressAsync(new Data.Builder()
                    .PutInt(ProgressDone, done)!
                    .PutInt(ProgressTotal, total)!
                    .Build()!),
                stop.Token);
    }
}
