using System.Diagnostics;
using Score.Google;
using Codex.Domain.Music;
using Codex.Infrastructure.Music;
using Codex.Infrastructure.Storage;
using Codex.Ui.Http;
using Storyworthtelling.Google.Android;

namespace Score;

/// <summary>
/// Incremental library scan: list every audio file under the chosen Drive folder,
/// diff it against what the cache already knows (by modified-time + size), then only
/// re-read the tags of files that are new or changed and drop tracks whose file is
/// gone. The per-file tag reads are network-bound and independent, so they run in
/// bounded-parallel batches off the UI thread; each batch's tracks are written in one
/// serialized transaction (a single SQLite connection is not safe for concurrent
/// writes). Progress is reported as (done, total) over the work actually needed — the
/// files being read — so a rescan that changed little finishes fast.
///
/// Availability and discovery come from the same single Drive listing rather than two
/// passes: a file missing from it is dropped (<see cref="MusicScanPlan.ToDelete"/>)
/// before a single tag is read, and a file new to it joins the read queue
/// (<see cref="MusicScanPlan.ToRead"/>) alongside anything changed — so a library with
/// thousands of files gets both answers together rather than one waiting on the other.
///
/// A library too large to finish its tag reads inside one WorkManager execution window
/// is not a failure: <see cref="ScanAsync"/> takes a time budget and yields before the
/// system would kill it, having already committed every batch it read, and reports
/// <c>false</c> so the caller knows to run again. Because the plan is computed fresh
/// from the cache each time, the next run picks up exactly the files still left rather
/// than starting over.
/// </summary>
public sealed class MusicScanner
{
    // Bounds how many Drive tag reads run at once: enough to hide per-file latency without hammering the
    // Drive API quota or the mobile radio. Also the write-batch size, so a batch of reads lands in one txn.
    private const int MaxConcurrentReads = 8;

    private readonly DriveMusicClient driveClient;
    private readonly DeviceAccountTokenProvider tokens;
    private readonly MusicTagReader tagReader;
    private readonly Lazy<HiddenTrackPass> hiddenTrackPass;

    public MusicScanner(DriveMusicClient driveClient, DeviceAccountTokenProvider tokens, MusicTagReader tagReader)
    {
        this.driveClient = driveClient;
        this.tokens = tokens;
        this.tagReader = tagReader;
        hiddenTrackPass = new Lazy<HiddenTrackPass>(() => new HiddenTrackPass(tokens));
    }

