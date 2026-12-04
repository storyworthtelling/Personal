using Watch.Domain.Wave;

namespace Watch.Tests.Wave;

/// <summary>A move to a new track fades over five to six seconds (A21, A84): down to nothing, the new track, and up again.</summary>
public class TempoFadeTests
{
    [Fact]
    public void ItTakesFiveToSixSeconds()
    {
        Assert.InRange(TempoFade.Length, TimeSpan.FromSeconds(5), TimeSpan.FromSeconds(6));
        Assert.Equal(TempoFade.Length / 2, TempoFade.Half);
    }

    [Fact]
    public void ItFallsThenRises()
    {
        Assert.Equal(1, TempoFade.Volume(TimeSpan.Zero), 6);
        Assert.Equal(0, TempoFade.Volume(TempoFade.Half), 6);
        Assert.Equal(1, TempoFade.Volume(TempoFade.Length), 6);
        Assert.Equal(1, TempoFade.Volume(TempoFade.Length + TimeSpan.FromSeconds(3)), 6);

        var falling = Enumerable.Range(0, 11).Select(i => TempoFade.Volume(TempoFade.Half * (i / 10.0))).ToList();
        var rising = Enumerable.Range(0, 11).Select(i => TempoFade.Volume(TempoFade.Half + TempoFade.Half * (i / 10.0))).ToList();
        Assert.Equal(falling.OrderByDescending(volume => volume), falling);
        Assert.Equal(rising.OrderBy(volume => volume), rising);
        Assert.All(falling.Concat(rising), volume => Assert.InRange(volume, 0, 1));
    }

    [Fact]
    public void TheNewTrackComesAtTheQuietest()
    {
        Assert.False(TempoFade.Switched(TempoFade.Half - TimeSpan.FromMilliseconds(1)));
        Assert.True(TempoFade.Switched(TempoFade.Half));
        Assert.False(TempoFade.Done(TempoFade.Length - TimeSpan.FromMilliseconds(1)));
        Assert.True(TempoFade.Done(TempoFade.Length));
    }
}
