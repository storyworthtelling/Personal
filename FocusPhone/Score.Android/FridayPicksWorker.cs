using Codex.Ui;
using global::Android.Content;
using AndroidX.Work;
using Score.Google;
using Codex.Domain.Music;
using Codex.Infrastructure.Music;
using Codex.Ui.Http;

namespace Score;

/// <summary>
/// The weekly "New for you" trigger. Runs on WorkManager's daily schedule but only acts on Fridays, at most
/// once per ISO week, and on the days after a Friday that was missed (<see cref="FridayPicksSchedule"/> decides). When due it asks the Discovery engine for
/// a small set from the owner's own library and stashes the raw selection for the quiet shelf to show —
/// never a push or a badge. Best-effort: no account, no taste yet, or any failure just leaves last week's
/// shelf (or none) in place. Device-gated; the schedule/plan logic it leans on is unit-tested.
/// </summary>
[global::Android.Runtime.Register("com.storyworthtelling.focusphone.audio.FridayPicksWorker")]
public class FridayPicksWorker : Worker
{
    private const string WorkName = "focusphone-audio-friday-picks";

    // WorkManager waits longer before each retry (30 s, 1 min, 2 …), so these span about an hour.
    private const int MaxTries = 7;

    public FridayPicksWorker(Context context, WorkerParameters parameters)
        : base(context, parameters)
    {
    }

    // A run stopped before it returned leaves a line, not a lone "started" (audit 08 §20).
    public override void OnStopped() => HeadDiagnostics.Stopped(nameof(FridayPicksWorker), StopReason);

    public override Result DoWork() => HeadDiagnostics.Worker(nameof(FridayPicksWorker), Work);


    private Result Work()

    {
        var context = ApplicationContext!;

        if (!MusicSettingsStore.ListeningGeniusEnabled || string.IsNullOrEmpty(MusicSettingsStore.GoogleAccountEmail))
        {
            return Result.InvokeSuccess();
        }

        var store = new FridayPicksStore(context);
        if (!FridayPicksSchedule.IsDue(DateTimeOffset.Now, store.AnsweredUtc?.ToLocalTime()))
        {
            return Result.InvokeSuccess();
        }

        IReadOnlyList<Track> catalog;
        using (var database = MusicDatabase.Open(context))
        {
            catalog = database.Catalog.LoadAll();
        }

        if (catalog.Count == 0)
        {
            return Result.InvokeSuccess();
        }

        var taste = new MusicTasteService(new DeviceAccountTokenProvider().GetAccessToken, "Score");

        // The week's strikes go in before the crate is replaced. This is the batching
        // that keeps a veto from being a rating: it lands once, on the stack's own
        // cycle, rather than the moment it is tapped.
        taste.FoldVetoesAsync(VetoedPicks(store), CancellationToken.None).GetAwaiter().GetResult();

        // What the workout ran short of, if anything. Read once and cleared once the answer is in, so a
        // tempo the owner tried twice does not stack up into a demand and a failed ask does not lose it.
        var gap = MusicSettingsStore.TempoGap;

        // Followed shows are the podcast side's own exclusion list, the same role the track
        // catalog plays for songs and albums — without it a podcast pick could only ever
        // recommend a show already subscribed to.
        var subscribedShows = new SubscriptionStore(context).Load().Select(feed => feed.Title).ToList();

        // The catalog goes in as evidence and as an exclusion list, and what comes
        // back is records the owner does NOT have. It used to go in as the source, so
        // the crate could only ever offer to add something already on the shelf.
        var music = MusicSettingsStore.FridayMusicCount;
        var podcasts = MusicSettingsStore.FridayPodcastCount;

        // Both counts at zero is a crate the owner has switched off, not a failed run:
        // it is saved empty so last week's records do not linger under a setting that
        // asks for none. Only a run that asked for something and got nothing keeps the
        // old shelf.
        if (music + podcasts == 0)
        {
            store.Save([], DateTimeOffset.Now);
            return Result.InvokeSuccess();
        }

        // The outgoing crate joins the history before the new one is asked for, so the
        // recommender is told — and held to — what it has already offered. Without this the
        // same profile and library went in every Friday and the same records came out.
        var now = DateTimeOffset.Now;
        var history = store.History;
        if (store.GeneratedUtc is { } generated)
        {
            history = history.Remember(store.LoadPicks(), DateOnly.FromDateTime(generated.LocalDateTime));
        }

        var picks = taste.WeeklyDiscoveriesAsync(
            catalog, music, podcasts, gap, subscribedShows, history, DateOnly.FromDateTime(now.LocalDateTime),
            CancellationToken.None)
            .GetAwaiter().GetResult();
        if (picks is null)
        {
            // It couldn't be asked. Try again soon, a few times; after that the week is still owed, so tomorrow's run asks.
            return RunAttemptCount < MaxTries ? Result.InvokeRetry() : Result.InvokeSuccess();
        }

        MusicSettingsStore.TempoGap = null;
        store.AnsweredUtc = now;
        store.History = history;

        // What the owner's artists released that week opens the pile (the Score card's board 2). Best-effort: a
        // catalogue that won't answer leaves the week's finds as they were.
        var fromYourArtists = NewFromYourArtists(catalog, history, DateOnly.FromDateTime(now.LocalDateTime));
        IReadOnlyList<Recommendation> fresh = [.. fromYourArtists, .. picks];
        if (fresh.Count > 0)
        {
            // Then what Later kept, then the finds (PileCarry).
            store.Save(PileCarry.Next(store.LoadPicks(), store.Held, fresh), now);
        }

        return Result.InvokeSuccess();
    }

    private static IReadOnlyList<Recommendation> NewFromYourArtists(
        IReadOnlyList<Track> catalog, CrateHistory history, DateOnly today)
    {
        try
        {
            var run = ArtistReleaseRun.FindAsync(
                new ArtistReleaseFinder(HeadHttp.Shared), catalog, history, today, CancellationToken.None)
                .GetAwaiter().GetResult();
            HeadLog.Info("Discover", run.Line);
            return run.Picks;
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException or InvalidOperationException)
        {
            HeadLog.Quiet("Discover", "NEW RELEASES run failed", e);
            return [];
        }
    }

    // The outgoing crate's struck records, named. They are read back out of the
    // crate itself rather than resolved against the library, because a struck record
    // is by definition one the owner does not have — there is nothing to resolve it
    // against, which is what the old lookup was quietly failing to do.
    private static IReadOnlyList<CratePick> VetoedPicks(FridayPicksStore store)
    {
        var struck = store.Vetoed.ToHashSet(StringComparer.Ordinal);
        if (struck.Count == 0)
        {
            return [];
        }

        return [.. store.LoadPicks()
            .Where(pick => struck.Contains(Discoveries.Key(pick)))
            .Select(pick => new CratePick(Discoveries.Key(pick), pick.Title, pick.Artist, Kind: pick.Kind))];
    }

    /// <summary>The daily backbone (network-connected); Keep so relaunches don't reset a pending run.</summary>
    public static void Schedule(Context context)
    {
        var constraints = new Constraints.Builder()
            .SetRequiredNetworkType(NetworkType.Connected!)!
            .Build()!;
        var request = new PeriodicWorkRequest.Builder(typeof(FridayPicksWorker), TimeSpan.FromHours(24))
            .SetConstraints(constraints)!
            .AddTag(WorkName)!
            .Build();

        WorkManager.GetInstance(context)
            .EnqueueUniquePeriodicWork(WorkName, ExistingPeriodicWorkPolicy.Keep!, (PeriodicWorkRequest)request);
    }
}
