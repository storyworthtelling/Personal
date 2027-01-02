using Storyworthtelling.Things;
using Storyworthtelling.Time;

namespace Binding.Domain.Things;

/// <summary>One note on Find my things: a maker, and what of theirs was heard.</summary>
public sealed record FoundMaker(ThingKind Kind, string Name, string Line, bool Ready);

/// <summary>What Find my things says while it looks and once it has (the approved screen 3).</summary>
public static class FindWords
{
    public static string Header(int found, bool looking) => (found, looking) switch
    {
        (0, true) => "Looking over your Wi-Fi",
        (0, false) => "Nothing found. Is this phone on your house’s Wi-Fi?",
        (_, true) => $"{Quantities.Number(found)} found so far, still looking",
        _ => $"{Quantities.Number(found)} found",
    };

    public static IReadOnlyList<FoundMaker> Makers(IReadOnlyList<FoundThing> found)
    {
        var makers = new List<FoundMaker>();
        var wiz = found.Where(one => one.Road == ThingRoad.Wiz).ToList();
        if (wiz.Count > 0)
        {
            makers.Add(new FoundMaker(ThingKind.Light, "WiZ", $"{Kinds(wiz)}, on your Wi-Fi", true));
        }

        var tuya = found.Count(one => one.Road == ThingRoad.Tuya);
        if (tuya > 0)
        {
            makers.Add(new FoundMaker(ThingKind.Plug, "Smart Life",
                $"{Quantities.Count(tuya, "thing")} on your Wi-Fi. Binding can’t sign in to Smart Life yet, so it can’t work them.", false));
        }

        return makers;
    }

    private static string Kinds(IReadOnlyList<FoundThing> found) => string.Join(" and ", found
        .GroupBy(one => one.Kind).OrderByDescending(kind => kind.Count())
        .Select(kind => Quantities.Count(kind.Count(), ThingWords.Kind(kind.Key).ToLowerInvariant())));
}
