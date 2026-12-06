namespace Watch.Domain.Beat;

/// <summary>
/// How much one Beat message carries (P14 D1). Both ends hold to these: each cuts to them before it encodes (the watch thins a
/// long session's series), and <see cref="BeatCodec"/> refuses a message past any of them. Chosen, not measured: the fullest
/// session (every series at its limit, every number at its widest) stays under <see cref="MaxBytes"/>, the budget Dash's and
/// Wave's messages keep, well inside the 100 KB the Data Layer documents for a data item.
/// </summary>
public static class BeatLimits
{
    /// <summary>The most one encoded message may be.</summary>
    public const int MaxBytes = 64 * 1024;

    /// <summary>Exercises in one session.</summary>
    public const int Exercises = 30;

    /// <summary>An exercise's name: characters.</summary>
    public const int Name = 40;

    /// <summary>Sets of one exercise.</summary>
    public const int Sets = 20;

    /// <summary>Reps of one set.</summary>
    public const int Reps = 100;

    /// <summary>The longest rest after a set.</summary>
    public static readonly TimeSpan Rest = TimeSpan.FromMinutes(10);

    /// <summary>The longest session, planned or recorded; anything a session holds is within it.</summary>
    public static readonly TimeSpan Session = TimeSpan.FromHours(6);

    /// <summary>The slowest and the fastest tempo a band may name, in beats a minute.</summary>
    public const int SlowestTempo = 40;

    public const int FastestTempo = 240;

    /// <summary>The lowest and the highest heart rate either end believes, in beats a minute.</summary>
    public const int LowestHeart = 25;

    public const int HighestHeart = 250;

    /// <summary>The highest cadence, a minute.</summary>
    public const int Cadence = 300;

    /// <summary>Points in one series (heart rate, cadence): a point every five seconds for two hours; a longer session is thinned.</summary>
    public const int SeriesPoints = 1440;

    /// <summary>Sets one session records.</summary>
    public const int SetsDone = 200;

    /// <summary>Ease off moments one session records.</summary>
    public const int EaseOffs = 50;

    /// <summary>The farthest one session goes, in metres.</summary>
    public const int Metres = 200_000;

    /// <summary>
    /// The longest dinner hour the wire carries (P14 E2): six hours, past any family dinner; a longer one is cut to it on the phone.
    /// Chosen, not measured.
    /// </summary>
    public static readonly TimeSpan LongestDinner = TimeSpan.FromHours(6);
}
