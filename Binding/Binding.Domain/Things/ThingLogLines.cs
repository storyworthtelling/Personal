using System.Globalization;
using Storyworthtelling.Things;

namespace Binding.Domain.Things;

/// <summary>What Binding writes to the log: the kind of thing and how it is reached, never its name, its address or a room.</summary>
public static class ThingLogLines
{
    public static string? Asked(HouseThing thing, ThingAnswer answer) => answer.Outcome switch
    {
        ThingOutcome.Silent => $"MISSED {thing}: no answer in {Seconds(answer.Took)}",
        ThingOutcome.Refused => $"REFUSED {thing}",
        _ when answer.Took > ThingRecord.Quick => $"SLOW {thing}: {Seconds(answer.Took)}",
        _ => null,
    };

    public static string Found(IEnumerable<FoundThing> found) =>
        "FOUND " + (string.Join(", ", found.DistinctBy(one => (one.Road, one.Id)).GroupBy(one => one.Road).OrderBy(road => road.Key)
            .Select(road => $"{road.Count()} over {road.Key}")) is { Length: > 0 } some ? some : "nothing");

    public static string Mend(HouseThing thing, string step, bool answers) => $"MEND {thing}: {step}, {(answers ? "answers" : "no answer")}";

    private static string Seconds(TimeSpan took) => took.TotalSeconds.ToString("0.0", CultureInfo.InvariantCulture) + " s";
}
