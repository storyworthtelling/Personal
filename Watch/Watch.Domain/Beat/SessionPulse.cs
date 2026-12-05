namespace Watch.Domain.Beat;

/// <summary>
/// The session's heart (P14 D3, W-7.1.5, A24, A29): every reading kept for the hand-back, and watched for worrying exertion
/// by <see cref="ExertionWatch"/> only when today's answer carried zone limits, each Ease off kept as a mark. With no limits
/// there is nothing to judge against, so it never says Ease off. Live readings arrive with Health Services in D4; until then a
/// strength session hears none and holds nothing. In memory only. Pure: the clock is the readings' own.
/// </summary>
public sealed class SessionPulse
{
    private readonly ExertionWatch? watch;
    private readonly List<HeartPoint> heart = [];
    private readonly List<EaseOffMark> easeOffs = [];

    public SessionPulse(ZoneLimits? limits)
    {
        watch = limits is null ? null : new ExertionWatch(limits);
    }

    /// <summary>Whether there are limits to judge the heart against.</summary>
    public bool Watches => watch is not null;

    public IReadOnlyList<HeartPoint> Heart => heart;

    public IReadOnlyList<EaseOffMark> EaseOffs => easeOffs;

    /// <summary>The last heart rate heard, for the set's quiet line; null before any.</summary>
    public int? Last { get; private set; }

    public void RestBegan(TimeSpan at) => watch?.RestBegan(at);

    public void RestEnded(TimeSpan at) => watch?.RestEnded(at);

    /// <summary>Keeps one reading; says why to buzz "Ease off" now, or null.</summary>
    public EaseOffReason? Heard(HeartReading reading)
    {
        ArgumentNullException.ThrowIfNull(reading);
        heart.Add(new HeartPoint(reading.At, reading.Bpm));
        Last = reading.Bpm;
        if (watch?.Observe(reading) is not { } why)
        {
            return null;
        }
        easeOffs.Add(new EaseOffMark(reading.At, why));
        return why;
    }
}
