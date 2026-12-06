namespace Watch.Domain.Beat;

/// <summary>
/// The finished session as the wrist hands it back on <c>beat/session</c> (P14 D3, W-7.1.4, A29). Everything is cut to what
/// the contract carries, so Constitution never refuses what the watch recorded: the clock to whole seconds, the session to
/// the longest one, each reading to its range and to strictly rising seconds, and each series thinned to
/// <see cref="BeatLimits.SeriesPoints"/> (<see cref="SeriesThinning"/>), so even the longest session fits one message.
/// Pure: the readings, the sets and the clock are passed in.
/// </summary>
public static class SessionRecord
{
    /// <summary>What every id the wrist chooses starts with.</summary>
    public const string IdPrefix = "beat-";

    /// <summary>A new session's own id: the prefix and a random seed's 32 hex digits, which <see cref="BeatIds.IsAct"/> reads.</summary>
    public static string NewId(Guid seed) => IdPrefix + seed.ToString("N");

    public static BeatSession Build(
        string id,
        BeatWorkout workout,
        DateTimeOffset start,
        DateTimeOffset end,
        SessionEnd how,
        IEnumerable<SetDone> sets,
        IEnumerable<HeartPoint> heart,
        IEnumerable<CadencePoint> cadence,
        IEnumerable<EaseOffMark> easeOffs,
        int metres)
    {
        ArgumentNullException.ThrowIfNull(workout);
        if (!BeatIds.IsAct(id))
        {
            throw new ArgumentException("A recorded session's id is 1 to 64 lowercase letters, digits or hyphens.", nameof(id));
        }

        var from = WholeSecond(start);
        var to = WholeSecond(end);
        if (to < from)
        {
            to = from;
        }
        if (to - from > BeatLimits.Session)
        {
            to = from + BeatLimits.Session;
        }
        var length = to - from;

        var heartKept = Series(heart.Select(point => (point.At, point.Bpm)), length, BeatLimits.LowestHeart, BeatLimits.HighestHeart)
            .Select(point => new HeartPoint(point.At, point.Value)).ToList();
        var cadenceKept = Series(cadence.Select(point => (point.At, point.PerMinute)), length, 0, BeatLimits.Cadence)
            .Select(point => new CadencePoint(point.At, point.Value)).ToList();

        return new BeatSession(
            id,
            workout.Id,
            from,
            to,
            how,
            SeriesThinning.Thin(heartKept, BeatLimits.SeriesPoints),
            SeriesThinning.Thin(cadenceKept, BeatLimits.SeriesPoints),
            Math.Clamp(metres, 0, BeatLimits.Metres),
            Sets(sets, length),
            Marks(easeOffs, length));
    }

    /// <summary>
    /// A live session's checkpoint (release D fix round, part 2): the session as it would stand were it stopped at
    /// <paramref name="now"/>, under its own id, so a checkpoint handed back after a dead process is that stopped session, and
    /// the phone's AlreadyKept dedupes any copy.
    /// </summary>
    public static BeatSession Checkpoint(
        string id,
        BeatWorkout workout,
        DateTimeOffset start,
        DateTimeOffset now,
        IEnumerable<SetDone> sets,
        IEnumerable<HeartPoint> heart,
        IEnumerable<CadencePoint> cadence,
        IEnumerable<EaseOffMark> easeOffs,
        int metres) =>
        Build(id, workout, start, now, SessionEnd.Stopped, sets, heart, cadence, easeOffs, metres);

    private static DateTimeOffset WholeSecond(DateTimeOffset instant) => DateTimeOffset.FromUnixTimeSeconds(instant.ToUnixTimeSeconds());

    private static TimeSpan Second(TimeSpan at) => TimeSpan.FromSeconds(Math.Floor(at.TotalSeconds));

    // Readings in time order, each cut to its whole second, inside the session and its range; the first of any second kept.
    private static List<(TimeSpan At, int Value)> Series(IEnumerable<(TimeSpan At, int Value)> points, TimeSpan length, int least, int most)
    {
        var kept = new List<(TimeSpan At, int Value)>();
        foreach (var (at, value) in points.OrderBy(point => point.At))
        {
            var second = Second(at);
            if (second < TimeSpan.Zero || second > length || value < least || value > most || (kept.Count > 0 && second <= kept[^1].At))
            {
                continue;
            }
            kept.Add((second, value));
        }
        return kept;
    }

    // Sets in the order they were done, inside the session and the contract's ranges, at most the contract's number.
    private static List<SetDone> Sets(IEnumerable<SetDone> sets, TimeSpan length)
    {
        var kept = new List<SetDone>();
        foreach (var set in sets)
        {
            var at = Second(set.At);
            if (kept.Count == BeatLimits.SetsDone || at < TimeSpan.Zero || at > length || (kept.Count > 0 && at < kept[^1].At)
                || set.Exercise is < 0 or >= BeatLimits.Exercises || set.Set is < 1 or > BeatLimits.Sets)
            {
                continue;
            }
            kept.Add(set with { At = at, Reps = Math.Clamp(set.Reps, 0, BeatLimits.Reps) });
        }
        return kept;
    }

    private static List<EaseOffMark> Marks(IEnumerable<EaseOffMark> marks, TimeSpan length)
    {
        var kept = new List<EaseOffMark>();
        foreach (var mark in marks)
        {
            var at = Second(mark.At);
            if (kept.Count == BeatLimits.EaseOffs || at < TimeSpan.Zero || at > length || (kept.Count > 0 && at < kept[^1].At))
            {
                continue;
            }
            kept.Add(mark with { At = at });
        }
        return kept;
    }
}
