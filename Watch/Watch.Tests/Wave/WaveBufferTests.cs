using Watch.Domain.Wave;

namespace Watch.Tests.Wave;

/// <summary>
/// The look-ahead (A17: everything streams, nothing downloads; P14 C3): a minute past the playhead and no more than eight
/// mebibytes, in the player's memory, so as an item nears its end the next one's first minute is already fetched, and never
/// more of it. Chosen, not measured.
/// </summary>
public class WaveBufferTests
{
    [Fact]
    public void TheBudgetIsTheChosenOne()
    {
        Assert.Equal(TimeSpan.FromMinutes(1), WaveBuffer.Ahead);
        Assert.Equal(TimeSpan.FromSeconds(15), WaveBuffer.Least);
        Assert.Equal(TimeSpan.FromMilliseconds(2500), WaveBuffer.ToStart);
        Assert.Equal(TimeSpan.FromSeconds(5), WaveBuffer.ToResume);
        Assert.Equal(8 * 1024 * 1024, WaveBuffer.Bytes);
        Assert.Equal(1000, WaveBuffer.DensestKilobits);
    }

    [Fact]
    public void AMinuteOfTheDensestAudioFits()
    {
        var minute = WaveBuffer.Ahead.TotalSeconds * WaveBuffer.DensestKilobits * 1000 / 8;
        Assert.True(minute <= WaveBuffer.Bytes, $"A minute at {WaveBuffer.DensestKilobits} kb/s is {minute:N0} bytes.");
    }

    [Fact]
    public void TheBudgetIsSmallForAWatch()
    {
        Assert.True(WaveBuffer.Bytes <= 16 * 1024 * 1024);
    }

    [Fact]
    public void TheThresholdsAreInOrder()
    {
        Assert.True(WaveBuffer.ToStart <= WaveBuffer.ToResume);
        Assert.True(WaveBuffer.ToResume <= WaveBuffer.Least);
        Assert.True(WaveBuffer.Least < WaveBuffer.Ahead);
    }
}
