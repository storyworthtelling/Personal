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

    /// <summary>
    /// The phone couldn't tell whether the person is away (a calendar it couldn't read, or a gather that failed; release E fix round):
    /// no card, and asked again a few times while the hour lasts.
    /// </summary>
    Unknown,
}

/// <summary>
/// The eating-out card's rule (P14 E2, W-9.1.3, A28: "Outside workouts, one silent card: a reminder to log food when away at the
/// dinner hour"). The watch checks at the dinner hour's start, asks the phone then, and shows the card only when the phone judged the
/// person away, the hour is on, no session runs and it hasn't been shown today. A session is checked again every <see cref="Retry"/>
/// while the hour lasts, and a silent phone or an evening it couldn't judge is asked again a few times spaced through the hour
/// (release E fix round); everything else waits for tomorrow's hour. Times are the watch's own clock: the dinner
/// hour is a time of day, so a person away in another zone is reminded at their dinner time there. Pure.
///
/// <para>Tomorrow's check is today's hour a day on, at today's offset; across a clock change it is an hour off until the next
/// answer from the phone sets it again, which is the first thing the check does. The hour's alarm at 23:59 and its "tomorrow"
/// across midnight are the watch's clock; the phone never sends an hour that runs past midnight.</para>
/// </summary>
public static class DinnerCard
{
    /// <summary>How soon a check that met a session tries again, and the closest two re-asks come. Chosen, not measured.</summary>
    public static readonly TimeSpan Retry = TimeSpan.FromMinutes(15);

    /// <summary>
    /// The most re-asks of a silent phone or an unknown evening in one dinner hour (release E fix round), spaced through it by
    /// <see cref="ReAskAfter"/>. Chosen, not measured.
    /// </summary>
    public const int MaxReAsks = 3;

    // The shortest window Android 12 and later keeps to for a windowed alarm; a shorter one may be stretched to it.
    private static readonly TimeSpan PlatformWindow = TimeSpan.FromMinutes(10);

    private static readonly TimeSpan ShortestWindow = TimeSpan.FromMinutes(1);

    /// <param name="answer">The phone's answer on <c>beat/dinner</c>, or null when it didn't answer.</param>
    /// <param name="carried">The hour the alarm carried (or null), which times an answer that couldn't tell even the hour.</param>
    /// <param name="now">The watch's clock.</param>
    /// <param name="shownOn">The day the card was last shown, or null.</param>
    /// <param name="sessionLive">Whether a session is running on the watch.</param>
    /// <param name="allowed">Whether the watch lets Beat post a card.</param>
    public static DinnerVerdict Decide(DinnerTonight? answer, BeatDinner? carried, DateTimeOffset now, DateOnly? shownOn, bool sessionLive, bool allowed)
    {
        if (answer is null)
        {
            return DinnerVerdict.NoAnswer;
        }
        if (Cancels(answer))
        {
            return DinnerVerdict.NoDinnerHour;
        }
        var dinner = answer.Dinner ?? carried;
        var presence = answer.Dinner?.Away ?? DinnerPresence.Unknown;
        if (dinner is null)
        {
            return DinnerVerdict.Unknown;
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
        if (presence == DinnerPresence.Home)
        {
            return DinnerVerdict.NotAway;
        }
        if (presence == DinnerPresence.Unknown)
        {
            return DinnerVerdict.Unknown;
        }
        if (sessionLive)
        {
            return DinnerVerdict.InSession;
        }
        return allowed ? DinnerVerdict.Show : DinnerVerdict.NotAllowed;
    }

    /// <summary>Whether the answer says the household gave no dinner hour, so the alarm goes.</summary>
    public static bool Cancels(DinnerTonight? answer) => answer is { Dinner: null, Unread: false };

    /// <summary>
    /// The hour that times the next check: the answer's when it gave one, else (no answer, or one that couldn't tell even the hour)
    /// the one the alarm carried; null when the household gave none, or nothing is known (a restart's check with no answer).
    /// </summary>
    public static BeatDinner? Timing(DinnerTonight? answer, BeatDinner? carried) => answer switch
    {
        null => carried,
        { Dinner: { } dinner } => dinner,
        { Unread: true } => carried,
        _ => null,
    };

    /// <summary>
    /// When to check after a check that came to <paramref name="verdict"/>: a session again after <see cref="Retry"/> while the hour
    /// lasts; a silent phone or an unknown evening again after <see cref="ReAskAfter"/> while the hour lasts (so at most
    /// <see cref="MaxReAsks"/> times); an early check at the hour; everything else at tomorrow's hour. Null with no dinner hour known.
    /// </summary>
    public static DateTimeOffset? After(DinnerVerdict verdict, BeatDinner? dinner, DateTimeOffset now)
    {
        if (dinner is null)
        {
            return null;
        }
        var (start, end) = Window(dinner, now);
        var settled = now < start ? start : start.AddDays(1);
        var again = verdict switch
        {
            DinnerVerdict.InSession => Retry,
            DinnerVerdict.NoAnswer or DinnerVerdict.Unknown => ReAskAfter(dinner),
            _ => (TimeSpan?)null,
        };
        return again is { } wait && now >= start && now + wait < end ? now + wait : settled;
    }

    /// <summary>The spacing of re-asks: the hour shared out among <see cref="MaxReAsks"/> of them, never closer than <see cref="Retry"/>.</summary>
    public static TimeSpan ReAskAfter(BeatDinner dinner)
    {
        ArgumentNullException.ThrowIfNull(dinner);
        var shared = dinner.Length / (MaxReAsks + 1);
        return shared > Retry ? shared : Retry;
    }

    /// <summary>
    /// The alarm's window from <paramref name="at"/> (release E fix round): ten minutes, the shortest Android keeps to, cut to what is
    /// left of the dinner hour so a short hour isn't slept through, and never under a minute.
    /// </summary>
    public static TimeSpan AlarmWindow(DateTimeOffset at, BeatDinner dinner)
    {
        ArgumentNullException.ThrowIfNull(dinner);
        var (_, end) = Window(dinner, at);
        var left = end - at;
        var window = left < PlatformWindow ? left : PlatformWindow;
        return window < ShortestWindow ? ShortestWindow : window;
    }

    // Today's dinner hour on the watch's clock, at now's offset.
    private static (DateTimeOffset Start, DateTimeOffset End) Window(BeatDinner dinner, DateTimeOffset now)
    {
        var start = new DateTimeOffset(DayOf(now).ToDateTime(dinner.At), now.Offset);
        return (start, start + dinner.Length);
    }

    private static DateOnly DayOf(DateTimeOffset now) => DateOnly.FromDateTime(now.DateTime);
}
