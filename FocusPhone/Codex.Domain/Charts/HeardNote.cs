namespace Codex.Domain.Charts;

/// <summary>A note heard in a recording: when it sounded, in seconds from the start, which key of the piano it is (60 is
/// middle C) and how surely and strongly it sounded, 0 to 1.</summary>
public readonly record struct HeardNote(double Start, double End, int Pitch, double Loudness)
{
    public int PitchClass => Pitch % 12;

    /// <summary>How long it sounds between two moments.</summary>
    public double Within(double from, double to) => Math.Max(0, Math.Min(End, to) - Math.Max(Start, from));
}
