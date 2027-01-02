using Storyworthtelling.Things;

namespace Binding.Domain.Things;

public enum StepState
{
    Done,
    Now,
    Next,
}

/// <summary>One line of the mending page. <paramref name="Act"/> is what the button says while it is the step to do.</summary>
public sealed record MendStep(StepState State, string Title, string Detail, string? Act = null);

/// <summary>What Binding already did by itself when the page opened.</summary>
public sealed record TriedAlready(bool FoundAtNewAddress);

/// <summary>What the mending page shows (the approved screen 4): the likeliest cause, then one thing to do at a time.</summary>
public sealed record MendPage(string Cause, string Why, IReadOnlyList<MendStep> Steps)
{
    public MendStep? Current => Steps.FirstOrDefault(step => step.State == StepState.Now);
}

/// <summary>
/// Mending one thing. Binding tries first, by itself, and ticks that off; then it asks the person for one thing at a time, in the
/// order that usually works. What the rest of the house answers says where the trouble is.
/// </summary>
public static class Mending
{
    /// <param name="others">How many other things were asked just now.</param>
    /// <param name="answering">How many of them answered.</param>
    /// <param name="passed">How many of the person's own steps they have done or skipped.</param>
    public static MendPage For(ThingEntry entry, int others, int answering, TriedAlready? tried, int passed)
    {
        var refused = entry.Record.Asks.Count > 0 && entry.Record.Asks[^1].Outcome == ThingOutcome.Refused;
        var noWifi = !refused && others > 0 && answering == 0;
        var (cause, why) = Cause(entry.Thing, refused, noWifi, others);
        var steps = new List<MendStep>();
        if (tried is not null && !refused)
        {
            steps.Add(new MendStep(StepState.Done, "Asked it again", "By itself. No answer."));
            steps.Add(new MendStep(StepState.Done, "Looked for it at a new address",
                tried.FoundAtNewAddress ? "By itself. It’s there, and still doesn’t answer." : "By itself. It isn’t on your Wi-Fi."));
        }

        steps.AddRange(Hands(entry.Thing, refused, noWifi).Select((step, index) => step with
        {
            State = index < passed ? StepState.Done : index == passed ? StepState.Now : StepState.Next,
        }));
        return new MendPage(cause, why, steps);
    }

    private static (string Cause, string Why) Cause(HouseThing thing, bool refused, bool noWifi, int others) =>
        refused && thing.Road == ThingRoad.Tuya ? ("Most likely: it was set up again in Smart Life",
            "That gives a thing a new key, and it turns the old one away. Binding asked for the new one and didn’t get it.")
        : refused ? ("Most likely: it’s locked to its maker’s app", "It answers, and then turns Binding away.")
        : noWifi ? ("Most likely: this phone isn’t on your house’s Wi-Fi", "Nothing else in the house answers this phone either.")
        : thing.Kind == ThingKind.Television ? ("Most likely: it’s off, or has no power", "Some televisions can’t be heard while they’re off.")
        : ("Most likely: it has no power", others > 0
            ? $"Other things in the house answer, so it isn’t your Wi-Fi or your phone.{(thing.Kind == ThingKind.Light ? " A wall switch is the usual reason." : string.Empty)}"
            : "Nothing was heard from it at all.");

    private static IEnumerable<MendStep> Hands(HouseThing thing, bool refused, bool noWifi)
    {
        if (refused && thing.Road == ThingRoad.Tuya)
        {
            yield return Step("Does Smart Life still work it?", "If not, set it up there again, and Binding will ask for its new key.", "Try again");
            yield break;
        }

        if (refused)
        {
            yield return Step("Let Binding in", "In the WiZ app, open Settings, then Security, and turn on Allow local communication.", "It’s on now");
            yield break;
        }

        if (noWifi)
        {
            yield return Step("Is this phone on your Wi-Fi?", "Join the Wi-Fi your lights are on, and try again.", "Try again");
        }

        if (thing.Kind == ThingKind.Light)
        {
            yield return Step("Is it on at its own switch?", "Turn that switch on. Binding will know as soon as it answers.", "It’s on now");
            yield return Step("Turn it off for ten seconds, then on", "At the wall or the lamp, so the bulb starts afresh.", "I did that");
            yield return Step("Try it in another lamp", "If it answers there, the trouble is the lamp or its switch, not the bulb.", "I did that");
        }
        else
        {
            yield return Step("Is it in an outlet that works?", "Try something else in the same outlet.", "It works");
            yield return Step("Pull it out for ten seconds, then put it back", "So it starts afresh.", "I did that");
        }

        yield return Step("Does its maker’s app reach it?", "If that can’t either, it has lost your Wi-Fi and has to be set up there again.", "Try again");
    }

    private static MendStep Step(string title, string detail, string act) => new(StepState.Next, title, detail, act);
}