    /// <returns>
    /// Whether this run drained the whole plan (or there was nothing to do), and what it
    /// actually changed while doing so — see <see cref="MusicScanRunResult"/>. A partial
    /// run has already committed each batch it managed, so the caller
    /// (<see cref="MusicScanWorker"/>) just needs to run again — the plan recomputed
    /// against the now-larger cache picks up only what's still left, and its own
    /// <see cref="MusicScanRunResult.Outcome"/> only ever describes what THIS run did.
    /// </returns>
    public async Task<MusicScanRunResult> ScanAsync(
        string folderId, MusicCatalogCache cache, Action<int, int> onProgress, CancellationToken cancellationToken,
        TimeSpan? timeBudget = null)
    {
        // Counted from here: listing a large library over Drive is minutes of the run by itself.
        var clock = Stopwatch.StartNew();
        var budget = timeBudget is { } allowed ? new ScanBudget(allowed, () => clock.Elapsed) : null;

        // A Drive file can sit in two folders under the music folder, and is then listed once
        // per folder; read it once (a repeated id would also throw building the lookup below).
        var files = (await driveClient.ListAudioRecursiveAsync(folderId, cancellationToken))
            .DistinctBy(file => file.Id)
            .ToList();
        var filesById = files.ToDictionary(file => file.Id);
        var current = files.ToDictionary(file => file.Id, VersionOf);
        AudioDiagnostics.LogInfo("MusicScanner", $"SCAN listed {files.Count} files in {clock.Elapsed.TotalSeconds:0} s");

        // Files that wouldn't read and aren't due another try are left out, or they lead every run.
        var book = cache.Scan;
        var troubles = book.Troubles();
        foreach (var gone in troubles.Keys.Where(id => !current.ContainsKey(id)))
        {
            book.ForgetTrouble(gone);
        }

        var letBe = troubles
            .Where(trouble => current.TryGetValue(trouble.Key, out var version) && !trouble.Value.IsDue(version, DateTimeOffset.UtcNow))
            .Select(trouble => trouble.Key)
            .ToHashSet(StringComparer.Ordinal);

        // A row filled by an older reader is missing whatever this one learned to read
        // since; nothing about the files says so, so the scan is told directly — file by
        // file, so what one run re-reads stays done when the next run starts.
        var plan = MusicScanPlan.Compute(current, cache.LoadVersions(), cache.StaleFiles(MusicTagReader.Version), letBe);

        // Named apart from ToRead so a successfully-processed id can be classified back
        // into "added" or "changed" for the RescanOutcome the greeting reads.
        var addedIds = plan.ToAdd.ToHashSet(StringComparer.Ordinal);
        var updatedIds = plan.ToUpdate.ToHashSet(StringComparer.Ordinal);
        var removed = plan.ToDelete.Count;

        // Availability first, and unconditionally: a file gone from Drive is dropped
        // whether or not there's time left to read anything new this run (replaces the
        // old clear-and-rebuild).
        cache.Delete(plan.ToDelete, releaseSetAside: true);

        var toRead = plan.ToRead.Select(id => filesById[id]).ToList();
        var total = toRead.Count;
        onProgress(0, total);
        if (total == 0)
        {
            // The duplicate rule can widen with a release while no file changes, so the
            // pass runs on a scan with nothing to read too.
            SetAsideDuplicates(cache);
            cache.ReaderVersion = MusicTagReader.Version;
            await TakeLongLooksAsync(cache, filesById, clock, timeBudget, cancellationToken);
            // nothing new or changed — the cached catalog already matches Drive
            return new MusicScanRunResult(true, new RescanOutcome(0, 0, removed));
        }

        var http = HeadHttp.Shared;
        var done = 0;
        var batches = 0;
        var added = 0;
        var changed = 0;
        var fullyDrained = true;
        var failures = new ScanFailureTally(total);
        foreach (var batch in toRead.Chunk(MaxConcurrentReads))
        {
            cancellationToken.ThrowIfCancellationRequested();

            if (budget?.IsSpent(batches) == true)
            {
                // Out of time for this run, not out of files. Everything up to here is
                // already committed; stop short of the system doing it for us.
                fullyDrained = false;
                break;
            }

            // Read this batch's tags concurrently, waited for only as long as the run has left. One cut off is not a
            // failure of its files: nothing of it is written, and the next run reads it.
            using var batchEnds = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            if (budget is not null)
            {
                batchEnds.CancelAfter(budget.ForNextBatch(batches));
            }

            (Track? Track, ReadFailure? Failure)[] results;
            try
            {
                results = await Task.WhenAll(batch.Select(file => ReadFileAsync(file, http, batchEnds.Token))).WaitAsync(batchEnds.Token);
            }
            catch (System.OperationCanceledException) when (batchEnds.IsCancellationRequested && !cancellationToken.IsCancellationRequested)
            {
                fullyDrained = false;
                break;
            }

            batches++;

            // A file being re-read here may have split differently than last time (or
            // not at all any more) — clear its old row(s), split or not, before
            // writing the fresh ones, but only once the read actually succeeded; a
            // failed read leaves whatever was cached for it alone.
            // Duplicates set aside in this file's favour stay set aside: it is being re-read,
            // not leaving Drive.
            var read = batch.Zip(results).Where(pair => pair.Second.Track is not null)
                .Select(pair => (File: pair.First, Track: pair.Second.Track!)).ToList();
            cache.Delete(read.Select(pair => pair.File.Id), releaseSetAside: false);

            // ...then write them in one serialized transaction (SQLite single-writer).
            cache.Upsert(read.Select(pair => (pair.Track, VersionOf(pair.File))), MusicTagReader.Version);
            foreach (var (file, track) in read)
            {
                if (troubles.ContainsKey(file.Id))
                {
                    book.ForgetTrouble(file.Id);
                }

                if (track.Duration >= HiddenTrackPass.LongTrackThreshold)
                {
                    book.OweLook(file.Id);
                }
            }

            // Only a file that actually succeeded counts toward the outcome — a read
            // exhausted after every retry (see ReadFileAsync) left the cache untouched
            // for it, so it is neither newly added nor actually changed this run.
            var fileNumber = done;
            foreach (var (file, result) in batch.Zip(results))
            {
                fileNumber++;
                if (result.Track is null)
                {
                    // Drive's or the network's trouble is asked about again next run; the file's own waits its turn.
                    var fault = result.Failure?.Fault ?? ScanFault.Unclear;
                    if (fault != ScanFault.Drives)
                    {
                        book.SaveTrouble(file.Id, FileTrouble.Next(troubles.GetValueOrDefault(file.Id), VersionOf(file), DateTimeOffset.UtcNow));
                    }

                    // One short line for each of the first few, then only counted (the summary below).
                    var line = failures.Failed(
                        fileNumber, result.Failure?.Status, result.Failure?.Kind ?? "Unknown", ReadAttempts, fault == ScanFault.TheFiles);
                    if (line is not null)
                    {
                        AudioDiagnostics.LogWarning("MusicScanner", line);
                    }

                    continue;
                }

                failures.Succeeded();
                if (addedIds.Contains(file.Id))
                {
                    added++;
                }
                else if (updatedIds.Contains(file.Id))
                {
                    changed++;
                }
            }

            done += batch.Length;
            onProgress(done, total);

            failures.EndBatch();
            if (failures.Tripped)
            {
                // Drive is refusing every read, not the files being bad: stop asking, keep what this run
                // committed, and let the worker try again later rather than hammer it for the whole budget.
                fullyDrained = false;
                break;
            }
        }

        if (failures.Summary() is { } summary)
        {
            AudioDiagnostics.LogWarning("MusicScanner", summary);
        }

        if (!fullyDrained)
        {
            return new MusicScanRunResult(false, new RescanOutcome(added, changed, removed));
        }

        // A song can end up duplicated across multiple physical files — repeated
        // downloads, an upgrade from MP3 to FLAC left sitting next to the old copy.
        // Runs over the WHOLE current catalog, not just what this pass touched, since
        // a duplicate can be introduced by any new file matching any track already
        // cached, not only ones against each other within the same batch.
        //
        // Set aside, not deleted: the losing copy's file is still in Drive, and a cache that
        // forgot it found it "new" on the next scan, read it, and dropped it again — every
        // scan, for every duplicate, so the scan never came back with nothing to do.
        SetAsideDuplicates(cache);

        // Only once the pass finished. A partial scan has read part of the library, and
        // marking it done would leave the rest missing the new field for good.
        cache.ReaderVersion = MusicTagReader.Version;
        await TakeLongLooksAsync(cache, filesById, clock, timeBudget, cancellationToken);
        return new MusicScanRunResult(true, new RescanOutcome(added, changed, removed));
    }

