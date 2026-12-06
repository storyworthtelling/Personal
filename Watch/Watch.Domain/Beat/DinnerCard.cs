namespace Watch.Domain.Beat;

/// <summary>What the wrist did with the eating-out card at the dinner hour (P14 E2), said in the log by its name.</summary>
public enum DinnerVerdict
{
    /// <summary>Away, inside the hour, no session, not shown today: the card is shown.</summary>
    Show,

    /// <summary>The phone judged the person home for dinner.</summary>
    NotAway,

    /// <summary>The card was already shown today.</summary>
    AlreadyShown,

    /// <summary>A session is running: never during a workout (A28); asked again while the hour lasts.</summary>
    InSession,

    /// <summary>The phone didn't answer, so there is no judgement: asked again while the hour lasts.</summary>
    NoAnswer,

    /// <summary>The household has given no dinner hour.</summary>
    NoDinnerHour,

    /// <summary>The check came outside the dinner hour.</summary>
    OutsideTheHour,

    /// <summary>The watch doesn't allow Beat's notifications, so the card can't be shown.</summary>
    NotAllowed,
}

/// <summary>
/// The eating-out card's rule (P14 E2, W-9.1.3, A28: "Outside workouts, one silent card: a reminder to log food when away at the
/// dinner hour"). The watch checks at the dinner hour's start, asks the phone then, and shows the card only when the phone judged the
/// person away, the hour is on, no session runs and it hasn't been shown today. A session or a silent phone is asked again every
/// <see cref="Retry"/> while the hour lasts; everything else waits for tomorrow's hour. Times are the watch's own clock: the dinner
/// hour is a time of day, so a person away in another zone is reminded at their dinner time there. Pure.
///
/// <para>Tomorrow's check is today's hour a day on, at today's offset; across a clock change it is an hour off until the next
/// answer from the phone sets it again, which is the first thing the check does.</para>
/// </summary>
public static class DinnerCard
{
    /// <summary>How soon a check that met a session or a silent phone tries again. Chosen, not measured.</summary>
    public static readonly TimeSpan Retry = TimeSpan.FromMinutes(15);

    /// <param name="dinner">The dinner hour from the phone's fresh answer; null when the household has none.</param>
    /// <param name="answered">Whether the phone answered this check at all.</param>
    /// <param name="now">The watch's clock.</param>
    /// <param name="shownOn">The day the card was last shown, or null.</param>
    /// <param name="sessionLive">Whether a session is running on the watch.</param>
    /// <param name="allowed">Whether the watch lets Beat post a card.</param>
    public static DinnerVerdict Decide(BeatDinner? dinner, bool answered, DateTimeOffset now, DateOnly? shownOn, bool sessionLive, bool allowed)
    {
        if (!answered)
        {
            return DinnerVerdict.NoAnswer;
        }
        if (dinner is null)
        {
            return DinnerVerdict.NoDinnerHour;
        }
        if (shownOn == DayOf(now))
        {
            return DinnerVerdict.AlreadyShown;
        }
        var (start, end) = Window(dinner, now);
        if (now < start || now >= end)
        {
            return DinnerVerdict.OutsideTheHour;
        }
        if (!dinner.Away)
        {
            return DinnerVerdict.NotAway;
        }
        if (sessionLive)
        {
            return DinnerVerdict.InSession;
        }
        return allowed ? DinnerVerdict.Show : DinnerVerdict.NotAllowed;
    }

    /// <summary>
    /// When to check next, given an answer from the phone: today's hour (now, inside it) unless it has passed or the card was shown
    /// today, else tomorrow's. Null with no dinner hour: nothing to wait for until the phone gives one.
    /// </summary>
    public static DateTimeOffset? NextCheck(BeatDinner? dinner, DateTimeOffset now, DateOnly? shownOn)
    {
        if (dinner is null)
        {
            return null;
        }
        var (start, end) = Window(dinner, now);
        if (shownOn != DayOf(now) && now < end)
        {
            return now < start ? start : now;
        }
        return start.AddDays(1);
    }

    /// <summary>
    /// When to check after a check that came to <paramref name="verdict"/>: a session or a silent phone again after
    /// <see cref="Retry"/> while the hour lasts; an early check at the hour; everything else at tomorrow's hour. Null with no dinner
    /// hour known, from the answer or the alarm that carried the last one.
    /// </summary>
    public static DateTimeOffset? After(DinnerVerdict verdict, BeatDinner? dinner, DateTimeOffset now)
    {
        if (dinner is null)
        {
            return null;
        }
        var (start, end) = Window(dinner, now);
        var settled = now < start ? start : start.AddDays(1);
        return verdict switch
        {
            DinnerVerdict.InSession or DinnerVerdict.NoAnswer => now + Retry < end && now >= start ? now + Retry : settled,
            _ => settled,
        };
    }

    // Today's dinner hour on the watch's clock, at now's offset.
    private static (DateTimeOffset Start, DateTimeOffset End) Window(BeatDinner dinner, DateTimeOffset now)
    {
        var start = new DateTimeOffset(DayOf(now).ToDateTime(dinner.At), now.Offset);
        return (start, start + dinner.Length);
    }

    private static DateOnly DayOf(DateTimeOffset now) => DateOnly.FromDateTime(now.DateTime);
}
