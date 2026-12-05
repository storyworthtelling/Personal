using Watch.Domain.Beat;

namespace Watch.Tests.Beat;

/// <summary>Where Beat's screens place their lines (mock: Today's workout, A set, Rest, Done), as fractions of the radius from the top.</summary>
public class BeatLayoutTests
{
    [Fact]
    public void TheMockupsPlaces()
    {
        Assert.Equal(0.64, BeatLayout.TodayTitle, 9);
        Assert.Equal(0.84, BeatLayout.TodaySummary, 9);
        Assert.Equal(1.2, BeatLayout.StartCentre, 9);
        Assert.Equal(0.7, BeatLayout.StartWidth, 9);
        Assert.Equal(1.5, BeatLayout.TodayChange, 9);
        Assert.Equal(0.4, BeatLayout.SetName, 9);
        Assert.Equal(0.58, BeatLayout.SetLine, 9);
        Assert.Equal(0.92, BeatLayout.SetBig, 9);
        Assert.Equal(1.16, BeatLayout.SetUnit, 9);
        Assert.Equal(1.48, BeatLayout.SetPrompt, 9);
        Assert.Equal(0.52, BeatLayout.RestHeading, 9);
        Assert.Equal(0.82, BeatLayout.RestClock, 9);
        Assert.Equal(1.14, BeatLayout.RestNext, 9);
        Assert.Equal(0.66, BeatLayout.DoneTitle, 9);
        Assert.Equal(1.18, BeatLayout.DoneLine, 9);
    }

    [Fact]
    public void StopSitsBelowEverythingTheMockupDraws()
    {
        Assert.True(BeatLayout.Stop > BeatLayout.SetPrompt && BeatLayout.Stop > BeatLayout.RestNext + 0.3);
        Assert.True(BeatLayout.Stop < 2 - BeatLayout.GlyphSide);
    }
}
