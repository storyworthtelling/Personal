namespace Watch.Domain.Touch;

/// <summary>Whether the watch is on a wrist, as its off-body sensor says it, or not known.</summary>
public enum Wrist
{
    Unknown,
    Worn,
    Off,
}

/// <summary>
/// The off-body sensor's reading (Phase 2, release 1: the watch buzzes only while it's worn). The platform's low-latency
/// off-body sensor reports one for on a body and zero for off; a missing sensor, or one that didn't answer in time, is
/// unknown, and an unknown wrist still buzzes, since a text felt on a watch lying on a desk is a smaller loss than one
/// missed on a wrist.
/// </summary>
public static class WristReading
{
    public static Wrist From(float? value) => value switch
    {
        1f => Wrist.Worn,
        0f => Wrist.Off,
        _ => Wrist.Unknown,
    };

    /// <summary>Whether the wrist's state keeps a buzz still: only a watch the sensor says is off.</summary>
    public static bool Stills(Wrist wrist) => wrist == Wrist.Off;
}
