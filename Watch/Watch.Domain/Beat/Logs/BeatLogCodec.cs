using Watch.Domain.Updates;
using Watch.Domain.Wave.Logs;

namespace Watch.Domain.Beat.Logs;

/// <summary>
/// Beat's log relay to Constitution (release D fix round, part 2): Wave's wire (<see cref="WristLogCodec"/>), read only on
/// <see cref="WatchIdentity.BeatLogPath"/> and named by an id the wrist chose (<see cref="BeatIds.IsAct"/>), and as strict: a newer
/// <c>v</c> first, then any missing, extra or malformed field refuses the whole batch. The path is kept apart from the Beat paths,
/// which carry the plan and the Body record; nothing on it is a reading (Constitution's intake checks every line again).
/// </summary>
public static class BeatLogCodec
{
    public static byte[] Encode(WristLogBatch batch) => WristLogCodec.Encode(batch);

    /// <summary>The batch that arrived on <paramref name="path"/>, or why it was refused.</summary>
    public static ContractRead<WristLogBatch> Decode(string? path, byte[]? bytes) =>
        WristLogCodec.DecodeOn(WatchIdentity.BeatLogPath, BeatIds.IsAct, path, bytes);
}
