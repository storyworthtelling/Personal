using Watch.Domain.Updates;

namespace Watch.Domain.Wave;

/// <summary>Where cadence tempo hears the beat from.</summary>
public enum TempoFrom
{
    /// <summary>Nothing: tempo is off and Beat is quiet, so the music plays as recorded.</summary>
    None,

    /// <summary>Wave's own step counter (Match your steps).</summary>
    Steps,

    /// <summary>Beat's session, told over <c>beat/tempo</c>.</summary>
    Beat,
}

/// <summary>The beat cadence tempo hears now, and where from; the cadence is null while unknown.</summary>
public sealed record TempoInput(TempoFrom From, int? Cadence);

/// <summary>Beat's last good beat, kept by the receiver, on the watch's clock since boot.</summary>
public sealed record HeldCue(int Beat, TimeSpan At);

/// <summary>
/// Where cadence tempo hears the beat from (P14 D4, W-7.1.6, PC3, A21, A85). While Beat has told Wave a beat within
/// <see cref="Fresh"/>, Beat's beat leads over Wave's own step counter, whether or not Match your steps is on: a session the owner
/// started is the workout tempo is for. Then the step counter, if tempo is on; else nothing. Pure: the clock is passed in.
/// </summary>
public static class TempoLead
{
    /// <summary>How long Beat's beat stays fresh: three of Beat's resends (<c>TempoPace.Resend</c>). Chosen, not measured.</summary>
    public static readonly TimeSpan Fresh = TimeSpan.FromSeconds(15);

    /// <param name="tempoOn">Match your steps.</param>
    /// <param name="cue">Beat's last beat, or null when none was heard this process.</param>
    /// <param name="counted">The step counter's steps a minute, or null while unknown or not counting.</param>
    public static TempoInput Choose(bool tempoOn, HeldCue? cue, TimeSpan now, int? counted)
    {
        if (cue is not null && now >= cue.At && now - cue.At <= Fresh)
        {
            return new TempoInput(TempoFrom.Beat, cue.Beat);
        }
        return tempoOn ? new TempoInput(TempoFrom.Steps, counted) : new TempoInput(TempoFrom.None, null);
    }

    /// <summary>Whether Beat's beat is fresh now: the player follows a tempo while it is, even with Match your steps off.</summary>
    public static bool Leads(HeldCue? cue, TimeSpan now) => Choose(false, cue, now, null).From == TempoFrom.Beat;
}

/// <summary>
/// What the receiver heard, counted apart for each outcome, said at the first, the tenth, the hundredth … (P14 D4): Beat tells
/// every few seconds, so a line a telling would fill the log. Not thread-safe; the receiver runs on the main thread.
/// </summary>
public sealed class CueTally
{
    private readonly Dictionary<ContractRefusal, int> heard = [];

    /// <summary>Counts one; the count to say now, or 0 when this one isn't said.</summary>
    public int Heard(ContractRefusal refusal)
    {
        var count = heard.GetValueOrDefault(refusal) + 1;
        heard[refusal] = count;
        return Said(count) ? count : 0;
    }

    private static bool Said(int count)
    {
        while (count % 10 == 0)
        {
            count /= 10;
        }
        return count == 1;
    }
}
