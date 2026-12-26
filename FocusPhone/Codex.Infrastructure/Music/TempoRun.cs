using Codex.Domain.Music;
using Codex.Infrastructure.Storage;

namespace Codex.Infrastructure.Music;

/// <summary>The song couldn't be fetched, for a reason that isn't the song's: no network, or Drive refusing for now.</summary>
public sealed class TempoUnreachableException(Exception cause) : Exception("The song couldn't be fetched.", cause);

/// <summary>
/// Listens to a passage of a song the owner holds. Null for silence; throws <see cref="TempoUnreachableException"/> when it
/// couldn't be fetched and anything else when the song itself can't be read.
/// </summary>
public interface ITempoListener
{
    Task<TempoReading?> ListenAsync(Track track, CancellationToken cancellationToken);
}

/// <summary>What one run did. <see cref="GoOn"/>: it ran out of time with more it could do now.</summary>
public sealed record TempoRunResult(int FromCatalog, int Heard, int Unsure, int Failed, int WaitingForWifi, bool GoOn)
{
    public int Found => FromCatalog + Heard;

    /// <summary>The run's one log line: counts only.</summary>
    public string Line() =>
        $"TEMPOS {FromCatalog} from the catalog, {Heard} heard, {Unsure} with no steady beat, {Failed} failed, "
        + $"{WaitingForWifi} waiting for Wi-Fi{(GoOn ? ", more to do" : string.Empty)}";
}

/// <summary>
/// Finds the tempos the files' tags don't give: first from the public catalog, which costs next to nothing, then, for what it
/// doesn't have, by listening. Every answer is saved as it comes, "no" included, so a run cut short goes on where it stopped
/// and nothing is tried twice.
/// </summary>
public sealed class TempoRun(TempoStore store, ITempoSource source, ITempoListener listener, TimeProvider clock)
{
    /// <summary>This many failures in a row is the network or the service, not the songs: the run ends and the next tries again.</summary>
    public const int MostFailuresInARow = 3;

    /// <summary>Between songs asked about, since the catalog allows 50 requests in five seconds and each song takes two or more.</summary>
    public static readonly TimeSpan Pace = TimeSpan.FromMilliseconds(250);

    public async Task<TempoRunResult> RunAsync(
        IReadOnlyList<Track> tracks, bool mayListen, TimeSpan budget, Action<int, int> onProgress, CancellationToken cancellationToken)
    {
        var started = clock.GetTimestamp();
        var learned = store.LoadAll().ToDictionary(StringComparer.Ordinal);
        TempoEntry Known(Track track) => learned.GetValueOrDefault(track.Id, TempoEntry.Unknown);
        void Keep(Track track, TempoEntry entry)
        {
            learned[track.Id] = entry;
            store.Save(track.Id, entry);
        }

        // A streamed song's tempo used to live only in the saved list.
        foreach (var track in tracks.Where(track => track.Bpm > 0 && track.Availability != TrackAvailability.Local && Known(track).Bpm <= 0))
        {
            Keep(track, new TempoEntry(track.Bpm, TempoOrigin.Catalog));
        }

        var unknown = tracks.Where(track => track.Bpm <= 0 && Known(track).Bpm <= 0).ToList();
        var toAsk = unknown.Where(track => Known(track).IsToAsk(clock.GetUtcNow())).ToList();
        var total = toAsk.Count + (mayListen ? unknown.Except(toAsk).Count(track => Known(track).IsToHear(track)) : 0);
        var (done, fromCatalog, heard, unsure, failed, inARow, goOn) = (0, 0, 0, 0, 0, 0, false);
        onProgress(0, total);

        foreach (var track in toAsk)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (clock.GetElapsedTime(started) >= budget)
            {
                goOn = true;
                break;
            }

            var bpm = await source.LookupAsync(track.DisplayArtist, track.DisplayTitle, cancellationToken);
            if (bpm is null)
            {
                failed++;
                if (++inARow >= MostFailuresInARow)
                {
                    break;
                }
            }
            else
            {
                inARow = 0;
                fromCatalog += bpm > 0 ? 1 : 0;
                Keep(track, bpm > 0
                    ? new TempoEntry(bpm.Value, TempoOrigin.Catalog)
                    : Known(track) with { AskedAt = clock.GetUtcNow() });
                if (bpm == 0 && mayListen && Known(track).IsToHear(track))
                {
                    total++;
                }
            }
            onProgress(++done, total);
            await Task.Delay(Pace, clock, cancellationToken);
        }

        inARow = 0;
        var toHear = unknown.Where(track => Known(track).IsToHear(track)).ToList();
        foreach (var track in mayListen && !goOn ? toHear : [])
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (clock.GetElapsedTime(started) >= budget)
            {
                goOn = true;
                break;
            }

            try
            {
                var bpm = (await listener.ListenAsync(track, cancellationToken))?.Kept;
                inARow = 0;
                heard += bpm is null ? 0 : 1;
                unsure += bpm is null ? 1 : 0;
                Keep(track, Known(track) with
                {
                    Bpm = bpm ?? 0,
                    Origin = bpm is null ? TempoOrigin.None : TempoOrigin.Heard,
                    HeardVersion = TempoDetector.Version,
                });
            }
            catch (Exception e) when (e is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
            {
                failed++;
                if (e is not TempoUnreachableException)
                {
                    Keep(track, Known(track) with { Misses = Known(track).Misses + 1 });
                }
                if (++inARow >= MostFailuresInARow)
                {
                    break;
                }
            }
            onProgress(++done, total);
        }

        return new TempoRunResult(fromCatalog, heard, unsure, failed, mayListen ? 0 : toHear.Count, goOn);
    }
}
