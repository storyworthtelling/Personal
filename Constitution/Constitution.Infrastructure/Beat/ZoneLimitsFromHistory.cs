using Watch.Domain.Beat;

namespace Constitution.Infrastructure.Beat;

/// <summary>
/// The heart-rate zones' limits for the wrist (P14 D2, W-8.1.3, A24), worked out on the phone. Pure.
///
/// <para>The maximum is age-predicted with Tanaka's formula (208 − 0.7 × age, rounded), for an age from <see cref="YoungestAge"/> to
/// <see cref="OldestAge"/>, and raised (never lowered) by the highest peak the kept sessions show, a peak being held across two
/// readings in a row (<see cref="SustainedPeak"/>) so one sensor's slip is not a maximum. With no birthdate, the history alone sets it
/// once it holds <see cref="HistoryAloneSessions"/> sessions with a peak; with neither, there are no limits and Ease off stays quiet.
/// The five floors are the standard fractions of the maximum (<see cref="FloorPercents"/>).</para>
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

    /// <summary>Zone 1's to zone 5's floor, as a percentage of the maximum.</summary>
    public static readonly IReadOnlyList<int> FloorPercents = [50, 60, 70, 80, 90];

    public static ZoneLimits? For(DateOnly? birthdate, DateOnly today, IReadOnlyList<KeptSession> history)
    {
        ArgumentNullException.ThrowIfNull(history);

        var peaks = history.Select(kept => SustainedPeak(kept.Session)).Where(peak => peak is >= BeatLimits.LowestHeart and <= BeatLimits.HighestHeart).ToList();
        var predicted = birthdate is { } born ? Predicted(born, today) : null;

        int maximum;
        if (predicted is { } fromAge)
        {
            maximum = Math.Max(fromAge, peaks.DefaultIfEmpty(0).Max());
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

    /// <summary>The highest heart rate held across two readings in a row: the higher of each neighbouring pair's lower one; 0 with fewer than two.</summary>
    public static int SustainedPeak(BeatSession session)
    {
        ArgumentNullException.ThrowIfNull(session);
        var peak = 0;
        for (var index = 1; index < session.Heart.Count; index++)
        {
            peak = Math.Max(peak, Math.Min(session.Heart[index - 1].Bpm, session.Heart[index].Bpm));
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
