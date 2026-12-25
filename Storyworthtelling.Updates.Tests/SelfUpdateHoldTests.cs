namespace Storyworthtelling.Updates.Tests;

/// <summary>
/// Hardcover's custodian holds a new build of Hardcover for seven days from its publication (H24) and nothing else:
/// Hardcover is the only app that can hold the next build to a rule, so it is the one held, and Flyleaf no longer
/// waits once Hardcover installs it.
/// </summary>
public class SelfUpdateHoldTests
{
    private static readonly DateTimeOffset Published = new(2026, 12, 21, 9, 0, 0, TimeSpan.Zero);

    [Fact]
    public void HardcoverWaitsSevenDays()
    {
        Assert.Equal(TimeSpan.FromDays(7), SelfUpdateHold.For(SuiteApps.HardcoverPackage));

        var early = SelfUpdateHold.Decide(SuiteApps.HardcoverPackage, Published, Published.AddDays(6.9));
        Assert.True(early.Waits);
        Assert.Equal(Published.AddDays(7), early.Until);
        Assert.False(SelfUpdateHold.Decide(SuiteApps.HardcoverPackage, Published, Published.AddDays(7)).Waits);
    }

    [Fact]
    public void AHardcoverBuildWithNoPublicationDateWaits()
    {
        var verdict = SelfUpdateHold.Decide(SuiteApps.HardcoverPackage, null, Published);

        Assert.True(verdict.Waits);
        Assert.Null(verdict.Until);
    }

    [Theory]
    [InlineData("com.storyworthtelling.focusphone.launcher")]
    [InlineData("com.storyworthtelling.pulp")]
    public void EveryOtherAppIsNotHeld(string package)
    {
        Assert.Equal(TimeSpan.Zero, SelfUpdateHold.For(package));
        Assert.False(SelfUpdateHold.Decide(package, null, Published).Waits);
    }
}
