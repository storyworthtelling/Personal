using Watch.Domain.Beat;

namespace Constitution.Infrastructure.Beat;

/// <summary>
/// The heart-rate zones' limits for the wrist (P14 D2, W-8.1.3, A24), worked out on the phone. Pure.
///
/// <para>The maximum is age-predicted with Tanaka's formula (208 − 0.7 × age, rounded), for an age from <see cref="YoungestAge"/> to
/// <see cref="OldestAge"/>, and raised (never lowered) by the highest peak the kept sessions show. A peak is a heart rate held for
/// at least <see cref="SustainedFor"/> (<see cref="SustainedPeak"/>), so a sensor's slip or a hard few seconds is not a maximum; a
/// session with an Ease off mark is left out, since counting the session that went over the limit would raise the limit Ease off
/// judged it by, and each warning would make the next one later; and with a birthdate the history raises the maximum at most
/// <see cref="HistoryRaiseCap"/> beats above the age's, so an optical sensor locked onto a runner's step cadence for minutes cannot
/// become the maximum (release D fix round). With no birthdate, the history alone sets it once it holds
/// <see cref="HistoryAloneSessions"/> such sessions with a peak; with neither, there are no limits and Ease off stays quiet. The
/// five floors are the standard fractions of the maximum (<see cref="FloorPercents"/>).</para>
///
/// <para>Only the limits come out: the birthdate and the age are used here and go nowhere, not to the wire and not to a log.</para>
/// </summary>
public static class ZoneLimitsFromHistory
{
    public const int TanakaIntercept = 208;

    public const double TanakaSlope = 0.7;

    public const int HistoryAloneSessions = 3;

    public const int YoungestAge = 13;

    public const int OldestAge = 100;

    /// <summary>The most the history may raise an age-predicted maximum, in beats a minute. Chosen, not measured.</summary>
    public const int HistoryRaiseCap = 5;

    /// <summary>How long a heart rate is held to count as a peak. Chosen, not measured.</summary>
    public static readonly TimeSpan SustainedFor = TimeSpan.FromSeconds(60);

    /// <summary>Zone 1's to zone 5's floor, as a percentage of the maximum.</summary>
    public static readonly IReadOnlyList<int> FloorPercents = [50, 60, 70, 80, 90];

    public static ZoneLimits? For(DateOnly? birthdate, DateOnly today, IReadOnlyList<KeptSession> history)
    {
        ArgumentNullException.ThrowIfNull(history);

        var peaks = history.Where(kept => kept.Session.EaseOffs.Count == 0).Select(kept => SustainedPeak(kept.Session)).Where(peak => peak is >= BeatLimits.LowestHeart and <= BeatLimits.HighestHeart).ToList();
        var predicted = birthdate is { } born ? Predicted(born, today) : null;

        int maximum;
        if (predicted is { } fromAge)
        {
            maximum = Math.Max(fromAge, Math.Min(peaks.DefaultIfEmpty(0).Max(), fromAge + HistoryRaiseCap));
        }
        else if (peaks.Count >= HistoryAloneSessions)
        {
            maximum = peaks.Max();
        }
        else
        {
            return null;
        }

        maximum = Math.Min(maximum, BeatLimits.HighestHeart);
        var floors = FloorPercents.Select(percent => (int)Math.Round(maximum * percent / 100.0, MidpointRounding.AwayFromZero)).ToList();
        return new ZoneLimits(floors, maximum);
    }

    /// <summary>
    /// The highest heart rate held for at least <see cref="SustainedFor"/>: for each run of readings spanning that long, its lowest,
    /// and the highest of those; 0 when no run of readings spans that long.
    /// </summary>
    public static int SustainedPeak(BeatSession session)
    {
        ArgumentNullException.ThrowIfNull(session);
        var heart = session.Heart;
        var peak = 0;
        var end = 0;
        for (var start = 0; start < heart.Count; start++)
        {
            end = Math.Max(end, start);
            while (end < heart.Count && heart[end].At - heart[start].At < SustainedFor)
            {
                end++;
            }

            if (end == heart.Count)
            {
                break;
            }

            var lowest = int.MaxValue;
            for (var index = start; index <= end; index++)
            {
                lowest = Math.Min(lowest, heart[index].Bpm);
            }

            peak = Math.Max(peak, lowest);
        }

        return peak;
    }

    private static int? Predicted(DateOnly born, DateOnly today)
    {
        var age = today.Year - born.Year;
        if (born.AddYears(age) > today)
        {
            age--;
        }

        if (age is < YoungestAge or > OldestAge)
        {
            return null;
        }

        return (int)Math.Round(TanakaIntercept - (TanakaSlope * age), MidpointRounding.AwayFromZero);
    }
}
