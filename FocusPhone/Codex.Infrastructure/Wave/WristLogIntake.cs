using System.Globalization;
using Watch.Domain;
using Watch.Domain.Updates;
using Watch.Domain.Wave.Logs;

namespace Codex.Infrastructure.Wave;

/// <summary>
/// What Score kept of a batch of the wrist's log: the lines to write, how many it dropped here for carrying something
/// payload-shaped, how many the wrist said it dropped, and why the whole batch was refused (or <see cref="ContractRefusal.None"/>).
/// </summary>
public sealed record WristLogTaken(IReadOnlyList<WristLine> Lines, int Refused, int DroppedOnWrist, ContractRefusal Refusal);

/// <summary>
/// Score's end of the wrist's log relay (P14 C4, the owner's request). A batch is read as strictly as every Wave contract (a
/// newer <c>v</c> or any malformed field refuses all of it), capped at <see cref="MostLines"/>, and every line is checked
/// again here, whatever the wrist promised: a line with an address, a host, a bearer word, a Google token's prefix or a run
/// long enough to be a Drive id is dropped and counted, never written. What is kept is written into Score's own log under
/// <c>LogSources.Wave</c>, so it rides Score's outbox to the weekly loop like any other line.
/// </summary>
public static class WristLogIntake
{
    /// <summary>The most lines one batch may add to Score's log.</summary>
    public const int MostLines = WristLogLimits.BatchLines;

    public static WristLogTaken Take(byte[]? bytes) => Take(WristLogCodec.Decode(WatchIdentity.WaveLogPath, bytes));

    /// <summary>A batch already read on its own relay's path (Dash's, Release 2), checked line by line as Wave's is.</summary>
    public static WristLogTaken Take(ContractRead<WristLogBatch> read)
    {
        if (read.Message is not { } batch)
        {
            return new WristLogTaken([], 0, 0, read.Refusal);
        }
        var kept = new List<WristLine>();
        var refused = 0;
        foreach (var line in batch.Lines.Take(MostLines))
        {
            if (CarriesPayload(line.Text))
            {
                refused++;
            }
            else
            {
                kept.Add(line);
            }
        }
        refused += Math.Max(0, batch.Lines.Count - MostLines);
        return new WristLogTaken(kept, refused, batch.Dropped, ContractRefusal.None);
    }

    /// <summary>Whether a line holds anything shaped like an address, a host (a bare one too: lowercase labels ending in a known
    /// top-level domain, or three labels or more; a stack frame's package always runs on into a class, so it isn't one), a token or a Drive id.</summary>
    public static bool CarriesPayload(string text) => WristLogShapes.CarriesPayload(text);

    /// <summary>A kept line as Score writes it: the wrist's own time, then its words.</summary>
    public static string Line(WristLine line) =>
        "WRIST " + line.At.ToString("yyyy-MM-ddTHH:mm:ss.fffzzz", CultureInfo.InvariantCulture) + " " + line.Text;

    /// <summary>The same for another watch app's relay (Dash's, Release 2), named by its log source.</summary>
    public static string RefusedFrom(string source, ContractRefusal refusal) => $"{source.ToUpperInvariant()} log lines from the wrist refused: {refusal}";

    public static string LostFrom(string source, int dropped, int refused) =>
        $"{source.ToUpperInvariant()} log lines from the wrist: {dropped} dropped on the wrist, {refused} refused here";

    public static string Refused(ContractRefusal refusal) => $"WAVE log lines from the wrist refused: {refusal}";

    public static string Lost(int dropped, int refused) =>
        $"WAVE log lines from the wrist: {dropped} dropped on the wrist, {refused} refused here";
}
