using Watch.Domain.Updates;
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
/// path, checked against <see cref="WatchIdentity.WavePaths"/> and the sources path, so a payload cannot be passed in its place, and a failure
/// is written by its type alone, never its message.
/// </summary>
public static class WaveLogLines
{
    /// <summary>The contract's name for a path: <c>/wave/queue</c> is <c>wave/queue</c>.</summary>
    public static string Contract(string path) =>
        WatchIdentity.WavePaths.Contains(path, StringComparer.Ordinal) || string.Equals(path, WatchIdentity.WaveSourcePath, StringComparison.Ordinal)
            ? path[1..]
            : throw new ArgumentException("Not one of Wave's paths.", nameof(path));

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
        var version = string.Equals(path, WatchIdentity.WaveSourcePath, StringComparison.Ordinal) ? SourceCodec.Version : WaveCodec.Version;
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

    public static string Outcome(string path, WaveOutcome outcome, int count = 0)
    {
        var contract = Contract(path);
        return count > 0 ? $"WAVE {contract}: {outcome} {count}" : $"WAVE {contract}: {outcome}";
    }
}
