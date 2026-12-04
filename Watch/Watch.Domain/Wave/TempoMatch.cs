namespace Watch.Domain.Wave;

/// <summary>A track as cadence tempo weighs it: its id and its tempo (0 when nobody measured it).</summary>
public sealed record TempoTrack(string Id, int Bpm);

/// <summary>
/// A track near a tempo, chosen as Score's Workout chooses (A21, A84; Score's <c>TempoPool</c>, which Watch.Domain can't
/// reference, held equal by <c>TempoMatchTests</c>): half and double time count, since every other beat still lands on a step;
/// within <see cref="Tolerance"/>; the closest first, then by id. A track nobody measured is not evidence of anything and stays
/// out: unknown is not slow.
/// </summary>
public static class TempoMatch
{
    /// <summary>How far off the target still keeps step, in beats a minute (Score's own).</summary>
    public const int Tolerance = 6;

    /// <summary>How far a track is from keeping step, counting half and double time; null with no tempo to compare.</summary>
    public static int? Distance(int bpm, int target) =>
        bpm <= 0 ? null : Math.Min(Math.Abs(bpm - target), Math.Min(Math.Abs((bpm * 2) - target), Math.Abs((bpm / 2) - target)));

    /// <summary>The track's tempo at whichever of as written, double or half time is nearest the target; 0 when unknown.</summary>
    public static int Effective(int bpm, int target)
    {
        if (bpm <= 0)
        {
            return 0;
        }
        int[] times = [bpm, bpm * 2, bpm / 2];
        return times.Where(time => time > 0).OrderBy(time => Math.Abs(time - target)).ThenBy(time => time == bpm ? 0 : 1).First();
    }

    /// <summary>The track that keeps step with the target best, or null when none is within <see cref="Tolerance"/>.</summary>
    public static TempoTrack? Pick(IEnumerable<TempoTrack> candidates, int target) =>
        candidates
            .Select(track => (Track: track, Distance: Distance(track.Bpm, target)))
            .Where(match => match.Distance is { } distance && distance <= Tolerance)
            .OrderBy(match => match.Distance!.Value)
            .ThenBy(match => match.Track.Id, StringComparer.Ordinal)
            .Select(match => match.Track)
            .FirstOrDefault();
}
