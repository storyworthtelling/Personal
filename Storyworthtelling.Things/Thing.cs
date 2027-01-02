namespace Storyworthtelling.Things;

/// <summary>What a thing is, which decides its post-it, its drawing and what it can be asked.</summary>
public enum ThingKind
{
    Other,
    Light,
    Plug,
    Switch,
    Speaker,
    Display,
    Television,
    Thermostat,
    SmokeAlarm,
    Doorbell,
    Washer,
    Dryer,
    Oven,
    Bed,
}

/// <summary>How a thing is reached. The words in a log line; never a name, a room or an address.</summary>
public enum ThingRoad
{
    Wiz,
    Tuya,
    Cast,
}

/// <summary>Something that announced itself on the Wi-Fi. <paramref name="Id"/> is the thing's own and outlives its address.
/// <paramref name="Name"/> is what its maker's app calls it, when the account has said.</summary>
public sealed record FoundThing(string Id, ThingRoad Road, ThingKind Kind, string Host, string Model = "", string Version = "", string Name = "")
{
    /// <summary>The kind and the road alone, so a thing that reaches a log says nothing about the house.</summary>
    public override string ToString() => $"{Kind} over {Road}";
}

/// <summary>A color of light as its three parts, 0 to 255.</summary>
public readonly record struct LightColor(byte Red, byte Green, byte Blue);

/// <summary>What a light or a plug says it is doing. What it can't do, or didn't say, is null.</summary>
public sealed record ThingState(bool On, int? Brightness = null, int? Kelvin = null, LightColor? Color = null);

/// <summary>What is asked of a light or a plug. Only what is set is sent.</summary>
public sealed record ThingChange(bool? On = null, int? Brightness = null, int? Kelvin = null, LightColor? Color = null);

public enum ThingOutcome
{
    /// <summary>It answered, and did it if it was asked to.</summary>
    Answered,

    /// <summary>Nothing came back in the time there was.</summary>
    Silent,

    /// <summary>It answered that it won't: a wrong or missing key, most often.</summary>
    Refused,
}

/// <summary>What became of asking a thing once, and how long it took, which is what the Things list is judged on.</summary>
public sealed record ThingAnswer(ThingOutcome Outcome, TimeSpan Took, ThingState? State = null)
{
    public bool Answered => Outcome == ThingOutcome.Answered;
}

/// <summary>A light, plug or switch that can be asked and told over the Wi-Fi.</summary>
public interface IThing
{
    Task<ThingAnswer> ReadAsync(CancellationToken cancel);

    Task<ThingAnswer> SetAsync(ThingChange change, CancellationToken cancel);
}
