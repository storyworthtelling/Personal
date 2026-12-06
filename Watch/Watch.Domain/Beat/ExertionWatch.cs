namespace Watch.Domain.Beat;

/// <summary>One heart rate from the watch's sensor, at a moment on the session's own clock (time since it started).</summary>
public sealed record HeartReading(TimeSpan At, int Bpm);

/// <summary>
/// Whether to say "Ease off" (P14 W-7.1.5, A24): only for worrying exertion, which is the heart above the maximum for
/// <see cref="AboveFor"/>, or not coming down in a rest (by <see cref="RecoveryDrop"/> within <see cref="RecoveryWindow"/> while
/// still at or above zone 4's floor). Everything else goes to the phone and the digest. It reads the zone limits and nothing
/// they were worked out from (no birthdate, no age), and it never decides from one reading: a run of readings must span the
/// time, at least <see cref="LeastReadings"/> of them, with no gap longer than <see cref="LongestGap"/> (a sensor that lost the
/// wrist is not a heart at 190). After saying it, it keeps quiet for <see cref="Quiet"/>. Pure: the clock is the readings'
/// own, passed in; held in memory only. Every constant is chosen, not measured, and waits on the device check.
/// </summary>
public sealed class ExertionWatch
{
    /// <summary>How long the heart must stay above the maximum.</summary>
    public static readonly TimeSpan AboveFor = TimeSpan.FromSeconds(60);

    /// <summary>How long into a rest the heart is given to come down.</summary>
    public static readonly TimeSpan RecoveryWindow = TimeSpan.FromSeconds(60);

    /// <summary>How far it should have come down by then, in beats a minute.</summary>
    public const int RecoveryDrop = 12;

    /// <summary>The span at the end of the recovery window whose readings must all say "not recovering".</summary>
    public static readonly TimeSpan Confirm = TimeSpan.FromSeconds(15);

    /// <summary>The fewest readings any verdict rests on.</summary>
    public const int LeastReadings = 3;

    /// <summary>A gap between readings longer than this breaks a run: the sensor stopped, so nothing is known across it.</summary>
    public static readonly TimeSpan LongestGap = TimeSpan.FromSeconds(15);

    /// <summary>After "Ease off", no other for this long.</summary>
    public static readonly TimeSpan Quiet = TimeSpan.FromMinutes(3);

    private readonly ZoneLimits limits;

    // The readings so far that a verdict can still rest on (the longest window back), oldest first.
    private readonly List<HeartReading> readings = [];

    // When the present run above the maximum began, or null when the heart is not above it.
    private TimeSpan? aboveSince;

    private TimeSpan? restSince;

    // The heart rate a rest is judged against: the last reading when the set ended, or null when none was close enough.
    private int? restFrom;

    private bool restJudged;

    private TimeSpan? lastSaid;

    public ExertionWatch(ZoneLimits limits)
    {
        ArgumentNullException.ThrowIfNull(limits);
        this.limits = limits;
    }

    /// <summary>A rest began (the set was tapped done).</summary>
    public void RestBegan(TimeSpan at)
    {
        restSince = at;
        restJudged = false;
        restFrom = readings.Count > 0 && readings[^1].At <= at && at - readings[^1].At <= LongestGap ? readings[^1].Bpm : null;
    }

    /// <summary>The rest ended (the next set began, or the session did).</summary>
    public void RestEnded(TimeSpan at)
    {
        restSince = null;
        restFrom = null;
    }

    /// <summary>Takes one reading; says why to buzz "Ease off" now, or null.</summary>
    public EaseOffReason? Observe(HeartReading reading)
    {
        ArgumentNullException.ThrowIfNull(reading);
        // No reading (the sensor lost the wrist) is no heart; one from before the last says nothing new.
        if (reading.Bpm <= 0 || (readings.Count > 0 && reading.At <= readings[^1].At))
        {
            return null;
        }

        var gap = readings.Count > 0 && reading.At - readings[^1].At > LongestGap;
        readings.Add(reading);
        var keep = AboveFor > RecoveryWindow ? AboveFor : RecoveryWindow;
        readings.RemoveAll(old => reading.At - old.At > keep);

        var above = Above(reading, gap);
        var resting = NotRecovering(reading);
        var why = above ? EaseOffReason.AboveMaximum : resting ? EaseOffReason.NotRecovering : (EaseOffReason?)null;
        if (why is null || (lastSaid is { } said && reading.At - said < Quiet))
        {
            return null;
        }

        lastSaid = reading.At;
        aboveSince = reading.Bpm > limits.Maximum ? reading.At : null;
        return why;
    }

    // Above the maximum, unbroken by a gap or a lower reading, for long enough and on enough readings.
    private bool Above(HeartReading reading, bool gap)
    {
        if (reading.Bpm <= limits.Maximum)
        {
            aboveSince = null;
            return false;
        }
        if (aboveSince is null || gap)
        {
            aboveSince = reading.At;
        }
        var since = aboveSince.Value;
        var run = readings.Count(old => old.At >= since);
        return reading.At - since >= AboveFor && run >= LeastReadings;
    }

    // Once per rest, a full recovery window in: every reading of the window's last stretch, enough of them and unbroken,
    // still within the drop of where the set left the heart, and still at or above zone 4's floor.
    private bool NotRecovering(HeartReading reading)
    {
        if (restSince is not { } since || restFrom is not { } from || restJudged || reading.At - since < RecoveryWindow)
        {
            return false;
        }

        var stretch = readings.Where(old => old.At >= since + RecoveryWindow - Confirm).ToList();
        var unbroken = stretch.Zip(stretch.Skip(1)).All(pair => pair.Second.At - pair.First.At <= LongestGap);
        if (stretch.Count < LeastReadings || !unbroken)
        {
            return false;
        }

        restJudged = true;
        return stretch.All(old => old.Bpm > from - RecoveryDrop && old.Bpm >= limits.Floor(4));
    }
}
