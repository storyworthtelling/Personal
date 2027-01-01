using System.Globalization;
using Codex.Domain.Audio;

namespace Codex.Domain.Car;

/// <summary>What one of Score's own buttons beside Play does.</summary>
public enum CarAct
{
    Back,
    Forward,
    ToPodcasts,
    ToMusic,
    Shuffle,
    Radio,
    Speed,
}

/// <summary>One of Score's buttons: what it does, and its words (the car draws the mark, and says the words).</summary>
public sealed record CarButton(CarAct Act, string Words);

/// <summary>
/// The buttons beside Play (boards 4 and 5): a song has the way to the podcast, Shuffle and Radio; an episode has back 15
/// and on 30 where a song's skips sit, the way to the music, and its speed. The car shows them in this order.
/// </summary>
public static class CarControls
{
    public static readonly TimeSpan BackBy = TimeSpan.FromSeconds(15);
    public static readonly TimeSpan ForwardBy = TimeSpan.FromSeconds(30);

    /// <param name="other">Whether the other side has anything to go to.</param>
    /// <param name="shuffles">Whether what is playing can be shuffled: a run with streamed songs in it can't.</param>
    public static IReadOnlyList<CarButton> For(CarSide side, bool other, bool shuffles, bool shuffled, float speed)
    {
        var buttons = new List<CarButton>();
        if (side == CarSide.Podcasts)
        {
            buttons.Add(new(CarAct.Back, "Back 15 seconds"));
            buttons.Add(new(CarAct.Forward, "On 30 seconds"));
            if (other)
            {
                buttons.Add(new(CarAct.ToMusic, "To music"));
            }
            buttons.Add(new(CarAct.Speed, $"Speed {Said(speed)}"));
            return buttons;
        }

        if (other)
        {
            buttons.Add(new(CarAct.ToPodcasts, "To podcasts"));
        }
        if (shuffles)
        {
            buttons.Add(new(CarAct.Shuffle, shuffled ? "Shuffle is on" : "Shuffle"));
        }
        buttons.Add(new(CarAct.Radio, "Radio from this song"));
        return buttons;
    }

    /// <summary>The next of the speeds Score's own page offers, and round to the first after the last.</summary>
    public static float NextSpeed(float speed)
    {
        foreach (var preset in PlaybackSettings.Presets)
        {
            if (preset > speed + 0.01f)
            {
                return preset;
            }
        }
        return PlaybackSettings.Presets[0];
    }

    /// <summary>Where a jump lands: never before the start or past the end.</summary>
    public static TimeSpan Jump(TimeSpan position, TimeSpan duration, TimeSpan by)
    {
        var to = position + by;
        return to < TimeSpan.Zero ? TimeSpan.Zero : duration > TimeSpan.Zero && to > duration ? duration : to;
    }

    private static string Said(float speed) => speed.ToString("0.#", CultureInfo.InvariantCulture) + "x";
}

/// <summary>
/// Who may look at Score's shelf from outside: Android Auto and the Assistant that speaks for it. Anything else on the
/// phone is turned away, since the library's names are the owner's.
/// </summary>
public static class CarGuests
{
    public const string AndroidAuto = "com.google.android.projection.gearhead";

    private static readonly IReadOnlySet<string> Assistants = new HashSet<string>(StringComparer.Ordinal)
    {
        "com.google.android.googlequicksearchbox",
        "com.google.android.carassistant",
    };

    public static bool Welcome(string? package, string self) =>
        package == AndroidAuto || package == self || (package is not null && Assistants.Contains(package));

    /// <summary>Everyone who is handed the pictures.</summary>
    public static IReadOnlyList<string> Everyone => [AndroidAuto, .. Assistants];
}

/// <summary>The car's log lines: what was done and how many, never a title or a name.</summary>
public static class CarLog
{
    public static string Connected(string package) => $"CAR connected: {(package == CarGuests.AndroidAuto ? "Android Auto" : "the Assistant")}";

    public const string Gone = "CAR disconnected";

    public static string Started(CarStart start, string how) =>
        $"CAR started {(start.Side == CarSide.Music ? "music" : "podcasts")} from {how}: {start.Index + 1} of {start.Ids.Count}";

    public static string Nothing(string how) => $"CAR nothing to play from {how}";

    public static string Refused(string how) => $"CAR the player didn’t start from {how}";
}
