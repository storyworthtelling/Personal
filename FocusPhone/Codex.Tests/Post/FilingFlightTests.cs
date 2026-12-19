using Codex.Domain.Design;
using Codex.Domain.Post;
using Xunit;

namespace Codex.Tests.Post;

/// <summary>
/// Filing as a paper airplane, as the owner's approved mock-up draws it: a Filed stamp lands on the bundle, the bundle
/// folds along its creases into a plane, and the plane flies in an arc into the Filed tab. Undo flies it back and
/// unfolds it; Delete lifts the bundle off the page with no plane.
/// </summary>
public class FilingFlightTests
{
    private static readonly FlightPoint Bundle = new(200, 300);
    private static readonly FlightPoint Tab = new(700, 180);

    [Fact]
    public void FilingStampsThenFoldsThenFliesAtTheThreeDurations()
    {
        var steps = FilingFlight.Steps(FlightKind.File);

        Assert.Equal(
            [
                new FlightStep(FlightPhase.Stamp, DesignTokens.Motion.QuickMs),
                new FlightStep(FlightPhase.Fold, DesignTokens.Motion.InkMs),
                new FlightStep(FlightPhase.Fly, DesignTokens.Motion.StandardMs),
            ],
            steps);
    }

    [Fact]
    public void UndoFliesItBackThenUnfoldsIt()
    {
        Assert.Equal(
            [
                new FlightStep(FlightPhase.FlyBack, DesignTokens.Motion.StandardMs),
                new FlightStep(FlightPhase.Unfold, DesignTokens.Motion.InkMs),
            ],
            FilingFlight.Steps(FlightKind.Undo));
    }

    [Fact]
    public void DeleteLiftsTheBundleOffWithNoPlane()
    {
        var steps = FilingFlight.Steps(FlightKind.Delete);

        Assert.Equal([new FlightStep(FlightPhase.Lift, DesignTokens.Motion.StandardMs)], steps);
        Assert.DoesNotContain(steps, step => step.Phase is FlightPhase.Fold or FlightPhase.Fly);
    }

    [Theory]
    [InlineData(FlightKind.File)]
    [InlineData(FlightKind.Undo)]
    [InlineData(FlightKind.Delete)]
    public void WithAnimationsOffNothingMoves(FlightKind kind) =>
        Assert.Empty(FilingFlight.Steps(kind, reduced: true));

    [Fact]
    public void EveryStepIsOneOfTheThreeDurations()
    {
        int[] allowed = [DesignTokens.Motion.QuickMs, DesignTokens.Motion.StandardMs, DesignTokens.Motion.InkMs];

        foreach (var kind in Enum.GetValues<FlightKind>())
        {
            Assert.All(FilingFlight.Steps(kind), step => Assert.Contains(step.DurationMs, allowed));
        }
    }

    [Fact]
    public void TheArcStartsAtTheBundleAndEndsAtTheTab()
    {
        Assert.Equal(Bundle, FilingFlight.Arc(Bundle, Tab, 0f));
        Assert.Equal(Tab, FilingFlight.Arc(Bundle, Tab, 1f));
    }

    [Fact]
    public void TheArcRisesAboveBothEnds()
    {
        var top = Enumerable.Range(1, 19).Select(i => FilingFlight.Arc(Bundle, Tab, i / 20f).Y).Min();

        Assert.True(top < Math.Min(Bundle.Y, Tab.Y), $"the arc's highest point was {top}");
    }

    [Fact]
    public void TheArcClimbsEvenToATabBelowTheBundle()
    {
        var low = new FlightPoint(700, 900);

        var middle = FilingFlight.Arc(Bundle, low, 0.5f);

        Assert.True(middle.Y < Bundle.Y);
    }

    [Fact]
    public void TheArcIsOutsideTheScreenTopNever()
    {
        var high = new FlightPoint(200, 20);
        var tab = new FlightPoint(700, 10);

        for (var i = 0; i <= 20; i++)
        {
            Assert.True(FilingFlight.Arc(high, tab, i / 20f).Y >= 0);
        }
    }

    [Fact]
    public void TheArcIsClampedIntoItsRange()
    {
        Assert.Equal(Bundle, FilingFlight.Arc(Bundle, Tab, -1f));
        Assert.Equal(Tab, FilingFlight.Arc(Bundle, Tab, 2f));
    }

    [Fact]
    public void ThePlaneNosesAlongTheArc()
    {
        // Rising to the right at the start, falling to the right at the end (y grows downward on a screen).
        Assert.InRange(FilingFlight.Heading(Bundle, Tab, 0f), -90f, 0f);
        Assert.InRange(FilingFlight.Heading(Bundle, Tab, 1f), 0f, 90f);
    }

    [Fact]
    public void FlownBackwardsTheArcIsTheSamePath()
    {
        for (var i = 0; i <= 10; i++)
        {
            var t = i / 10f;
            var there = FilingFlight.Arc(Bundle, Tab, t);
            var back = FilingFlight.Arc(Tab, Bundle, 1f - t);
            Assert.Equal(there.X, back.X, 3);
            Assert.Equal(there.Y, back.Y, 3);
        }
    }

    [Fact]
    public void UnfoldedThePaperIsTheBundle()
    {
        var shape = PaperPlane.Outline(0f);

        Assert.Equal([new(0, 0), new(1, 0), new(1, 1), new(0, 1)], shape);
    }

    [Fact]
    public void FoldedThePaperIsAPlaneNosingRight()
    {
        var shape = PaperPlane.Outline(1f);

        Assert.Equal(PaperPlane.Folded, shape);
        var nose = shape.MaxBy(point => point.X)!;
        Assert.Equal(1f, nose.X);
        Assert.All(shape.Where(point => point != nose), point => Assert.True(point.X < nose.X));
    }

    [Fact]
    public void HalfwayEveryCornerIsHalfwayToItsPlace()
    {
        var flat = PaperPlane.Outline(0f);
        var folded = PaperPlane.Outline(1f);
        var half = PaperPlane.Outline(0.5f);

        for (var i = 0; i < half.Count; i++)
        {
            Assert.Equal((flat[i].X + folded[i].X) / 2, half[i].X, 4);
            Assert.Equal((flat[i].Y + folded[i].Y) / 2, half[i].Y, 4);
        }
    }

    [Fact]
    public void TheCreaseRunsFromTheTailToTheNose()
    {
        var (from, to) = PaperPlane.Crease(1f);

        Assert.Equal(PaperPlane.Folded[3], from);
        Assert.Equal(PaperPlane.Folded[1], to);
    }

    [Fact]
    public void ThereIsNoCreaseOnTheFlatBundle()
    {
        var (from, to) = PaperPlane.Crease(0f);

        Assert.Equal(from, to);
    }
}

/// <summary>The stamp that lands on a bundle as it is filed is the one Filed shows on the piece afterward.</summary>
public class FiledStampTests
{
    [Fact]
    public void TheStampNamesTheDayItWasFiled()
    {
        var now = new DateTimeOffset(2026, 12, 18, 15, 0, 0, TimeSpan.Zero);

        Assert.Equal("Filed Dec 18", FiledCards.Stamp(now, now, TimeZoneInfo.Utc));
        Assert.Equal("Filed Nov 30, 2025", FiledCards.Stamp(now.AddYears(-1).AddDays(-18), now, TimeZoneInfo.Utc));
    }
}
