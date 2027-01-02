using Storyworthtelling.Diagnostics;
using Codex.Ui;
using Codex.Domain.Diagnostics;
using AndroidX.Lifecycle;
using AndroidX.Work;
using Codex.Domain.Audio;
using Codex.Domain.Music;
using Codex.Infrastructure.Music;
using Codex.Ui.Voice;
using Score.Google;
using Storyworthtelling.Time;
using Storyworthtelling.Voice.Secrets;
using Codex.Ui.Http;

namespace Score;

/// <summary>
/// The music side's state and operations, with no views of its own: the Drive
/// account and folder, the scanned catalog, and starting playback from it.
///
/// It is separate from <see cref="MusicArea"/> because two areas read it — browse
/// and Discover both need the catalog and both start tracks — and neither should own
/// state the other depends on. Raising <see cref="Changed"/> rather than calling the
/// shell is what lets both of them be redrawn by one scan finishing.
/// </summary>
public sealed class MusicLibrary(
    Activity host,
    DeviceAccountTokenProvider tokens,
    ScorePlayback playback,
    ListeningLog listening,
    PlaybackProgressStore progress)
{
    // Re-checking every saved track costs one HTTP call each, so this is deliberately
    // infrequent — losing streaming access to a track a day late is a much smaller
    // problem than a background pass that runs on every app open.
    private static readonly TimeSpan RevalidateInterval = TimeSpan.FromDays(1);

    private readonly DriveMusicClient driveClient = new(tokens);
    private SavedStreams savedStreams = new(host);

    // Music had no queue at all: it played by pushing items straight into the
    // player's timeline, which died with the process and could not be looked at.
    private readonly PlaylistStore playlistStore = new(host);
    private readonly PlaybackQueue queue = new();
    private readonly QueueStore queueStore = QueueStore.ForMusic(host);

    // The radio (board 4): the taste profile it leans on, and the queue length at which it last found nothing more.
    private readonly Random random = new();
    private TasteProfile taste = TasteProfile.Empty;
    private bool tasteAsked;
    private int? radioSpent;

    /// <summary>Raised when the catalog, the folder list or the status line moved.</summary>
    public event Action? Changed;

    /// <summary>Never null — an unscanned library is an empty one, not a missing one.</summary>
    public MusicCatalog Catalog { get; private set; } = new([]);

    /// <summary>A song's cover by its media id, for Playing's clippings.</summary>
    public string? ArtRefFor(string? mediaId) => Catalog.ArtRefFor(mediaId);

    /// <summary>The media id playing now, so an album page can mark its song.</summary>
    public string? CurrentId => playback.CurrentMediaId;

    /// <summary>A sentence about work in flight, or null. DESIGN.md §7: status, not a spinner.</summary>
    public string? Status { get; private set; }

    /// <summary>
    /// What the last sign-in or folder listing ran into, said plainly, or null. The screen that
    /// asked shows it under its button (audit W8.2: it was a toast that vanished).
    /// </summary>
    public string? Problem { get; private set; }

    /// <summary>Drive folders offered by the picker; null until fetched.</summary>
    public IReadOnlyList<DriveMusicClient.DriveFolder>? Folders { get; private set; }

    public bool IsSignedIn => !string.IsNullOrEmpty(MusicSettingsStore.GoogleAccountEmail);

    public bool HasFolder => !string.IsNullOrEmpty(MusicSettingsStore.MusicFolderId);

    public ListeningLog Listening => listening;

    /// <summary>The chord charts made so far.</summary>
    public ChartShelf Charts { get; } = new(host);

    /// <summary>
    /// Plays a song from a point, to hear one bar of its chart: like a workout, neither saved as the music run nor counted
    /// as listening.
    /// </summary>
    public void PlayPassage(Track track, TimeSpan from) => playback.WhenReady(() =>
        playback.Start(MediaKind.Music, [BuildItem(track)], 0, (long)from.TotalMilliseconds, 1.0f, skipSilence: false));

    /// <summary>The owner's playlists, newest last, as they were saved.</summary>
    public IReadOnlyList<Playlist> Playlists() => playlistStore.Load();

    public void SavePlaylists(IReadOnlyList<Playlist> playlists) => playlistStore.Save(playlists);

    // Read from the store each time: the car and the wrist put runs on while this screen is open, and a copy held here
    // would pick an older one back up. Every change made here is saved as it is made.
    private void Restore()
    {
        queue.ReplaceWith(queueStore.Load());
    }

    // The owned half as last read from the database. A saved or removed streamed track only changes the streamed half,
    // so those re-merge from this rather than reading every owned track again (efficiency audit §15).
    private IReadOnlyList<Track>? owned;
    private readonly Lock merging = new();

    // The tempos in the database, for the streamed half; the owned half is read with them already on.
    private IReadOnlyDictionary<string, TempoEntry> tempos = new Dictionary<string, TempoEntry>();

    /// <summary>Reads the owned library from the database and merges it; for a scan or a tempo lookup that changed it.</summary>
    public void LoadCatalog()
    {
        using var database = MusicDatabase.Open(host);
        tempos = database.Catalog.Tempos.LoadAll();
        owned = database.Catalog.LoadAll();
        Remerge();
    }

    /// <summary>
    /// The first load, off the UI thread (efficiency audit §15): the areas draw the empty library at once and
    /// <see cref="Changed"/> redraws them when it is read.
    /// </summary>
    /// <param name="then">What to do on the screen's thread once it is in, before the screens are drawn again.</param>
    public void LoadCatalogInBackground(Action? then = null) => Task.Run(() =>
    {
        try
        {
            LoadCatalog();
            Drawn();
        }
        catch (Exception e)
        {
            AudioDiagnostics.LogWarning("MusicLibrary", $"Loading the library failed: {e}");
            Drawn();
        }

        void Drawn() => host.RunOnUiThread(() =>
        {
            then?.Invoke();
            Changed?.Invoke();
        });
    });

    // One library out of both sources. The streamed half is empty until the
    // provider is wired, and this is deliberately the seam rather than a branch
    // added later: when it fills, nothing downstream learns that it did — which
    // is the whole of the merged-library rule.
    private void Remerge()
    {
        if (owned is null)
        {
            LoadCatalog();
            return;
        }

        // A load in the background and a save on the screen may meet here; each reads what is saved for itself.
        lock (merging)
        {
            Catalog = new MusicCatalog(LibraryMerge.Merge(owned, Streamed()));
        }
    }

    // What the streaming provider carries: the tracks the owner has explicitly saved
    // from a Discover search (see SavedStreams) — never a bare search result,
    // which is why this is not the same thing as "everything a search has ever
    // returned". This is the fill spoken of above: nothing downstream had to change
    // to pick these up once there was something here.
    private IReadOnlyList<Track> Streamed() => Tempos.Fill(savedStreams.Load(), tempos);

    public bool IsTrackSaved(string trackId) => savedStreams.Contains(trackId);

    /// <summary>
    /// Saves a search result into the library. Inline state change, not a
    /// dialog (§7) — the caller re-renders the row to say Saved once this returns.
    /// Reloads the merged catalog immediately, so the track shows up in Songs and
    /// playlists without waiting for the next scan, which may never come.
    /// </summary>
    public void SaveTrack(Track track)
    {
        savedStreams.Add(track);
        Remerge();
        Changed?.Invoke();
        TempoWorker.Enqueue(host);
        _ = EnrichSavedTracksAsync([track]);
    }

    /// <summary>
    /// Saves a batch of streamed tracks — an album's worth, from Discover — as one inline state
    /// change: one catalogue reload and one Changed, however many tracks. Returns the ids
    /// actually added, which is exactly what <see cref="RemoveSavedTracks"/> should undo.
    /// </summary>
    public IReadOnlyList<string> SaveTracks(IReadOnlyList<Track> tracks)
    {
        var added = savedStreams.AddAll(tracks);
        if (added.Count == 0)
        {
            return added;
        }

        Remerge();
        Changed?.Invoke();
        TempoWorker.Enqueue(host);
        var addedSet = added.ToHashSet();
        _ = EnrichSavedTracksAsync(tracks.Where(track => addedSet.Contains(track.Id)).ToList());
        return added;
    }

    /// <summary>The undo side of <see cref="SaveTracks"/>: removes the given ids in one reload.</summary>
    public void RemoveSavedTracks(IReadOnlyList<string> trackIds)
    {
        savedStreams.Remove(trackIds);

        Remerge();
        Changed?.Invoke();
    }

    private const int CoversTogether = 12;
    private const int CoversALaunch = 300;

    /// <summary>
    /// Fills in the covers a search result or an export doesn't carry, an album at a time and never in parallel, so a whole
    /// library's worth isn't a burst the services' limits refuse. Run after the save, never before, so Saved shows at once;
    /// a song with no cover is still a perfectly usable one. The tempo is <see cref="TempoWorker"/>'s.
    /// </summary>
    private async Task EnrichSavedTracksAsync(IReadOnlyList<Track> tracks, int most = int.MaxValue)
    {
        var runs = CoverRuns.Of(tracks);
        if (runs.Count > most)
        {
            // Not always the same ones first, or those that have no cover would keep the rest waiting.
            runs = [.. runs.OrderBy(_ => random.Next()).Take(most)];
        }

        // Put on the screens a few at a time, and further apart as they go on: each time puts the whole library together again.
        var waiting = 0;
        var together = CoversTogether;
        foreach (var (run, at) in runs.Select((run, at) => (run, at + 1)))
        {
            waiting += await EnrichSavedRunAsync(run) ? 1 : 0;
            if (waiting > 0 && (waiting >= together || at == runs.Count))
            {
                waiting = 0;
                together *= 2;
                await Task.Run(Remerge);
                Changed?.Invoke();
            }
        }
    }

    private async Task<bool> EnrichSavedRunAsync(IReadOnlyList<Track> run)
    {
        try
        {
            if (await StreamingService.Current.CatalogAsync(host, CancellationToken.None) is not { } catalog
                || await catalog.CoverUrlAsync(run[0], CancellationToken.None) is not { } artworkUrl
                || await new StreamArtworkCache(host).DownloadAsync(run[0].Id, artworkUrl, CancellationToken.None) is not { } artPath)
            {
                return false; // Nothing learned — no point rewriting the record.
            }

            savedStreams.SetArt([.. run.Select(track => track.Id)], artPath);
            return true;
        }
        catch (Exception e)
        {
            AudioDiagnostics.LogWarning("MusicLibrary", $"EnrichSavedRunAsync threw: {e}");
            return false;
        }
    }

    private bool fillingCovers;

    /// <summary>Goes on with the covers saved songs still lack; a library brought over is more than one sitting's worth.</summary>
    private async Task FillCoversAsync(int most)
    {
        if (fillingCovers)
        {
            return;
        }

        fillingCovers = true;
        try
        {
            var lacking = await Task.Run(() => savedStreams.LoadCurrent().Where(track => track.ArtRef is null && track.IsPlayable).ToList());
            await EnrichSavedTracksAsync(lacking, most);
        }
        catch (Exception e)
        {
            AudioDiagnostics.LogWarning("MusicLibrary", $"FillCoversAsync threw: {e}");
        }
        finally
        {
            fillingCovers = false;
        }
    }

    /// <summary>A YouTube Music library was brought over, or taken back out: the songs and their covers come in.</summary>
    public async Task TakeImportAsync()
    {
        await Task.Run(Remerge);
        Changed?.Invoke();
        TempoWorker.Enqueue(host);
        await FillCoversAsync(int.MaxValue);
    }

    /// <summary>The undo side of <see cref="SaveTrack"/> — a saved track leaving the
    /// library the same way a subscription does, immediately and reversibly.</summary>
    public void RemoveSavedTrack(string trackId)
    {
        savedStreams.Remove([trackId]);
        Remerge();
        Changed?.Invoke();
    }

    /// <summary>
    /// Once a day at most, from app launch: looks for the songs saved from the last service on this one, then asks after
    /// the ones saved here. A song the service has stopped carrying is marked
    /// <see cref="TrackAvailability.Unavailable"/>, and one it carries again is put back to Streaming. Only the service
    /// saying so strikes a song off: a phone that is offline, or a service that didn't answer, changes nothing.
    ///
    /// Silently skipped with nobody signed in, since nothing could play anyway.
    /// </summary>
    public async Task CatchUpOnSavedTracksAsync()
    {
        await CheckSavedTracksAsync();
        if (StreamingService.Current.IsSignedIn(host))
        {
            await FillCoversAsync(CoversALaunch);
        }
    }

    private async Task CheckSavedTracksAsync()
    {
        try
        {
            var last = savedStreams.LastValidatedUtc;
            if ((last is { } checkedAt && DateTimeOffset.UtcNow - checkedAt < RevalidateInterval)
                || !StreamingService.Current.IsSignedIn(host)
                || savedStreams.Load().Count == 0
                || await StreamingService.Current.CatalogAsync(host, CancellationToken.None) is not { } catalog)
            {
                return;
            }

            var changed = false;
            var here = savedStreams.LoadCurrent();
            var answers = await catalog.LookUpManyAsync([.. here.Select(track => track.Id)], CancellationToken.None);
            var moves = here
                .Where(track => answers.TryGetValue(track.Id, out var answer) && answer.Answered && answer.Track is not null != track.IsPlayable)
                .Select(track => (track.Id, track.IsPlayable ? TrackAvailability.Unavailable : TrackAvailability.Streaming))
                .ToList();
            if (moves.Count > 0)
            {
                savedStreams.SetAvailability(moves);
                changed = true;
            }

            if (await savedStreams.FindAgainAsync(catalog, CancellationToken.None) is { } moved)
            {
                changed = true;
                Rename(moved);
            }

            savedStreams.LastValidatedUtc = DateTimeOffset.UtcNow;
            if (changed)
            {
                Remerge();
                Changed?.Invoke();
                TempoWorker.Enqueue(host);
            }
        }
        catch (Exception e)
        {
            AudioDiagnostics.LogWarning("MusicLibrary", $"CheckSavedTracksAsync threw: {e}");
        }
    }

    /// <summary>Score streams from another service now: its saved songs come in, and the ones it holds already take the
    /// places of the last service's in playlists and the queue.</summary>
    public void ChangeStream()
    {
        savedStreams = new SavedStreams(host);
        if (savedStreams.SettleKnown() is { } moved)
        {
            Rename(moved);
        }

        Remerge();
        Changed?.Invoke();
    }

    // Puts each found song under its new id wherever the owner had put the old one: their playlists and the music queue.
    private void Rename(StreamMove moved)
    {
        var playlists = playlistStore.Load();
        playlistStore.Save([.. playlists.Select(playlist => playlist with { TrackIds = moved.Rename(playlist.TrackIds) })]);

        Restore();
        var ids = moved.Rename(queue.Items);
        if (!ids.SequenceEqual(queue.Items))
        {
            queue.ReplaceWith(ids);
            queueStore.Save(queue.Items);
        }
    }

    public async Task SignInAsync()
    {
        try
        {
            await DeviceAccountSignIn.SignIn(host);
            Problem = null;
            Changed?.Invoke();
        }
        catch (Exception e)
        {
            Problem = Storyworthtelling.Diagnostics.PlainError.Describe(e, "Google");
            Changed?.Invoke();
        }
    }

    public async Task LoadFoldersAsync()
    {
        try
        {
            Folders = await driveClient.ListFoldersAsync("root", CancellationToken.None);
            Problem = null;
            Changed?.Invoke();
        }
        catch (Exception e)
        {
            Problem = Storyworthtelling.Diagnostics.PlainError.Describe(e, "Google Drive");
            Changed?.Invoke();
        }
    }

    public void ChooseFolder(string folderId)
    {
        MusicSettingsStore.MusicFolderId = folderId;
        PublishFolderToVault(folderId);
        Folders = null;
        Changed?.Invoke();
        _ = ScanAsync();
    }

    // Held so the observer can be torn down when the scan reaches a terminal state.
    private WorkInfoObserver? scanObserver;

    /// <summary>
    /// Kicks off a library scan under WorkManager (see <see cref="MusicScanWorker"/>)
    /// so it survives Score being backgrounded, and watches its progress while this
    /// screen is up. Returns as soon as the work is enqueued — the status line and the
    /// catalog reload now come from the observer, not from awaiting the scan inline.
    /// </summary>
    public Task ScanAsync()
    {
        if (MusicSettingsStore.MusicFolderId is null)
        {
            return Task.CompletedTask;
        }

        MusicScanWorker.Enqueue(host);
        Status = "Scanning your library…";
        Changed?.Invoke();
        ObserveScan();
        return Task.CompletedTask;
    }

    private void ObserveScan() => host.RunOnUiThread(() =>
    {
        if (scanObserver is not null)
        {
            return; // Already watching this unique work.
        }

        scanObserver = new WorkInfoObserver(OnScanWorkInfo);
        WorkManager.GetInstance(host)
            .GetWorkInfosForUniqueWorkLiveData(MusicScanWorker.WorkName)!
            .ObserveForever(scanObserver);
    });

    private void StopObservingScan()
    {
        if (scanObserver is null)
        {
            return;
        }

        WorkManager.GetInstance(host)
            .GetWorkInfosForUniqueWorkLiveData(MusicScanWorker.WorkName)!
            .RemoveObserver(scanObserver);
        scanObserver = null;
    }

    private void OnScanWorkInfo(WorkInfo info)
    {
        var state = info.GetState();
        if (state == WorkInfo.State.Running)
        {
            var done = info.Progress!.GetInt(MusicScanWorker.ProgressDone, 0);
            var total = info.Progress.GetInt(MusicScanWorker.ProgressTotal, 0);
            Status = total > 0 && done < total ? $"Scanning… {Quantities.Number(done)} of {Quantities.Number(total)}" : "Scanning your library…";
            Changed?.Invoke();
            return;
        }

        var finished = state == WorkInfo.State.Succeeded
            || state == WorkInfo.State.Failed
            || state == WorkInfo.State.Cancelled;
        if (!finished)
        {
            // Between two runs of a large library: what the last one read is shown rather than kept back to the end.
            if (Status is not null && info.RunAttemptCount > 0)
            {
                LoadCatalogInBackground();
            }

            return;
        }

        if (state == WorkInfo.State.Succeeded)
        {
            StopObservingScan();
            LoadCatalogInBackground(() => Status = null);
            return;
        }
        else
        {
            Status = state == WorkInfo.State.Failed ? "Scan couldn’t finish." : null;
        }

        StopObservingScan();
        Changed?.Invoke();
    }

    private WorkInfoObserver? tempoObserver;

    /// <summary>What finding tempos is doing or found, said plainly, or null.</summary>
    public string? TempoStatus { get; private set; }

    public bool IsFindingTempos { get; private set; }

    /// <summary>How many songs still have a way to a tempo that hasn't been tried.</summary>
    public int TemposToFind => Tempos.Due(Catalog.Songs(), tempos, DateTimeOffset.UtcNow);

    /// <summary>Finds the missing tempos now rather than after tonight's scan. It goes on with the app closed.</summary>
    public void FindTempos()
    {
        if (IsFindingTempos)
        {
            return;
        }

        IsFindingTempos = true;
        TempoStatus = "Finding tempos…";

        // Watched only once this run is in: before that, WorkManager's answer is how the last one ended.
        TempoWorker.Enqueue(host).Result.AddListener(new Java.Lang.Runnable(() =>
        {
            tempoObserver = new WorkInfoObserver(OnTempoWorkInfo);
            WorkManager.GetInstance(host)
                .GetWorkInfosForUniqueWorkLiveData(TempoWorker.WorkName)!
                .ObserveForever(tempoObserver);
        }), host.MainExecutor!);
    }

    private void OnTempoWorkInfo(WorkInfo info)
    {
        var state = info.GetState();
        if (state == WorkInfo.State.Running)
        {
            var done = info.Progress!.GetInt(TempoWorker.ProgressDone, 0);
            var total = info.Progress.GetInt(TempoWorker.ProgressTotal, 0);
            TempoStatus = total > 0 ? $"Finding tempos… {Quantities.Number(done)} of {Quantities.Number(total)}." : "Finding tempos…";
            return;
        }

        if (tempoObserver is null || state is null || !state.IsFinished)
        {
            return; // Between two runs of a long library, or waiting for a connection.
        }

        LoadCatalogInBackground();
        TempoStatus = state == WorkInfo.State.Succeeded
            ? TempoWords.Finished(info.OutputData.GetInt(TempoWorker.Found, 0), info.OutputData.GetInt(TempoWorker.Waiting, 0))
            : "Finding tempos stopped. It tries again after tonight’s scan.";
        WorkManager.GetInstance(host)
            .GetWorkInfosForUniqueWorkLiveData(TempoWorker.WorkName)!
            .RemoveObserver(tempoObserver);
        tempoObserver = null;
        IsFindingTempos = false;
    }

    // WorkManager hands progress and terminal state back on the main thread as a list
    // of WorkInfo for the unique work — there is only ever one, so the first is it.
    private sealed class WorkInfoObserver(Action<WorkInfo> told) : Java.Lang.Object, IObserver
    {
        public void OnChanged(Java.Lang.Object? value)
        {
            if (value is not Android.Runtime.JavaList list)
            {
                return;
            }

            foreach (var item in list)
            {
                if (item is WorkInfo info)
                {
                    told(info);
                    return;
                }
            }
        }
    }

    /// <summary>
    /// After a reinstall
    /// from the encrypted vault, so the library reappears without re-picking it. Runs
    /// only when none is set locally; best-effort and off the UI thread.
    /// </summary>
    public void RestoreFolderFromVault() => Task.Run(async () =>
    {
        try
        {
            if (HasFolder)
            {
                return;
            }

            var access = new SecretsVaultAccess(tokens.GetAccessToken, "Score");
            var result = await access.Service.LoadAsync(CancellationToken.None);
            if (result.Status != SecretsVaultStatus.Loaded)
            {
                return;
            }

            // Drive-by-ID (#13): pick up the ids persisted for the shared files.
            SharedDriveFileIds.SeedFrom(result.Vault.DriveFileIds);
            if (!string.IsNullOrEmpty(result.Vault.Music.FolderId) && !HasFolder)
            {
                MusicSettingsStore.MusicFolderId = result.Vault.Music.FolderId;
                host.RunOnUiThread(() =>
                {
                    Changed?.Invoke();
                    _ = ScanAsync();
                });
            }
        }
        catch (Exception e)
        {
            // Ignore: restore is a convenience; the folder picker is always available.
            // Kept by its shape, never its message (audit 08 §6, §28).
            HeadLog.Quiet(LogSources.Vault, "Music folder restore didn’t complete", e);
        }
    });

    public void PlayTracks(IReadOnlyList<Track> tracks, int index, PlaybackLaunch launch = PlaybackLaunch.Album) =>
        PlayTracks(tracks, index, launch, radioSeed: null);

    private void PlayTracks(IReadOnlyList<Track> tracks, int index, PlaybackLaunch launch, string? radioSeed)
    {
        if (tracks.Count == 0)
        {
            return;
        }

        (tracks, index) = PlayableRun.Around(tracks, index);

        // The controller may still be connecting; the play is answered when it actually starts.
        var playing = TapWatch.Action(ScoreKeyActions.Play, TimeSpan.FromSeconds(20));

        // playback.WhenReady, not an early return on Controller is null: a tap landing in the
        // brief cold-start window before the controller connects used to be dropped with no
        // feedback at all (the bottom bar reads persisted state directly, so it looked queued
        // while nothing actually started) — see WhenReady's remarks.
        playback.WhenReady(() =>
        {
            // Putting something on REPLACES the music run — choosing an album is choosing
            // what to listen to, not adding to a list. Only Enqueue builds one up.
            Restore();
            queue.ReplaceWith(tracks.Select(track => track.Id));
            queueStore.Save(queue.Export());

            // Anything put on replaces a radio, so the header stops naming the song it came from.
            queueStore.SaveRadioSeed(radioSeed);
            radioSpent = null;

            // Speed 1.0 and skip-silence off: both are podcast settings, and a track must
            // not inherit them from whatever episode played last.
            playback.Start(MediaKind.Music, [.. tracks.Select(BuildItem)], index, 0L, 1.0f, skipSilence: false);
            playing.Succeeded();

            // Start a listening sitting for Genius; replay is judged against the saved progress book.
            var book = new PlaybackProgressBook(progress.Load());
            listening.BeginSelection(tracks, index, launch, book.IsComplete);
        });
    }

    /// <summary>Whether a music run is stored to come back to.</summary>
    public bool HasQueue => queueStore.Load().Count > 0;

    /// <summary>
    /// Picks the stored music run back up where it was left (Playing's switch, owner's request, Dec 2026): the song
    /// last played, at its saved position, the rest of the run behind it. Songs the library no longer holds are left out.
    /// </summary>
    public void ResumeQueue() => playback.WhenReady(() =>
    {
        Restore();
        var songs = Catalog.Songs().ToDictionary(track => track.Id, StringComparer.Ordinal);
        var tracks = queue.Items.Where(songs.ContainsKey).Select(id => songs[id]).ToList();
        var saved = progress.Load();
        if (QueueResume.Pick([.. tracks.Select(track => track.Id)], saved) is not { } point)
        {
            return;
        }

        var book = new PlaybackProgressBook(saved);
        var startMs = book.Resume(point.Id) is { } at ? (long)at.TotalMilliseconds : 0L;
        playback.Start(MediaKind.Music, [.. tracks.Select(BuildItem)], point.Index, startMs, 1.0f, skipSilence: false);
        listening.BeginSelection(tracks, point.Index, PlaybackLaunch.Album, book.IsComplete);
    });

    /// <summary>
    /// Adds to the end of the music run — the only thing that builds a queue up
    /// rather than replacing it.
    /// </summary>
    public IReadOnlyList<string> Enqueue(IReadOnlyList<Track> tracks) => AddToQueue(tracks, next: false);

    /// <summary>Adds directly behind what is playing.</summary>
    public IReadOnlyList<string> PlayNext(IReadOnlyList<Track> tracks) => AddToQueue(tracks, next: true);

    /// <summary>The ids in the stored music run: what a search's chip reads to say In the queue.</summary>
    public IReadOnlyCollection<string> QueuedIds
    {
        get
        {
            Restore();
            return queue.Items.ToHashSet(StringComparer.Ordinal);
        }
    }

    /// <summary>
    /// Takes back what a Play next added (the dog-ear's Undo, board 5): out of the stored run and the player's
    /// timeline both, leaving whatever is playing alone.
    /// </summary>
    public void TakeOutOfQueue(IReadOnlyList<string> ids)
    {
        if (ids.Count == 0)
        {
            return;
        }

        Restore();
        foreach (var id in ids)
        {
            queue.Remove(id);
        }

        queueStore.Save(queue.Export());
        if (playback.Controller is { } controller && playback.Kind == MediaKind.Music)
        {
            for (var i = controller.MediaItemCount - 1; i >= 0; i--)
            {
                if (i != controller.CurrentMediaItemIndex && controller.GetMediaItemAt(i)?.MediaId is { } media
                    && ids.Contains(media))
                {
                    controller.RemoveMediaItem(i);
                }
            }
        }
    }

    // Returns the ids it really added, so an Undo takes back only those.
    private IReadOnlyList<string> AddToQueue(IReadOnlyList<Track> tracks, bool next)
    {
        if (playback.Controller is not { } controller || tracks.Count == 0)
        {
            return [];
        }

        Restore();

        // Nothing of ours is playing, so there is no run to add to — and a queue the
        // app does not yet show anywhere would be an invisible no-op. Start it.
        if (playback.Kind != MediaKind.Music || controller.MediaItemCount == 0)
        {
            PlayTracks(tracks, 0);
            return [];
        }

        // Anything already queued is left where it is. The queue holds an id once,
        // and the player's timeline is kept in lockstep with it by only ever adding
        // what is genuinely new — a second copy in the timeline is a drift that shows
        // up later as the wrong track playing.
        var fresh = tracks.Where(track => !queue.Items.Contains(track.Id)).ToList();
        if (fresh.Count == 0)
        {
            return [];
        }

        var items = fresh.Select(BuildItem).ToList();
        if (next)
        {
            queue.InsertAfter(playback.CurrentMediaId, fresh.Select(track => track.Id));
            AddToPlayer(controller, controller.CurrentMediaItemIndex + 1, fresh, items);
        }
        else
        {
            foreach (var track in fresh)
            {
                queue.Add(track.Id);
            }

            AddToPlayer(controller, controller.MediaItemCount, fresh, items);
        }

        queueStore.Save(queue.Export());
        listening.Extend(fresh);
        return [.. fresh.Select(track => track.Id)];
    }

    // A streamed song can't join a queue of files where that plays, so the whole run moves to the session that plays both,
    // at the same place in the same song.
    private void AddToPlayer(
        AndroidX.Media3.Session.MediaController controller, int at, IReadOnlyList<Track> fresh, List<AndroidX.Media3.Common.MediaItem> items)
    {
        if (playback.Takes(fresh.Select(track => track.Id)))
        {
            controller.AddMediaItems(at, items);
            return;
        }

        var songs = Catalog.Songs().Concat(fresh).GroupBy(track => track.Id).ToDictionary(group => group.Key, group => group.First());
        var run = Enumerable.Range(0, controller.MediaItemCount)
            .Select(place => controller.GetMediaItemAt(place)?.MediaId)
            .Select(id => id is not null && songs.TryGetValue(id, out var track) ? track : null)
            .ToList();
        if (run.Contains(null))
        {
            controller.AddMediaItems(at, [.. fresh.Where(track => playback.Takes([track.Id])).Select(BuildItem)]);
            return;
        }

        run.InsertRange(at, fresh);
        var (index, startMs) = (controller.CurrentMediaItemIndex, controller.CurrentPosition);
        var sounding = controller.PlayWhenReady;
        playback.Start(MediaKind.Music, [.. run.Select(track => BuildItem(track!))], index, startMs, 1.0f, skipSilence: false);
        if (!sounding)
        {
            playback.Controller?.Pause();
        }
    }

    /// <summary>
    /// Plays one record to hear what it is, without filing it. Discover's Play — it
    /// starts the track and leaves the stored music queue exactly where it was, so
    /// auditioning something cannot cost you a queue you assembled.
    /// </summary>
    public void Audition(Track track) => Audition([track], 0);

    /// <summary>Auditions <paramref name="tracks"/> from <paramref name="start"/>: Discover's Listen plays a pick's
    /// whole album this way, leaving the saved queues where they were.</summary>
    public void Audition(IReadOnlyList<Track> tracks, int start) => playback.WhenReady(() =>
    {
        if (tracks.Count == 0)
        {
            return;
        }

        // Discover finds songs on the streaming service, some of which the owner already has: theirs is what plays.
        tracks = OwnedCopies.Instead(tracks, Catalog.Songs());
        var at = Math.Clamp(start, 0, tracks.Count - 1);
        playback.Start(MediaKind.Music, [.. tracks.Select(BuildItem)], at, 0L, 1.0f, skipSilence: false);

        var book = new PlaybackProgressBook(progress.Load());
        listening.BeginSelection(tracks, at, PlaybackLaunch.Album, book.IsComplete);
    });

    /// <summary>
    /// Starts a workout run: an <b>ephemeral</b> queue that is neither saved nor
    /// logged.
    ///
    /// Both halves of that are deliberate. It does not touch the stored music queue,
    /// so a workout cannot cost you a run you assembled; and it does not open a
    /// listening sitting, so what you ran to never reaches the taste profile. Music
    /// chosen for its tempo is not evidence of taste — it is evidence of a pace — and
    /// letting it in would teach the profile the wrong thing about the owner.
    /// </summary>
    public void StartWorkout(IReadOnlyList<Track> tracks, bool fade)
    {
        if (tracks.Count == 0)
        {
            return;
        }

        playback.WhenReady(() => StartWorkoutReady(tracks, fade));
    }

    private void StartWorkoutReady(IReadOnlyList<Track> tracks, bool fade)
    {
        var items = tracks.Select(BuildItem).ToList();
        if (fade)
        {
            playback.FadeInto(MediaKind.Music, items, 0);
            return;
        }

        playback.Start(MediaKind.Music, items, 0, 0L, 1.0f, skipSilence: false);
    }

    public void PlayShuffled(IReadOnlyList<Track> tracks) =>
        PlayTracks(new ShufflePlanner().Shuffle(tracks), 0, PlaybackLaunch.Shuffle);

    /// <summary>
    /// Starts a radio from <paramref name="seed"/> (board 4): the song, then about twenty-five from the library like it,
    /// as the music run. <see cref="KeepRadioGoing"/> adds more as it runs out.
    /// </summary>
    public void StartRadio(Track seed)
    {
        LoadTasteOnce();
        PlayTracks(SongRadio.Start(seed, Catalog, taste, random), 0, PlaybackLaunch.Shuffle, seed.Id);
    }

    /// <summary>
    /// "Radio from Harbour Light" while the run playing is a radio and <paramref name="mediaId"/> is on it, else null.
    /// </summary>
    public string? RadioLine(string? mediaId)
    {
        if (RadioSeed() is not { } seed || mediaId is null || playback.Kind != MediaKind.Music)
        {
            return null;
        }

        Restore();
        return queue.Items.Contains(mediaId) ? RadioWords.Header(seed.DisplayTitle) : null;
    }

    /// <summary>
    /// Adds the radio's next batch once fewer than <see cref="SongRadio.TopUpWhenLeft"/> are left after the song playing.
    /// Called once a second from Score's tick; a library with nothing more like the seed is asked once, not every second.
    /// </summary>
    public void KeepRadioGoing()
    {
        if (playback.Controller is not { } controller || playback.Kind != MediaKind.Music
            || !SongRadio.NeedsMore(controller.CurrentMediaItemIndex, controller.MediaItemCount)
            || radioSpent == controller.MediaItemCount || RadioSeed() is not { } seed)
        {
            return;
        }

        Restore();
        var songs = Catalog.Songs().ToDictionary(track => track.Id, StringComparer.Ordinal);
        var sofar = queue.Items.Where(songs.ContainsKey).Select(id => songs[id]).ToList();
        var more = SongRadio.More(seed, sofar, Catalog, taste, random);
        if (more.Count == 0 || Enqueue(more).Count == 0)
        {
            radioSpent = controller.MediaItemCount;
        }
    }

    private Track? RadioSeed() =>
        queueStore.LoadRadioSeed() is { } id ? Catalog.Song(id) : null;

    // The taste profile leans a radio toward what the owner plays (board 4). Read from Drive once a process, in the
    // background: a radio started before it arrives is simply drawn from the library without it.
    private void LoadTasteOnce()
    {
        if (tasteAsked || listening.Taste is not { } service)
        {
            return;
        }

        tasteAsked = true;
        Task.Run(async () =>
        {
            try
            {
                taste = await service.LoadAsync(CancellationToken.None);
            }
            catch (Exception e)
            {
                HeadLog.Quiet(LogSources.Drive, "Taste profile for the radio didn’t load", e);
            }
        });
    }

    private static AndroidX.Media3.Common.MediaItem BuildItem(Track track) => ScoreMediaItems.ForTrack(track);

    // Backs the chosen folder id up to the encrypted vault. Best-effort, off the UI thread.
    private async void PublishFolderToVault(string folderId)
    {
        try
        {
            var access = new SecretsVaultAccess(tokens.GetAccessToken, "Score");
            await access.Service.PublishAsync(
                v => v with { Music = new MusicSecrets(folderId) }, CancellationToken.None);
        }
        catch (Exception e)
        {
            // Best-effort: the vault picks the folder up on the next successful publish.
            // Kept by its shape, never its message (audit 08 §6, §28).
            HeadLog.Quiet(LogSources.Vault, "Music folder backup didn’t complete", e);
        }
    }
}