    private static MusicFileVersion VersionOf(DriveAudioFile file) => new(file.ModifiedTime.UtcTicks, file.Size);

    // The second look at long files (LongLook), one at a time, once every file's tags are in. The library is already whole
    // without it, so what a run has no time for waits for the next one and the scan still counts as finished.
    private async Task TakeLongLooksAsync(
        MusicCatalogCache cache, IReadOnlyDictionary<string, DriveAudioFile> files, Stopwatch clock, TimeSpan? budget,
        CancellationToken cancellationToken)
    {
        var owed = cache.Scan.Looks();
        if (owed.Count == 0)
        {
            return;
        }

        var songs = cache.LoadAll().DistinctBy(track => track.Id).ToDictionary(track => track.Id, StringComparer.Ordinal);
        var looked = 0;
        var split = 0;
        var put = 0;
        foreach (var look in owed)
        {
            // Gone from Drive, set aside as a duplicate, split already, or tried enough.
            if (!files.TryGetValue(look.FileId, out var file) || !songs.TryGetValue(look.FileId, out var track)
                || look.Tries >= LongLook.MostTries)
            {
                cache.Scan.EndLook(look.FileId);
                put++;
                continue;
            }

            var left = budget is { } allowed ? allowed - clock.Elapsed : Timeout.InfiniteTimeSpan;
            if (budget is not null && left < LongLook.Needs)
            {
                break;
            }

            cache.Scan.BeginLook(look.FileId);
            using var ends = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            if (budget is not null)
            {
                ends.CancelAfter(left);
            }

            try
            {
                using var stream = new BlockStream(Open(file, HeadHttp.Shared));
                var tracks = await hiddenTrackPass.Value.RunAsync(track, stream, ends.Token).WaitAsync(ends.Token);
                if (stream.Failure is not null)
                {
                    continue; // the decoder takes a dropped connection for the end of the song
                }

                if (tracks.Count > 1)
                {
                    cache.Delete([file.Id], releaseSetAside: false);
                    cache.Upsert(tracks.Select(part => (part, VersionOf(file))), MusicTagReader.Version);
                    split++;
                }

                cache.Scan.EndLook(look.FileId);
                looked++;
            }
            catch (System.OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception e) when (e is not System.OperationCanceledException)
            {
                // Its tags are in; only the look for a hidden song is missed, and it is tried again.
                AudioDiagnostics.LogWarning("MusicScanner", $"SCAN long look failed ({e.GetType().Name})");
            }
        }

        AudioDiagnostics.LogInfo("MusicScanner", $"SCAN long files: {looked} looked through, {split} split, {owed.Count - looked - put} still to do");
    }

