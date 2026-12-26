using Storyworthtelling.Time;

namespace Codex.Domain.Music;

/// <summary>What Workout says about the library's tempos.</summary>
public static class TempoWords
{
    /// <summary>How much of the library has a tempo, or null for an empty one.</summary>
    public static string? Measured(int measured, int songs) => songs == 0
        ? null
        : $"{Quantities.Number(measured)} of {Quantities.Count(songs, "song")} {(songs == 1 ? "has" : "have")} a tempo.";

    /// <summary>What a look through the library came to.</summary>
    public static string Finished(int found, int waiting)
    {
        var said = found == 0 ? "No new tempos found." : $"Found tempos for {Quantities.Count(found, "song")}.";
        return waiting == 0 ? said : $"{said} Score listens to the other {Quantities.Number(waiting)} on Wi-Fi.";
    }
}
