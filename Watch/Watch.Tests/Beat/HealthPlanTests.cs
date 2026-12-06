using Watch.Domain.Beat;

namespace Watch.Tests.Beat;

/// <summary>
/// What Beat asks Health Services for (P14 D4, W-7.1.4, A23, A85): an exercise of the session's kind, heart rate always, steps
/// a minute and distance for the kinds on foot, distance for a ride and a row (Health Services 1.1.0-alpha03 offers no
/// pedalling or stroke rate), heart rate alone for strength and mobility, and never a route. What the watch can't measure is
/// left out of the request and said, never asked for and refused.
/// </summary>
public class HealthPlanTests
{
    [Theory]
    [InlineData(BeatKind.Run, HealthExercise.Running)]
    [InlineData(BeatKind.Walk, HealthExercise.Walking)]
    [InlineData(BeatKind.Treadmill, HealthExercise.RunningTreadmill)]
    [InlineData(BeatKind.Cycle, HealthExercise.BikingStationary)]
    [InlineData(BeatKind.Row, HealthExercise.RowingMachine)]
    [InlineData(BeatKind.Strength, HealthExercise.StrengthTraining)]
    [InlineData(BeatKind.Mobility, HealthExercise.Stretching)]
    public void EachKindIsAnExercise(BeatKind kind, HealthExercise exercise)
    {
        Assert.Equal(exercise, HealthPlan.ExerciseFor(kind));
    }

    [Fact]
    public void EveryKindHasAnExercise()
    {
        foreach (var kind in Enum.GetValues<BeatKind>())
        {
            Assert.True(Enum.IsDefined(HealthPlan.ExerciseFor(kind)));
        }
    }

    [Theory]
    [InlineData(BeatKind.Run)]
    [InlineData(BeatKind.Walk)]
    [InlineData(BeatKind.Treadmill)]
    public void OnFootIsHeartCadenceAndDistance(BeatKind kind)
    {
        Assert.Equal([HealthMetric.HeartRate, HealthMetric.Cadence, HealthMetric.Distance], HealthPlan.Wanted(kind));
        Assert.True(HealthPlan.OnFoot(kind));
        Assert.True(HealthPlan.Moving(kind));
    }

    [Theory]
    [InlineData(BeatKind.Cycle)]
    [InlineData(BeatKind.Row)]
    public void ARideAndARowAreHeartAndDistance(BeatKind kind)
    {
        Assert.Equal([HealthMetric.HeartRate, HealthMetric.Distance], HealthPlan.Wanted(kind));
        Assert.False(HealthPlan.OnFoot(kind));
        Assert.True(HealthPlan.Moving(kind));
    }

    [Theory]
    [InlineData(BeatKind.Strength)]
    [InlineData(BeatKind.Mobility)]
    public void StrengthKeepsHeartRateOnly(BeatKind kind)
    {
        Assert.Equal([HealthMetric.HeartRate], HealthPlan.Wanted(kind));
        Assert.False(HealthPlan.OnFoot(kind));
        Assert.False(HealthPlan.Moving(kind));
    }

    [Fact]
    public void NoKindAsksForARoute()
    {
        // A23: distance only; Health Services is told GPS is off and no location is asked for.
        Assert.DoesNotContain("Location", Enum.GetNames<HealthMetric>());
        Assert.DoesNotContain("Route", Enum.GetNames<HealthMetric>());
    }

    [Fact]
    public void WhatTheWatchCantMeasureIsLeftOutAndSaid()
    {
        var request = HealthPlan.For(BeatKind.Run, [HealthMetric.HeartRate, HealthMetric.Distance]);

        Assert.Equal(HealthExercise.Running, request.Exercise);
        Assert.Equal([HealthMetric.HeartRate, HealthMetric.Distance], request.Metrics);
        Assert.Equal([HealthMetric.Cadence], request.Unsupported);
    }

