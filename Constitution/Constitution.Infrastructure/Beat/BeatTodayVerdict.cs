using Watch.Domain.Beat;

namespace Constitution.Infrastructure.Beat;

/// <summary>
/// What the phone does with the wrist's ask for today (P14 D2, E3), from what it found: nobody marked as the person this phone
/// delivers for comes first, since then there is no week to read at all and the weekly log should name the setup step rather than
/// a week that would not read. Pure.
/// </summary>
public static class BeatTodayVerdict
{
    public static BeatOutcome Of(bool noOwner, bool hasToday)
    {
        if (noOwner)
        {
            return BeatOutcome.NoOwner;
        }

        return hasToday ? BeatOutcome.Answered : BeatOutcome.NoPlan;
    }

    /// <summary>Whether the ask goes unanswered, so the wrist keeps what it has and asks again.</summary>
    public static bool LeavesUnanswered(BeatOutcome outcome) => outcome != BeatOutcome.Answered;
}
