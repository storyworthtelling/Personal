namespace Watch.Domain.Beat;

/// <summary>What <see cref="SessionReadings.Look"/> noticed about the heart: a gap beginning or ending, once each.</summary>
public enum ReadingGap
{
    None,
    Began,
    Ended,
}

/// <summary>
/// The session's live readings (P14 D4, W-7.1.4, W-7.1.5): Health Services' heart rate, steps a minute and distance, on the
/// session's own clock (time since Start). The heart goes to <see cref="SessionPulse"/>, so Ease off is judged as the readings
/// come; cadence is kept as its series for the hand-back; distance is the latest total and never goes back. A reading of nothing
/// (off the wrist) is no reading. A gap in the heart past <see cref="GapAfter"/> is noticed once, and its end once, for the log.
/// In memory only. Pure: the clock is the readings' own.
/// </summary>
public sealed class SessionReadings
{
    /// <summary>How long without a heart reading before it counts as a gap. Chosen, not measured.</summary>
    public static readonly TimeSpan GapAfter = TimeSpan.FromSeconds(30);

    private readonly bool watchesHeart;
    private readonly List<CadencePoint> cadence = [];
    private TimeSpan lastHeart = TimeSpan.Zero;
    private bool inGap;
    private bool gapEnded;
    private double metres;

    public SessionReadings(SessionPulse pulse, IReadOnlyList<HealthMetric> asked)
    {
        ArgumentNullException.ThrowIfNull(pulse);
        ArgumentNullException.ThrowIfNull(asked);
        Pulse = pulse;
        watchesHeart = asked.Contains(HealthMetric.HeartRate);
    }

    public SessionPulse Pulse { get; }

    public IReadOnlyList<CadencePoint> CadenceSeries => cadence;

    /// <summary>The last steps a minute heard, or null before any.</summary>
    public int? LastCadence { get; private set; }

    /// <summary>The distance so far, in whole metres.</summary>
    public int Metres => (int)Math.Round(metres, MidpointRounding.AwayFromZero);

    public bool HasDistance => metres > 0;

    /// <summary>How many gaps the heart has had.</summary>
    public int Gaps { get; private set; }

    /// <summary>One heart reading: kept, and said why to buzz Ease off now, or null.</summary>
    public EaseOffReason? Heart(TimeSpan at, double bpm)
    {
        if (!double.IsFinite(bpm) || bpm <= 0)
        {
            return null;
        }
        lastHeart = at;
        if (inGap)
        {
            inGap = false;
            gapEnded = true;
        }
        return Pulse.Heard(new HeartReading(at, (int)Math.Round(bpm, MidpointRounding.AwayFromZero)));
    }

    public void Cadence(TimeSpan at, double perMinute)
    {
        if (!double.IsFinite(perMinute) || perMinute < 0)
        {
            return;
        }
        var whole = (int)Math.Round(perMinute, MidpointRounding.AwayFromZero);
        cadence.Add(new CadencePoint(at, whole));
        LastCadence = whole;
    }

    /// <summary>The distance so far, as Health Services totals it.</summary>
    public void Distance(double total)
    {
        if (double.IsFinite(total) && total > metres)
        {
            metres = total;
        }
    }

    /// <summary>Looks at the heart now: a gap begins once no reading has come for <see cref="GapAfter"/>, and ends at the next.</summary>
    public ReadingGap Look(TimeSpan now)
    {
        if (!watchesHeart)
        {
            return ReadingGap.None;
        }
        if (gapEnded)
        {
            gapEnded = false;
            return ReadingGap.Ended;
        }
        if (!inGap && now - lastHeart > GapAfter)
        {
            inGap = true;
            Gaps++;
            return ReadingGap.Began;
        }
        return ReadingGap.None;
    }
}
