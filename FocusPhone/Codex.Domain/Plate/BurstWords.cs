using Storyworthtelling.Time;

namespace Codex.Domain.Plate;

/// <summary>The words of the approved burst boards (the Plate card, boards 5 to 8), as drawn.</summary>
public static class BurstWords
{
    private static readonly string[] CountWords =
        ["none", "one", "two", "three", "four", "five", "six", "seven", "eight", "nine", "ten", "eleven", "twelve"];

    private static readonly string[] Ordinals =
        ["first", "second", "third", "fourth", "fifth", "sixth", "seventh", "eighth", "ninth", "tenth", "eleventh", "twelfth"];

    /// <summary>Under the switches while Capture is held (board 5).</summary>
    public static string Holding(int taken) => $"Hold Capture for a burst. Let go to stop · {Quantities.Number(taken)} taken";

    /// <summary>The Camera page's answer once a burst has gone into the Darkroom.</summary>
    public static string Kept(int frames, DateTime at) =>
        $"A burst of {Quantities.Number(frames)} in the Darkroom · {TimeFormats.Clock12(at)}";

    /// <summary>The slip on a burst's fanned stack (board 6).</summary>
    public static string Slip(DarkroomItem burst) => $"Burst · {Quantities.Number(burst.Frames.Count)}";

    /// <summary>The line under the tray with a burst in it (board 6).</summary>
    public static string Tray(DarkroomItem burst)
    {
        var head = $"A burst of {Quantities.Number(burst.Frames.Count)}, {TimeFormats.Clock12(burst.CapturedAt)}.";
        return burst.PickedNames.Count > 0
            ? $"{head} Plate has picked the best of {Names(burst.PickedNames)}. Tap it to see."
            : $"{head} Tap it to pick the best.";
    }

    /// <summary>What a burst's print says to a screen reader.</summary>
    public static string Cell(DarkroomItem burst, DateTime now) =>
        $"Burst of {Quantities.Number(burst.Frames.Count)}, {RelativeTime.Format(burst.CapturedAt, now)}";

    /// <summary>The burst screen's heading.</summary>
    public static string Title(int frames) => $"Burst · {Quantities.Count(frames, "picture")}";

    /// <summary>The status line while the frames are read.</summary>
    public static string Looking(int frames) => $"Looking for the best of {Quantities.Count(frames, "picture")}";

    /// <summary>The line under the heading (boards 7 and 8).</summary>
    public static string Line(DateTime at, BurstChoice choice)
    {
        var when = TimeFormats.Clock12(at);
        if (choice.OneFrame)
        {
            return $"{when} · the best one is ringed";
        }

        return $"{when} · no one picture has {(choice.Best.Count == 2 ? "both" : "everyone")} at their best";
    }

    /// <summary>The why card's first line.</summary>
    public static string Why(BurstChoice choice, int frames = 0)
    {
        if (!choice.OneFrame)
        {
            var parts = choice.Best.GroupBy(best => best.Frame, best => best.Name)
                .Select((group, index) => index == 0
                    ? $"{Names([.. group])} {(group.Count() == 1 ? "is" : "are")} best in the {Ordinal(group.Key)}"
                    : $"{Names([.. group])} in the {Ordinal(group.Key)}");
            return string.Join(", ", parts) + ".";
        }

        return choice.Best.Count switch
        {
            0 => $"The best of the {Quantities.Number(frames)}.",
            1 => $"The best of {choice.Best[0].Name}.",
            2 => $"{Names([.. choice.Best.Select(best => best.Name)])}, both at their best.",
            _ => $"{Names([.. choice.Best.Select(best => best.Name)])}, all at their best.",
        };
    }

    /// <summary>The why card's second line.</summary>
    public static string Detail(BurstChoice choice, int frames)
    {
        if (!choice.OneFrame)
        {
            var keep = choice.Picked.Count == 2 ? "both" : $"all {Spelled(choice.Picked.Count)}";
            return $"Keep {keep}, and the other {Quantities.Number(frames - choice.Picked.Count)} go. "
                + "A tap on any frame rings it or takes its ring off.";
        }

        var lines = new List<string> { "Eyes open, smiling, looking at you, sharp." };
        var crossed = choice.CrossedOut.Count;
        if (crossed > 0)
        {
            lines.Add(crossed == 1
                ? "One is blurred or blinking and is crossed out."
                : $"{Capital(Spelled(crossed))} are blurred or blinking and are crossed out.");
        }

        var more = frames - choice.Picked.Count - crossed;
        if (more > 0)
        {
            lines.Add(more == 1 ? "1 more is on the strip." : $"{Quantities.Number(more)} more are on the strip.");
        }
        return string.Join(" ", lines);
    }

    /// <summary>The primary button: keep what is ringed.</summary>
    public static string Keep(int ringed) => ringed == 1 ? "Keep this one" : $"Keep these {Quantities.Number(ringed)}";

    /// <summary>The quiet button: keep every frame.</summary>
    public static string KeepAll(int frames) => $"Keep all {Quantities.Number(frames)}";

    /// <summary>What a frame on the strip says to a screen reader.</summary>
    public static string Frame(int index, int frames, bool ringed, bool crossedOut)
    {
        var line = $"Picture {Quantities.Number(index + 1)} of {Quantities.Number(frames)}";
        return ringed ? line + ", ringed" : crossedOut ? line + ", crossed out" : line;
    }

    private static string Names(IReadOnlyList<string> names) => names.Count switch
    {
        0 => string.Empty,
        1 => names[0],
        _ => $"{string.Join(", ", names.Take(names.Count - 1))} and {names[^1]}",
    };

    private static string Ordinal(int index) => index < Ordinals.Length ? Ordinals[index] : Suffixed(index + 1);

    private static string Suffixed(int n) => (n % 100) is >= 11 and <= 13
        ? $"{n}th"
        : (n % 10) switch { 1 => $"{n}st", 2 => $"{n}nd", 3 => $"{n}rd", _ => $"{n}th" };

    private static string Spelled(int count) => count < CountWords.Length ? CountWords[count] : Quantities.Number(count);

    private static string Capital(string word) => word.Length == 0 ? word : char.ToUpperInvariant(word[0]) + word[1..];
}
