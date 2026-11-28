namespace Constitution.Tests.Today;

/// <summary>
/// Deliver now (owner's request): the Today button runs what the schedule runs, once, on a press. It adds no trigger of its own: the
/// workout week's daily run and the meal pass's hourly pass are the delivery schedule, and a press is the same work done now.
/// </summary>
public class DeliverNowWiringTests
{
    private static string Today() => File.ReadAllText(Path.Combine(ConstitutionSource.Root(), "Constitution.Android/TodayArea.cs"));

    [Fact]
    public void ThePressRunsTheWorkoutWeekAndTheMealPassAsTheScheduleDoes()
    {
        var today = Today();

        Assert.Contains("WorkoutWeekServices.TryRunAsync(", today, StringComparison.Ordinal);
        Assert.Contains("MealWeekServices.PassAsync(", today, StringComparison.Ordinal);
        Assert.Contains("MealPassTrigger.Scheduled", today, StringComparison.Ordinal);
    }

    [Fact]
    public void ThePressNeverUsesTheOpenTrigger()
    {
        Assert.DoesNotContain("MealPassTrigger.Opened", Today(), StringComparison.Ordinal);
        Assert.DoesNotContain("RunOnOpen", Today(), StringComparison.Ordinal);
    }

    [Fact]
    public void AFailedPressRaisesTheSameNoticeAsAFailedSchedule()
    {
        var today = Today();

        Assert.Contains("RunFailures.Failed(", today, StringComparison.Ordinal);
        Assert.Contains("RunFailures.Finished(", today, StringComparison.Ordinal);
    }
}
