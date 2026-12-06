namespace Watch.Domain.Beat;

/// <summary>
/// Beat's fixed words (WD §6, A37; P14 D1): the mockups' own where they draw them, one short sentence at most, never an
/// exclamation, nothing to praise or score (A29).
/// </summary>
public static class BeatWords
{
    /// <summary>The one buzz with words (A24; mock: Ease off).</summary>
    public const string EaseOff = "Ease off";

    /// <summary>A session's title, from its kind (mock: Today's workout, "Strength").</summary>
    public static string Title(BeatKind kind) => kind switch
    {
        BeatKind.Strength => "Strength",
        BeatKind.Run => "Run",
        BeatKind.Walk => "Walk",
        BeatKind.Treadmill => "Treadmill",
        BeatKind.Cycle => "Ride",
        BeatKind.Row => "Row",
        BeatKind.Mobility => "Mobility",
        _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, "Not one of Beat's kinds."),
    };

    /// <summary>What the morning changed, as the line under Start (mock: "Swapped from a run"), or null when nothing did.</summary>
    public static string? Change(MorningChange change) => change switch
    {
        { What: ChangeKind.Swapped, From: { } from } => $"Swapped from {Noun(from)}",
        { What: ChangeKind.Skipped, From: { } from } => $"Today’s {Bare(from)} was skipped",
        _ => null,
    };

    /// <summary>Today with no session (W-7.1.2).</summary>
    public const string RestDay = "Rest day";

    /// <summary>The one action on Today's workout (A25).</summary>
    public const string Start = "Start";

    /// <summary>Ends the session early, undo-first.</summary>
    public const string Stop = "Stop";

    /// <summary>Over Stop's undo ring: the session ends when the ring empties (WD §9).</summary>
    public const string Stopping = "Stopping";

    /// <summary>The notification channel the session's foreground service posts in, as the watch's settings name it.</summary>
    public const string Channel = "Workouts";

    /// <summary>The eating-out card's channel, as the watch's settings name it (P14 E2).</summary>
    public const string DinnerChannel = "Dinner";

    /// <summary>The eating-out card's title (A28): one silent card at the dinner hour when away.</summary>
    public const string DinnerTitle = "Eating out";

    /// <summary>The eating-out card's line: where the meal is logged, the phone's own button by its name.</summary>
    public const string DinnerText = "Log dinner on your phone with “I ate something else.”";

    /// <summary>The session's notification and Ongoing Activity, under the session's title.</summary>
    public const string UnderWay = "Under way";

    /// <summary>Under Stop's undo ring, as Dash says it.</summary>
    public const string TapToUndo = "Tap to undo";

    /// <summary>Under a set's number (mock: A set).</summary>
    public const string Reps = "reps";

    /// <summary>The set's prompt (A23).</summary>
    public const string TapWhenDone = "Tap anywhere when done";

    /// <summary>The quiet line while Constitution is asked.</summary>
    public const string Asking = "Asking your phone.";

    /// <summary>Done, while the session goes to the phone.</summary>
    public const string Sending = "Sending to your phone.";

    /// <summary>Done, once Constitution kept it (mock: Done).</summary>
    public const string Sent = "Sent to your phone";

    /// <summary>Done, when the phone could not take it: it is held and tried again when the phone is near or Beat opens.</summary>
    public const string Waiting = "Waiting for your phone.";

    /// <summary>The heart rate's unit (mock: A set, A run, Ease off).</summary>
    public const string Bpm = "bpm";

    /// <summary>Steps a minute's unit (mock: A run).</summary>
    public const string Spm = "spm";

    /// <summary>Distance's unit (mock: A run).</summary>
    public const string Km = "km";

    /// <summary>Why a session records less than it might, as one plain sentence; null when nothing is missing.</summary>
    public static string? For(SensorTrouble trouble) => trouble switch
    {
        SensorTrouble.None => null,
        SensorTrouble.HeartRefused => "Heart rate isn’t allowed, so it isn’t recorded.",
        SensorTrouble.StepsRefused => "Steps aren’t allowed, so cadence isn’t recorded.",
        SensorTrouble.Unavailable => "This watch can’t record this workout.",
        _ => throw new ArgumentOutOfRangeException(nameof(trouble), trouble, "Not a trouble Beat knows."),
    };

    public static string For(BeatTrouble trouble) => trouble switch
    {
        BeatTrouble.NoPhone => "Your phone isn’t in reach.",
        BeatTrouble.NoAnswer => "Your phone didn’t answer.",
        BeatTrouble.Unreadable => "This watch can’t read what your phone sent.",
        _ => throw new ArgumentOutOfRangeException(nameof(trouble), trouble, "Not a trouble Beat knows."),
    };

    /// <summary>"Set 2 of 3".</summary>
    public static string SetOf(int set, int sets) => $"Set {set} of {sets}";

    /// <summary>"Next: push-up", the next exercise's name in the middle of a sentence.</summary>
    public static string Next(string name) => "Next: " + (name.Length == 0 ? name : char.ToLowerInvariant(name[0]) + name[1..]);

    /// <summary>A rest or a hold on the clock, "0:27": whole seconds rounded up, so it shows 0:00 only as the rest ends.</summary>
    public static string Clock(TimeSpan left)
    {
        var seconds = (int)Math.Ceiling(Math.Max(0, left.TotalSeconds));
        return $"{seconds / 60}:{seconds % 60:00}";
    }

    /// <summary>"35 min · 5 exercises": a length in the watch's short words, then how many exercises.</summary>
    public static string Summary(TimeSpan length, int exercises) =>
        $"{Length(length)} · {exercises} {(exercises == 1 ? "exercise" : "exercises")}";

    // A length as Dash says one: "Under a minute", "35 min", "1 h 5 min".
    private static string Length(TimeSpan length)
    {
        if (length < TimeSpan.FromMinutes(1))
        {
            return "Under a minute";
        }
        var minutes = (int)length.TotalMinutes;
        if (minutes < 60)
        {
            return $"{minutes} min";
        }
        return minutes % 60 == 0 ? $"{minutes / 60} h" : $"{minutes / 60} h {minutes % 60} min";
    }

    // A kind as the middle of a sentence: "a run", "strength", "the treadmill".
    private static string Noun(BeatKind kind) => kind switch
    {
        BeatKind.Strength or BeatKind.Mobility => Bare(kind),
        BeatKind.Treadmill => "the treadmill",
        _ => "a " + Bare(kind),
    };

    private static string Bare(BeatKind kind) => Title(kind).ToLowerInvariant();
}
