using Watch.Domain.Design;
using Watch.Domain.Face;

namespace Watch.Tests.Face;

/// <summary>
/// WD §4.1, §10 (Phase 2, release 1, the owner's approved mock-up): the minute goes round the painter's wheel once
/// an hour, red, orange, yellow, green, blue and purple at :00, :10 … :50, easing between them in OKLCH; each colour
/// is true, so its lightness moves with it.
/// </summary>
public class FaceColourTests
{
    private static readonly Func<double, Oklch>[] Tones =
    [
        FaceColour.Glass, FaceColour.Rim, FaceColour.Ring, FaceColour.Date, FaceColour.AlwaysOn, FaceColour.AlwaysOnRing,
    ];

    /// <summary>The approved stops as the mock-up drew them, packed RGB.</summary>
    private static readonly int[] Stops = [0xFF2B1C, 0xFF8A00, 0xFFE500, 0x1FC24A, 0x2A63FF, 0x9B3CFF];

    private static double At(int hour, int minute) => HourShape.For(new TimeOnly(hour, minute)).Hue;

    [Fact]
    public void EveryTenMinutesIsAStop()
    {
        for (var stop = 0; stop < Stops.Length; stop++)
        {
            var argb = Srgb.Argb(FaceColour.Glass(At(9, stop * 10)));
            Assert.Equal(Stops[stop], argb & 0xFFFFFF);
        }
    }

    [Fact]
    public void TheWheelRunsRedYellowBlueWithTheirComplementsBetween()
    {
        Assert.Equal(6, WatchTokens.Face.Wheel.Count);
        var red = Srgb.Argb(FaceColour.Glass(At(9, 0)));
        var yellow = Srgb.Argb(FaceColour.Glass(At(9, 20)));
        var blue = Srgb.Argb(FaceColour.Glass(At(9, 40)));

        Assert.True(Channel(red, 16) > 2 * Channel(red, 8) && Channel(red, 16) > 2 * Channel(red, 0), "Red at the top of the hour.");
        Assert.True(Channel(yellow, 16) > 200 && Channel(yellow, 8) > 200 && Channel(yellow, 0) < 60, "Yellow reads as yellow at :20.");
        Assert.True(Channel(blue, 0) > 2 * Channel(blue, 16), "Blue at :40.");
    }

    [Fact]
    public void HalfwayIsEasedHalfway()
    {
        var orange = FaceColour.Glass(At(9, 10));
        var yellow = FaceColour.Glass(At(9, 20));
        var between = FaceColour.Glass(At(9, 15));

        Assert.Equal((orange.L + yellow.L) / 2, between.L, 6);
        Assert.Equal((orange.C + yellow.C) / 2, between.C, 6);
    }

    [Fact]
    public void TheEaseLeavesAStopSlowly()
    {
        var red = FaceColour.Glass(At(9, 0));
        var orange = FaceColour.Glass(At(9, 10));
        var early = FaceColour.Glass(HourShape.For(new TimeOnly(9, 1)).Hue);

        // Cosine easing: a tenth of the way through the segment is under a tenth of the change.
        Assert.True(Math.Abs(early.H - red.H) < 0.1 * Math.Abs(orange.H - red.H));
    }

    [Fact]
    public void PurpleTurnsBackToRedTheShortWay()
    {
        var late = FaceColour.Glass(HourShape.For(new TimeOnly(9, 55)).Hue);

        Assert.True(late.H > WatchTokens.Face.Wheel[5].H || late.H < WatchTokens.Face.Wheel[0].H,
            "From purple to red the hue passes through magenta, not back through green.");
    }

    [Fact]
    public void TheColoursAreTrueSoLightnessMoves()
    {
        Assert.True(FaceColour.Glass(At(9, 20)).L - FaceColour.Glass(At(9, 40)).L > 0.3, "Yellow is far lighter than blue.");
    }

    [Fact]
    public void TheRimIsTheColourMixedWithWhite()
    {
        foreach (var minute in new[] { 0, 7, 20, 33, 50 })
        {
            var glass = FaceColour.Glass(At(9, minute));
            var rim = FaceColour.Rim(At(9, minute));

            Assert.Equal(glass.L + (1 - glass.L) * WatchTokens.Face.RimWhiteShare, rim.L, 9);
            Assert.Equal(glass.C * (1 - WatchTokens.Face.RimWhiteShare), rim.C, 9);
            Assert.Equal(glass.H, rim.H, 9);
            Assert.True(rim.L > glass.L);
        }
    }

    [Fact]
    public void TheRingIsTheRimDrawnQuieter()
    {
        Assert.Equal(FaceColour.Rim(At(9, 25)), FaceColour.Ring(At(9, 25)));
        Assert.InRange(WatchTokens.Face.RingAlpha, 0.5, 0.9);
    }

    [Fact]
    public void TheDateIsTheColourMostlyGrey()
    {
        var glass = FaceColour.Glass(At(9, 33));
        var date = FaceColour.Date(At(9, 33));

        Assert.True(date.C < glass.C / 3, "The date is the shape's colour at low saturation.");
        Assert.Equal(glass.H, date.H, 9);
        Assert.True(date.L < FaceColour.Rim(At(9, 33)).L);
    }

    [Fact]
    public void HueStaysOnTheWheel()
    {
        Assert.All(Tones, tone => Assert.InRange(tone(359.9).H, 0, 360));
        Assert.All(Tones, tone => Assert.InRange(tone(0).H, 0, 360));
    }

    [Fact]
    public void AlwaysOnIsAThird()
    {
        foreach (var minute in new[] { 0, 20, 40 })
        {
            Assert.Equal(FaceColour.Rim(At(9, minute)).L / 3, FaceColour.AlwaysOn(At(9, minute)).L, 6);
            Assert.Equal(FaceColour.Ring(At(9, minute)).L / 3, FaceColour.AlwaysOnRing(At(9, minute)).L, 6);
        }
    }

    [Fact]
    public void GlassLightsHighAndShadesLow()
    {
        Assert.Equal(1, WatchTokens.Face.Highlight.L);
        Assert.Equal(0, WatchTokens.Face.Shade.L);
        Assert.InRange(WatchTokens.Face.HighlightAlpha, 0.2, 0.8);
        Assert.InRange(WatchTokens.Face.ShadeAlpha, 0.2, 0.8);
    }

    [Fact]
    public void GroundIsBlack()
    {
        Assert.Equal(unchecked((int)0xFF000000), Srgb.Argb(WatchTokens.Ground));
    }

    private static int Channel(int argb, int shift) => (argb >> shift) & 0xFF;
}
