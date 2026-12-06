using Watch.Domain.Updates;

namespace Watch.Domain.Beat;

/// <summary>One beat a minute, as Beat told Wave.</summary>
public sealed record BeatTempoCue(int Beat);

/// <summary>What became of one telling, as the sender judged before it sent.</summary>
public enum TempoSendOutcome
{
    Sent,

    /// <summary>Wave isn't installed on this watch.</summary>
    WaveAbsent,

    /// <summary>Beat doesn't hold the contract's permission (installed before Wave declared it, or signed apart).</summary>
    NotPermitted,

    /// <summary>The platform refused the broadcast.</summary>
    Failed,
}

/// <summary>
/// The <c>beat/tempo</c> contract (P14 D4, PC3): Beat tells Wave, on the same watch, the beat a minute through an explicit
/// broadcast under a signature permission, with two integer extras, <c>v</c> and <c>beat</c>, and nothing else. A receiver refuses
/// a newer <c>v</c> before it reads anything, and a beat that isn't one. The sender checks before it sends.
/// </summary>
public static class TempoCue
{
    public const int Version = 1;

    /// <summary>What the receiver reads when the beat extra is missing.</summary>
    public const int Missing = -1;

    /// <summary>The fastest beat read: the contract's cadence ceiling.</summary>
    public const int Highest = BeatLimits.Cadence;

    /// <param name="version">The <c>v</c> extra, 0 when missing (read as 1, as the suite's contracts read a broadcast with none).</param>
    public static ContractRead<BeatTempoCue> Read(int version, int beat)
    {
        var v = version <= 0 ? 1 : version;
        if (v > Version)
        {
            return ContractRead<BeatTempoCue>.Refused(ContractRefusal.Newer, v);
        }
        return beat is < 0 or > Highest
            ? ContractRead<BeatTempoCue>.Refused(ContractRefusal.Unreadable, v)
            : ContractRead<BeatTempoCue>.Read(new BeatTempoCue(beat), v);
    }

    /// <summary>Whether to send: Wave there, then the permission held.</summary>
    public static TempoSendOutcome Before(bool waveInstalled, bool holdsPermission) =>
        !waveInstalled ? TempoSendOutcome.WaveAbsent : !holdsPermission ? TempoSendOutcome.NotPermitted : TempoSendOutcome.Sent;
}
