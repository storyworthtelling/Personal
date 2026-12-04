using Watch.Domain.Wave.Logs;

namespace Watch.Tests.Wave.Logs;

/// <summary>
/// The wrist's log rides the player's own talk with Score too (P14 C5, the gap C4 left): at most one batch a minute from the
/// player, only when there are lines held.
/// </summary>
public class RelayPaceTests
{
    private static readonly DateTimeOffset T0 = new(2026, 12, 4, 7, 0, 0, TimeSpan.Zero);

    [Fact]
    public void NothingHeldIsNotSent() => Assert.False(RelayPace.Due(0, null, T0));

    [Fact]
    public void LinesHeldGoTheFirstTime() => Assert.True(RelayPace.Due(3, null, T0));

    [Fact]
    public void OnceAMinuteAtMost()
    {
        Assert.Equal(TimeSpan.FromMinutes(1), RelayPace.Every);
        Assert.False(RelayPace.Due(3, T0, T0.AddSeconds(59)));
        Assert.True(RelayPace.Due(3, T0, T0.AddMinutes(1)));
    }

    [Fact]
    public void AClockThatWentBackSendsAgain() => Assert.True(RelayPace.Due(3, T0, T0.AddMinutes(-5)));
}
