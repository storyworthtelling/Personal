using Watch.Domain.Touch;

namespace Watch.Tests.Touch;

/// <summary>
/// Whether the watch is on a wrist (Phase 2, release 1: the watch buzzes only while it's worn), as the platform's off-body
/// sensor says it: one for on a body, zero for off, and nothing at all when the sensor is missing or didn't answer in time.
/// </summary>
public class WristTests
{
    [Fact]
    public void OneIsWorn() => Assert.Equal(Wrist.Worn, WristReading.From(1f));

    [Fact]
    public void ZeroIsOff() => Assert.Equal(Wrist.Off, WristReading.From(0f));

    [Fact]
    public void NoAnswerIsUnknown() => Assert.Equal(Wrist.Unknown, WristReading.From(null));

    [Fact]
    public void AnythingElseIsUnknown()
    {
        // The sensor reports exactly one or zero; anything else is a sensor the rule can't read.
        Assert.Equal(Wrist.Unknown, WristReading.From(0.5f));
        Assert.Equal(Wrist.Unknown, WristReading.From(float.NaN));
    }

    [Fact]
    public void OnlyOffKeepsTheWristStill()
    {
        // An unknown wrist buzzes: a text felt on a watch lying on a desk is a smaller loss than one missed on a wrist.
        Assert.False(WristReading.Stills(Wrist.Worn));
        Assert.False(WristReading.Stills(Wrist.Unknown));
        Assert.True(WristReading.Stills(Wrist.Off));
    }
}
