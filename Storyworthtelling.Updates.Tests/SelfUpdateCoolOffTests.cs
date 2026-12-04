using Storyworthtelling.Updates;
using Xunit;

namespace Storyworthtelling.Updates.Tests;

public class SelfUpdateCoolOffTests
{
    private const string Self = "com.storyworthtelling.focusphone.launcher";
    private static readonly DateTimeOffset Now = new(2026, 12, 4, 9, 0, 0, TimeSpan.Zero);

    [Fact]
    public void AnotherAppIsNeverHeld()
    {
        var verdict = SelfUpdateCoolOff.Decide("com.storyworthtelling.focusphone.post", Self, Now, Now);
        Assert.False(verdict.Waits);
    }

    [Fact]
    public void ANewBuildOfTheInstallerItselfWaitsTheFullPeriod()
    {
        var verdict = SelfUpdateCoolOff.Decide(Self, Self, Now, Now.AddHours(1));
        Assert.True(verdict.Waits);
        Assert.Equal(Now + SelfUpdateCoolOff.Wait, verdict.Until);
    }

    [Fact]
    public void ItInstallsOnceThePeriodHasPassed()
    {
        var verdict = SelfUpdateCoolOff.Decide(Self, Self, Now, Now + SelfUpdateCoolOff.Wait);
        Assert.False(verdict.Waits);
    }

    [Fact]
    public void ABuildWithNoKnownUploadTimeWaitsWithoutADate()
    {
        var verdict = SelfUpdateCoolOff.Decide(Self, Self, null, Now);
        Assert.True(verdict.Waits);
        Assert.Null(verdict.Until);
    }

    [Fact]
    public void ThePeriodIsAtLeastSeventyTwoHours()
    {
        Assert.True(SelfUpdateCoolOff.Wait >= TimeSpan.FromHours(72));
    }
}