    [Fact]
    public void WhatTheWatchOffersBeyondTheKindIsNotAsked()
    {
        var request = HealthPlan.For(BeatKind.Strength, [HealthMetric.Distance, HealthMetric.Cadence, HealthMetric.HeartRate]);

        Assert.Equal([HealthMetric.HeartRate], request.Metrics);
        Assert.Empty(request.Unsupported);
    }

    [Fact]
    public void AWatchThatMeasuresNothingAsksForNothing()
    {
        var request = HealthPlan.For(BeatKind.Walk, []);

        Assert.Empty(request.Metrics);
        Assert.Equal([HealthMetric.HeartRate, HealthMetric.Cadence, HealthMetric.Distance], request.Unsupported);
    }

    [Theory]
    [InlineData(BeatKind.Run, true)]
    [InlineData(BeatKind.Walk, true)]
    [InlineData(BeatKind.Treadmill, true)]
    [InlineData(BeatKind.Cycle, false)]
    [InlineData(BeatKind.Row, false)]
    [InlineData(BeatKind.Strength, false)]
    [InlineData(BeatKind.Mobility, false)]
    public void StepsAreAskedForOnlyOnFoot(BeatKind kind, bool steps)
    {
        // ACTIVITY_RECOGNITION is what steps a minute needs; a session that counts no steps doesn't ask for it.
        Assert.Equal(steps, HealthPlan.NeedsSteps(kind));
    }

    [Theory]
    [InlineData(true, true, SensorTrouble.None)]
    [InlineData(false, true, SensorTrouble.HeartRefused)]
    [InlineData(false, false, SensorTrouble.HeartRefused)]
    [InlineData(true, false, SensorTrouble.StepsRefused)]
    public void TheAnswerSaysWhatIsMissing(bool heart, bool steps, SensorTrouble trouble)
    {
        // The heart matters most: with it refused that is the sentence, whatever happened to the steps.
        Assert.Equal(trouble, HealthPlan.Trouble(BeatKind.Run, heart, steps));
    }

    [Fact]
    public void StepsRefusedDontMatterWhereNoStepsAreCounted()
    {
        Assert.Equal(SensorTrouble.None, HealthPlan.Trouble(BeatKind.Strength, true, false));
        Assert.Equal(SensorTrouble.None, HealthPlan.Trouble(BeatKind.Cycle, true, false));
    }

    [Theory]
    [InlineData(BeatKind.Run, true, true, new[] { HealthMetric.HeartRate, HealthMetric.Cadence, HealthMetric.Distance })]
    [InlineData(BeatKind.Walk, true, false, new[] { HealthMetric.HeartRate })]
    [InlineData(BeatKind.Treadmill, false, true, new[] { HealthMetric.Cadence, HealthMetric.Distance })]
    [InlineData(BeatKind.Run, false, false, new HealthMetric[0])]
    [InlineData(BeatKind.Cycle, false, true, new[] { HealthMetric.Distance })]
    [InlineData(BeatKind.Row, true, true, new[] { HealthMetric.HeartRate, HealthMetric.Distance })]
    [InlineData(BeatKind.Strength, false, true, new HealthMetric[0])]
    [InlineData(BeatKind.Mobility, true, false, new[] { HealthMetric.HeartRate })]
    public void WhatIsAskedIsWhatThePermissionsAllow(BeatKind kind, bool heart, bool steps, HealthMetric[] allowed)
    {
        // Release D fix round. Steps refused on foot takes distance with it (with GPS off, distance on foot is counted from the
        // steps, under activity recognition), so the exercise still starts with the heart; the heart refused leaves the
        // steps and distance that were granted, which a single "what is missing" word used to drop as well.
        Assert.Equal(allowed, HealthPlan.Allowed(kind, heart, steps));
    }

    [Fact]
    public void WhatIsAllowedIsNeverMoreThanTheKindWants()
    {
        foreach (var kind in Enum.GetValues<BeatKind>())
        {
            foreach (var (heart, steps) in new[] { (true, true), (true, false), (false, true), (false, false) })
            {
                Assert.Subset(HealthPlan.Wanted(kind).ToHashSet(), HealthPlan.Allowed(kind, heart, steps).ToHashSet());
            }
        }
    }
}
