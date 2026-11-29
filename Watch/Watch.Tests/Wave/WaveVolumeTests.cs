using Watch.Domain.Kit;
using Watch.Domain.Wave;

namespace Watch.Tests.Wave;

/// <summary>
/// The crown is the volume (A19) and the wave's height is the volume (A72): a level from 0 to 100, the wire's, drawn through the
/// kit's heights, one crown detent one height step, and turned into the watch's own music stream's steps and back.
/// </summary>
public class WaveVolumeTests
{
    [Theory]
    [InlineData(0)]
    [InlineData(50)]
    [InlineData(100)]
    public void TheHeightIsTheKits(int level)
    {
        Assert.Equal(WaveGeometry.AmplitudeFor(level / 100.0), WaveVolume.AmplitudeFor(level), 9);
    }

    [Fact]
    public void ALevelIsHeldBetweenTheEnds()
    {
        Assert.Equal(WaveGeometry.Quietest, WaveVolume.AmplitudeFor(-20), 9);
        Assert.Equal(WaveGeometry.Loudest, WaveVolume.AmplitudeFor(140), 9);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(37)]
    [InlineData(50)]
    [InlineData(81)]
    [InlineData(100)]
    public void AHeightReadsBackAsItsLevel(int level)
    {
        Assert.Equal(level, WaveVolume.LevelFor(WaveVolume.AmplitudeFor(level)));
    }

    [Fact]
    public void TheMockupsHeightIsTheMiddle()
    {
        // mock: Now playing draws the wave at 0.2 of the radius.
        Assert.Equal(50, WaveVolume.Middle);
        Assert.Equal(0.2, WaveVolume.AmplitudeFor(WaveVolume.Middle), 9);
    }

    [Fact]
    public void ADetentIsOneHeightStep()
    {
        var louder = WaveVolume.Nudge(50, 1);
        var quieter = WaveVolume.Nudge(50, -1);

        Assert.Equal(WaveVolume.AmplitudeFor(50) + WaveGeometry.Step, WaveVolume.AmplitudeFor(louder), 2);
        Assert.Equal(WaveVolume.AmplitudeFor(50) - WaveGeometry.Step, WaveVolume.AmplitudeFor(quieter), 2);
        Assert.True(louder > 50 && quieter < 50);
    }

    [Fact]
    public void TheCrownStopsAtTheEnds()
    {
        Assert.Equal(100, WaveVolume.Nudge(98, 5));
        Assert.Equal(0, WaveVolume.Nudge(3, -5));
        Assert.Equal(100, WaveVolume.Nudge(100, 1));
    }

    [Fact]
    public void EveryDetentMovesTheLevel()
    {
        // From the quietest to the loudest, a step at a time, the level always moves until it arrives.
        var level = 0;
        var steps = 0;
        while (level < 100)
        {
            var next = WaveVolume.Nudge(level, 1);
            Assert.True(next > level, $"A detent at {level} moved nothing.");
            level = next;
            steps++;
        }
        Assert.InRange(steps, 10, 20);
    }

    [Theory]
    [InlineData(0, 15, 0)]
    [InlineData(100, 15, 15)]
    [InlineData(50, 15, 8)]
    [InlineData(50, 25, 13)]
    [InlineData(140, 15, 15)]
    public void ALevelIsAStreamStep(int level, int max, int index)
    {
        Assert.Equal(index, WaveVolume.IndexFor(level, max));
    }

    [Theory]
    [InlineData(0, 15, 0)]
    [InlineData(15, 15, 100)]
    [InlineData(7, 15, 47)]
    [InlineData(3, 0, 0)]
    public void AStreamStepIsALevel(int index, int max, int level)
    {
        Assert.Equal(level, WaveVolume.LevelOf(index, max));
    }

    [Fact]
    public void AStepReadsBackAsItself()
    {
        for (var index = 0; index <= 25; index++)
        {
            Assert.Equal(index, WaveVolume.IndexFor(WaveVolume.LevelOf(index, 25), 25));
        }
    }
}
