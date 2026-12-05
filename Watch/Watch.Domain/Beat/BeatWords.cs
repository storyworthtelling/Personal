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

    // A kind as the middle of a sentence: "a run", "strength", "the treadmill".
    private static string Noun(BeatKind kind) => kind switch
    {
        BeatKind.Strength or BeatKind.Mobility => Bare(kind),
        BeatKind.Treadmill => "the treadmill",
        _ => "a " + Bare(kind),
    };

    private static string Bare(BeatKind kind) => Title(kind).ToLowerInvariant();
}
