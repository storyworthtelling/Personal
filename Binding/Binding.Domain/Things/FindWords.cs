using Storyworthtelling.Things;
using Storyworthtelling.Time;

namespace Binding.Domain.Things;

/// <summary>One note on Find my things: a maker, and what of theirs was heard. <paramref name="Act"/> is what is left to do.</summary>
public sealed record FoundMaker(ThingKind Kind, string Name, string Line, string? Act = null);

/// <summary>What Find my things says while it looks and once it has (the approved screen 3).</summary>
public static class FindWords
{
    public const string SignIn = "Sign in";

    public static string Header(int found, bool looking) => (found, looking) switch
    {
        (0, true) => "Looking over your Wi-Fi",
        (0, false) => "Nothing found. Is this phone on your house’s Wi-Fi?",
        (_, true) => $"{Quantities.Number(found)} found so far, still looking",
        _ => $"{Quantities.Number(found)} found",
    };

    /// <param name="signedIn">Whether Binding has Smart Life's codes, on this phone or from the vault.</param>
    public static IReadOnlyList<FoundMaker> Makers(IReadOnlyList<FoundThing> found, bool signedIn)
    {
        var makers = new List<FoundMaker>();
        var wiz = found.Where(one => one.Road == ThingRoad.Wiz).ToList();
        if (wiz.Count > 0)
        {
            makers.Add(new FoundMaker(ThingKind.Light, "WiZ", $"{Kinds(wiz)}, on your Wi-Fi"));
        }

        // Only its key says what a Smart Life thing is, so one that is still an Other has no key yet.
        var (ready, locked) = (found.Where(Keyed).ToList(), found.Count(one => one.Road == ThingRoad.Tuya && !Keyed(one)));
        if (!signedIn)
        {
            makers.Add(new FoundMaker(ThingKind.Plug, "Smart Life",
                locked > 0 ? $"{Quantities.Count(locked, "thing")} on your Wi-Fi. Sign in once, then direct." : "Sign in once, then direct", SignIn));
        }
        else if (ready.Count + locked > 0)
        {
            makers.Add(new FoundMaker(ThingKind.Plug, "Smart Life", string.Join(" ", new[]
            {
                ready.Count > 0 ? $"{Kinds(ready)}, on your Wi-Fi." : string.Empty,
                locked > 0 ? $"Smart Life gave no key for {Quantities.Number(locked)} more." : string.Empty,
            }.Where(part => part.Length > 0))));
        }

        var speakers = found.Where(one => one.Road == ThingRoad.Cast).ToList();
        if (speakers.Count > 0)
        {
            makers.Add(new FoundMaker(ThingKind.Speaker, "Google speakers", $"{Kinds(speakers)}, on your Wi-Fi"));
        }

        return makers;
    }

    private static bool Keyed(FoundThing one) => one.Road == ThingRoad.Tuya && one.Kind != ThingKind.Other;

    private static string Kinds(IReadOnlyList<FoundThing> found)
    {
        var kinds = found.GroupBy(one => one.Kind).OrderByDescending(kind => kind.Count())
            .Select(kind => Quantities.Count(kind.Count(), ThingWords.Kind(kind.Key).ToLowerInvariant())).ToList();
        return kinds.Count > 1 ? $"{string.Join(", ", kinds.SkipLast(1))} and {kinds[^1]}" : kinds[0];
    }
}
