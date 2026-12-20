using Watch.Domain.Updates;
using Watch.Domain.Wave.Logs;

namespace Watch.Domain.Dash.Logs;

/// <summary>
/// Dash's log relay on its own path (Release 2, as Beat's): the same batch shape and checks as Wave's
/// (<see cref="WristLogCodec"/>), read only on <see cref="WatchIdentity.DashLogPath"/> and named by an id the wrist chose
/// (<see cref="DashIds.IsAct"/>).
/// </summary>
public static class DashLogCodec
{
    public static byte[] Encode(WristLogBatch batch) => WristLogCodec.Encode(batch);

    /// <summary>The batch that arrived on <paramref name="path"/>, or why it was refused.</summary>
    public static ContractRead<WristLogBatch> Decode(string? path, byte[]? bytes) =>
        WristLogCodec.DecodeOn(WatchIdentity.DashLogPath, DashIds.IsAct, path, bytes);
}
