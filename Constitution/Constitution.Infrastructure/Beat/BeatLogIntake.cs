using System.Globalization;
using System.Text.RegularExpressions;
using Watch.Domain;
using Watch.Domain.Beat.Logs;
using Watch.Domain.Updates;
using Watch.Domain.Wave.Logs;

namespace Constitution.Infrastructure.Beat;

/// <summary>
/// What Constitution kept of a batch of Beat's log: the lines to write, how many it dropped here, how many the wrist said it
/// dropped, and why the whole batch was refused (or <see cref="ContractRefusal.None"/>).
/// </summary>
public sealed record BeatLogTaken(IReadOnlyList<WristLine> Lines, int Refused, int DroppedOnWrist, ContractRefusal Refusal);

/// <summary>
/// Constitution's end of Beat's log relay (P14 release D fix round, part 2), on Score's pattern for Wave. A batch is read on
/// <see cref="WatchIdentity.BeatLogPath"/> as strictly as every Beat contract, capped at <see cref="MostLines"/>, and every line
/// checked again here, whatever the wrist promised: a line shaped like an address, a host, a token or an id is dropped as Score
/// drops it (<see cref="WristLogShapes.CarriesPayload"/>), and so is any line that could carry a Body reading
/// (<see cref="CarriesBody"/>). What is kept is written into Constitution's own log under <c>LogSources.Beat</c>, so it rides the
/// outbox to the weekly loop. The cost, accepted: a line counting ten or more of anything is dropped too, and only counted.
/// </summary>
public static partial class BeatLogIntake
{
    /// <summary>The most lines one batch may add to Constitution's log.</summary>
    public const int MostLines = WristLogLimits.BatchLines;

    public static BeatLogTaken Take(byte[]? bytes)
    {
        var read = BeatLogCodec.Decode(WatchIdentity.BeatLogPath, bytes);
        if (read.Message is not { } batch)
        {
            return new BeatLogTaken([], 0, 0, read.Refusal);
        }
        var kept = new List<WristLine>();
        var refused = 0;
        foreach (var line in batch.Lines.Take(MostLines))
        {
            if (WristLogShapes.CarriesPayload(line.Text) || CarriesBody(line.Text))
            {
                refused++;
            }
            else
            {
                kept.Add(line);
            }
        }
        refused += Math.Max(0, batch.Lines.Count - MostLines);
        return new BeatLogTaken(kept, refused, batch.Dropped, ContractRefusal.None);
    }

    /// <summary>
    /// Whether a line could carry a Body reading: a number of two digits or more that isn't a version (<c>v12</c>) or part of a
    /// word, a decimal or a time (<c>5.2</c>, <c>5:41</c>, <c>1,200</c>), or a reading's unit or zone, whatever the number.
    /// </summary>
    public static bool CarriesBody(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        return TwoDigits().IsMatch(text) || Fraction().IsMatch(text) || Unit().IsMatch(text);
    }

    /// <summary>A kept line as Constitution writes it: the wrist's own time, then its words.</summary>
    public static string Line(WristLine line)
    {
        ArgumentNullException.ThrowIfNull(line);
        return "WRIST " + line.At.ToString("yyyy-MM-ddTHH:mm:ss.fffzzz", CultureInfo.InvariantCulture) + " " + line.Text;
    }

    public static string Refused(ContractRefusal refusal) => $"BEAT log lines from the wrist refused: {refusal}";

    public static string Lost(int dropped, int refused) =>
        $"BEAT log lines from the wrist: {dropped} dropped on the wrist, {refused} refused here";

    // Two digits or more, not running on from a word or a version's v.
    [GeneratedRegex(@"(?<![\w])\d{2,}")]
    private static partial Regex TwoDigits();

    // A decimal, a thousands mark or a time.
    [GeneratedRegex(@"\d[.,:]\d")]
    private static partial Regex Fraction();

    // A reading's unit, or a heart-rate zone.
    [GeneratedRegex(@"\b(?:bpm|spm|km|kg|kcal|metres|meters|miles|zone|%)", RegexOptions.IgnoreCase)]
    private static partial Regex Unit();
}