    // Counts only, never a title: how many copies this pass took out of the catalog.
    private static void SetAsideDuplicates(MusicCatalogCache cache)
    {
        var losers = DuplicateTracks.FindLosers(cache.LoadAll());
        cache.SetAside(losers);
        if (losers.Count > 0)
        {
            AudioDiagnostics.LogInfo("MusicScanner", $"MUSIC DUPLICATES {losers.Count} set aside");
        }
    }

    // How many times a file's read is attempted before it is given up on for this run.
    // MusicScanPlan retries it again on the next scan regardless — this only bounds how often a
    // single transient hiccup (Drive rate-limiting, a timeout, a brief auth blip — all expected
    // and normal under MaxConcurrentReads-wide concurrency across a from-scratch scan of
    // thousands of files) costs the file its place in THIS run.
    private const int ReadAttempts = 2;

    // The tag reader asks for a few bytes here and there, and each ask of Drive is a request of its own.
    private const int TagBlock = 32 * 1024;

    // A null Track means the file could not be read at all after every retry (skipped; the rest of the library still
    // scans), and Failure says how: the HTTP status Drive refused it with when there was one, else the failure's type name.
    //
    // A failure is counted by the caller's ScanFailureTally, never logged here: one warning per file,
    // with its name, its Drive id and a stack, filled the log when every read started failing.
    private async Task<(Track? Track, ReadFailure? Failure)> ReadFileAsync(
        DriveAudioFile file, HttpClient http, CancellationToken cancellationToken)
    {
        ReadFailure? failure = null;
        for (var attempt = 1; attempt <= ReadAttempts; attempt++)
        {
            if (attempt > 1)
            {
                await Task.Delay(TimeSpan.FromMilliseconds(500), cancellationToken);
            }

            BlockStream? stream = null;
            try
            {
                using (stream = new BlockStream(Open(file, http), TagBlock))
                {
                    var tagStream = stream;
                    return (await Task.Run(() => tagReader.Read(file.Id, file.Name, tagStream), cancellationToken), null);
                }
            }
            catch (Exception e) when (e is not OperationCanceledException)
            {
                failure = ReadFailure.From(e, stream?.Failure);
            }
        }

        return (null, failure);
    }

    private DriveSeekableStream Open(DriveAudioFile file, HttpClient http) =>
        new(file.Id, file.Size, tokens.GetAccessToken, DeviceAccountTokens.ForgetEverywhere, http);

    /// <summary>How a file's read failed: Drive's status when it refused, else the innermost exception's type name.</summary>
    private sealed record ReadFailure(int? Status, string Kind, ScanFault Fault)
    {
        public static ReadFailure From(Exception thrown, Exception? streams)
        {
            // TagLib may wrap what the stream threw or swallow it and complain of something else.
            var refusal = Find(streams) ?? Find(thrown);
            var innermost = thrown;
            while (innermost.InnerException is not null)
            {
                innermost = innermost.InnerException;
            }

            return new ReadFailure(refusal?.Status, innermost.GetType().Name, FileTrouble.FaultOf(streams ?? thrown, refusal?.Status));
        }

        private static DriveReadException? Find(Exception? thrown)
        {
            for (; thrown is not null; thrown = thrown.InnerException)
            {
                if (thrown is DriveReadException refusal)
                {
                    return refusal;
                }
            }

            return null;
        }
    }
}
