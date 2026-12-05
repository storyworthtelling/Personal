using Storyworthtelling.Time;

namespace Watch.Domain.Wave;

/// <summary>Whether the owner let Wave read the step counter: not asked yet, yes, or no.</summary>
public enum StepAccess
{
    Unasked,
    Granted,
    Refused,
}

/// <summary>What the screen's one button does.</summary>
public enum TempoAction
{
    None,

    /// <summary>Turn tempo on, asking for the step counter first when it isn't granted.</summary>
    TurnOn,

    TurnOff,
}

/// <summary>Match your steps, drawn: one sentence, and a button's words (null for none) and what it does.</summary>
public sealed record TempoView(string Sentence, string? Label, TempoAction Action);

/// <summary>
/// Match your steps (P14 C5, W-6.1.9; no mockup draws it): where cadence tempo is turned on and off, the step counter asked for
/// on screen, a refusal said where it happened (WD §6), and what the steps come to said plainly. Reached from Browse.
/// </summary>
public static class TempoScreen
{
    public static TempoView Of(bool sensor, StepAccess access, bool on, bool playingHere, int? stepsPerMinute)
    {
        if (!sensor)
        {
            return new TempoView(WaveWords.CantCountSteps, null, TempoAction.None);
        }
        if (on)
        {
            var sentence = !playingHere ? WaveWords.StepsWaiting
                : Gaits.Of(stepsPerMinute) is Gait.Walking or Gait.Running ? WaveWords.Steps(stepsPerMinute!.Value)
                : WaveWords.StepsStill;
            return new TempoView(sentence, WaveWords.TurnOff, TempoAction.TurnOff);
        }
        return access == StepAccess.Refused
            ? new TempoView(WaveWords.StepsRefused, WaveWords.AskAgain, TempoAction.TurnOn)
            : new TempoView(WaveWords.StepsOff, WaveWords.TurnOn, TempoAction.TurnOn);
    }

    /// <summary>
    /// Whether the screen's rows are built again (fix round, finding 10): only when the button's words or act change. A new step
    /// count, once a second, only changes the sentence.
    /// </summary>
    public static bool Rebuilds(TempoView? shown, TempoView next) =>
        shown is null || shown.Label != next.Label || shown.Action != next.Action;
}
