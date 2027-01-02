using Storyworthtelling.Things;

namespace Binding.Domain.Things;

/// <summary>A thing Binding knows: how it was found, and what the household calls it.</summary>
public sealed record HouseThing(string Id, ThingRoad Road, ThingKind Kind, string Host, string Model, string Version, string Name)
{
    /// <summary>Its own number, which outlives its address. Two makers could use one number, so the road is part of it.</summary>
    public string Key => $"{Road}:{Id}";

    /// <summary>Whether it can be turned on and off, which a speaker or a screen can't.</summary>
    public bool Switches => Kind is ThingKind.Light or ThingKind.Plug or ThingKind.Switch;

    /// <summary>The kind and the road alone, so a thing that reaches a log says nothing about the house.</summary>
    public override string ToString() => $"{Kind} over {Road}";
}

/// <summary>A thing, how it has been answering, and when it was last mended.</summary>
public sealed record ThingEntry(HouseThing Thing, ThingRecord Record, IReadOnlyList<DateTimeOffset> Mended)
{
    public ThingHealth Health(DateTimeOffset now) => Record.Health(now);
}
