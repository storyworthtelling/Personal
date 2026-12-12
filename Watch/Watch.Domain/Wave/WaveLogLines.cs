using Storyworthtelling.Time;
using Watch.Domain.Beat;
using Watch.Domain.Updates;
using Watch.Domain.Wave.Logs;
using Watch.Domain.Wave.Sources;

namespace Watch.Domain.Wave;

/// <summary>Which end of Wave's contracts reads a message.</summary>
public enum WaveEnd
{
    Score,
    Wave,
}

/// <summary>What one end did with a message, or what went missing.</summary>
public enum WaveOutcome
{
    /// <summary>A page of the library, a queue, a position, the settings or a picture were answered.</summary>
    Answered,

    /// <summary>The id or the page named nothing the phone has.</summary>
    Unknown,

    /// <summary>A queue or a position heard and merged with the one held.</summary>
    Merged,

    /// <summary>A control carried out.</summary>
    Done,

    /// <summary>Things heard, kept for the taste profile.</summary>
    Kept,

    /// <summary>A message that waited past its turn behind the one before it: dropped, and the other side asks again.</summary>
    Busy,

    /// <summary>An answer the other side did not take: dropped and counted, never queued or tried again.</summary>
    Unreached,

    /// <summary>The wrist found no phone carrying Score within reach.</summary>
    NoPhone,

    /// <summary>The wrist asked and the phone did not answer within its wait.</summary>
    NoAnswer,

    /// <summary>A picture the phone has, but could not fetch or shrink to fit one message.</summary>
    Unfetched,
}

/// <summary>
/// Wave's log lines, for both ends: the contract and the outcome, a version, a count, an exception's type name, and never
/// anything from a message (the suite's contract rule, plan §2.5, §5): no title, no name, no id. Every method takes a Wave
/// path, checked against <see cref="WatchIdentity.WavePaths"/>, the sources path and the log relay's, so a payload cannot be passed in its place, and a failure
/// is written by its type alone, never its message.
/// </summary>
public static class WaveLogLines
{
    /// <summary>The contract's name for a path: <c>/wave/queue</c> is <c>wave/queue</c>.</summary>
    public static string Contract(string path) =>
        WatchIdentity.WavePaths.Contains(path, StringComparer.Ordinal)
        || string.Equals(path, WatchIdentity.WaveSourcePath, StringComparison.Ordinal)
        || string.Equals(path, WatchIdentity.WaveLogPath, StringComparison.Ordinal)
            ? path[1..]
            : throw new ArgumentException("Not one of Wave's paths.", nameof(path));

    /// <summary>
    /// Whether a line about a send on this path goes into the ring relayed to Score (the release C fix round, finding 1): every
    /// path's but the relay's own, so a line about sending the ring never rides in the ring and the relay cannot feed itself.
    /// </summary>
    public static bool HeldForScore(string path) => !string.Equals(Contract(path), WatchIdentity.WaveLogPath[1..], StringComparison.Ordinal);

    public static string Receipt(string path, ContractRead<WaveMessage> read, WaveEnd reader)
    {
        var contract = Contract(path);
        return read.Refusal switch
        {
            ContractRefusal.None => $"CONTRACT {contract}: received v{read.Version}",
            ContractRefusal.Newer => $"CONTRACT {contract}: refused v{read.Version}, newer than {reader} reads",
            _ => $"CONTRACT {contract}: refused, unreadable",
        };
    }

    /// <summary>The sources contract's receipt (P14 C2): the same line, never what it carried.</summary>
    public static string Receipt(string path, ContractRead<SourceMessage> read, WaveEnd reader)
    {
        var contract = Contract(path);
        return read.Refusal switch
        {
            ContractRefusal.None => $"CONTRACT {contract}: received v{read.Version}",
            ContractRefusal.Newer => $"CONTRACT {contract}: refused v{read.Version}, newer than {reader} reads",
            _ => $"CONTRACT {contract}: refused, unreadable",
        };
    }

    public static string Sent(string path)
    {
        var contract = Contract(path);
        var version = path switch
        {
            WatchIdentity.WaveSourcePath => SourceCodec.Version,
            WatchIdentity.WaveLogPath => WristLogCodec.Version,
            _ => WaveCodec.Version,
        };
        return $"CONTRACT {contract}: sent v{version}";
    }

    /// <param name="failure">What stopped the send: only its type's name is written, never its message, which can hold
    /// anything a call was given.</param>
    public static string NotSent(string path, Exception failure)
    {
        var contract = Contract(path);
        var typeName = failure.GetType().Name;
        return $"CONTRACT {contract}: not sent, {typeName}";
    }

    /// <summary><c>beat/tempo</c>, Beat's beat heard (P14 D4): the contract, the version and a count, never the beat.</summary>
    public static string BeatTempo(ContractRead<BeatTempoCue> read, int count = 0)
    {
        var contract = WatchIdentity.BeatTempoContract;
        return (read.Refusal, count > 1) switch
        {
            (ContractRefusal.None, false) => $"CONTRACT {contract}: received v{read.Version}",
            (ContractRefusal.None, true) => $"CONTRACT {contract}: received v{read.Version} {count}",
            (ContractRefusal.Newer, false) => $"CONTRACT {contract}: refused v{read.Version}, newer than Wave reads",
            (ContractRefusal.Newer, true) => $"CONTRACT {contract}: refused v{read.Version}, newer than Wave reads {count}",
            (_, false) => $"CONTRACT {contract}: refused, unreadable",
            (_, true) => $"CONTRACT {contract}: refused, unreadable {count}",
        };
    }

    /// <summary>Where cadence tempo hears the beat from, said as it changes (P14 D4).</summary>
    public static string TempoFollows(TempoFrom from) => $"TEMPO follows {from}";

    /// <summary>A run with the phone away went on past items it couldn't play (Phase 2, release 1): their count, never which.</summary>
    public static string SteppedOver(int count = 0) => $"WAVE phone away: stepped over {Quantities.Count(count, "item")} it couldn’t play";

    public static string Outcome(string path, WaveOutcome outcome, int count = 0)
    {
        var contract = Contract(path);
        return count > 0 ? $"WAVE {contract}: {outcome} {count}" : $"WAVE {contract}: {outcome}";
    }
}
