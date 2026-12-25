using Hardcover.Domain.Policy;
using Xunit;

namespace Hardcover.Tests.Policy;

public class HotspotGateTests
{
    private static readonly DateTimeOffset Start = new(2026, 12, 4, 9, 0, 0, TimeSpan.Zero);

    private static HotspotFacts Looking => new(true, false, false, SavedNetworkSight.None);
    private static HotspotFacts Connected => new(true, true, false, SavedNetworkSight.Seen);
    private static HotspotFacts WifiOff => new(false, false, false, SavedNetworkSight.Unknown);
    private static HotspotFacts Running => new(false, false, true, SavedNetworkSight.Unknown);
    private static HotspotFacts SeenInRange => new(true, false, false, SavedNetworkSight.Seen);
    private static HotspotFacts CannotTell => new(true, false, false, SavedNetworkSight.Unknown);

    [Fact]
    public void ASavedNetworkInRangeKeepsTheGateClosedHoweverLongTheWaitIs()
    {
        var state = HotspotState.Closed;
        foreach (var minutes in new[] { 0, 2, 10, 120 })
        {
            state = HotspotGate.Observe(state, SeenInRange, Start.AddMinutes(minutes));
            Assert.False(state.Open);
        }
        Assert.Null(state.UnconnectedSince);
    }

    [Fact]
    public void NotBeingAbleToLookKeepsTheGateClosed()
    {
        var state = HotspotState.Closed;
        foreach (var minutes in new[] { 0, 2, 10, 120 })
        {
            state = HotspotGate.Observe(state, CannotTell, Start.AddMinutes(minutes));
            Assert.False(state.Open);
        }
    }

    [Fact]
    public void ASavedNetworkAppearingRestartsTheSettleClock()
    {
        var state = HotspotGate.Observe(HotspotState.Closed, Looking, Start);
        state = HotspotGate.Observe(state, SeenInRange, Start.AddMinutes(1));
        Assert.Null(state.UnconnectedSince);
        state = HotspotGate.Observe(state, Looking, Start.AddMinutes(1));
        state = HotspotGate.Observe(state, Looking, Start.AddMinutes(1) + HotspotGate.SettleTime - TimeSpan.FromSeconds(1));
        Assert.False(state.Open);
    }

    [Fact]
    public void WordsNameASavedNetworkInRange()
    {
        var words = HotspotGate.Words(HotspotState.Closed, SeenInRange);
        Assert.NotNull(words);
        Assert.Contains("in range", words);
    }

    [Fact]
    public void WordsSayWhenTheSearchCannotRun()
    {
        var words = HotspotGate.Words(HotspotState.Closed, CannotTell);
        Assert.NotNull(words);
        Assert.Contains("can’t check", words);
    }

    [Fact]
    public void TheGateStartsClosed()
    {
        Assert.False(HotspotState.Closed.Open);
    }

    [Fact]
    public void WifiOnWithNothingConnectedStaysClosedUntilTheSettleTimePasses()
    {
        var state = HotspotGate.Observe(HotspotState.Closed, Looking, Start);
        Assert.False(state.Open);

        state = HotspotGate.Observe(state, Looking, Start + HotspotGate.SettleTime - TimeSpan.FromSeconds(1));
        Assert.False(state.Open);
    }

    [Fact]
    public void WifiOnWithNothingConnectedOpensOnceTheSettleTimeHasPassed()
    {
        var state = HotspotGate.Observe(HotspotState.Closed, Looking, Start);
        state = HotspotGate.Observe(state, Looking, Start + HotspotGate.SettleTime);
        Assert.True(state.Open);
    }

    [Fact]
    public void WifiOffNeverOpensTheGate()
    {
        var state = HotspotState.Closed;
        foreach (var minutes in new[] { 0, 1, 5, 60 })
        {
            state = HotspotGate.Observe(state, WifiOff, Start.AddMinutes(minutes));
            Assert.False(state.Open);
        }
    }

    [Fact]
    public void ConnectingToAnyWifiNetworkRestartsTheSettleClock()
    {
        var state = HotspotGate.Observe(HotspotState.Closed, Looking, Start);
        state = HotspotGate.Observe(state, Connected, Start.AddMinutes(1));
        Assert.Null(state.UnconnectedSince);

        // Looking again a minute later is a fresh look, not the one from before.
        state = HotspotGate.Observe(state, Looking, Start.AddMinutes(2));
        state = HotspotGate.Observe(state, Looking, Start.AddMinutes(2) + HotspotGate.SettleTime - TimeSpan.FromSeconds(1));
        Assert.False(state.Open);
    }

    [Fact]
    public void TurningWifiOffAndOnAgainDoesNotSkipTheSettleTime()
    {
        var state = HotspotGate.Observe(HotspotState.Closed, Looking, Start);
        state = HotspotGate.Observe(state, WifiOff, Start.AddMinutes(1));
        state = HotspotGate.Observe(state, Looking, Start.AddMinutes(1));
        state = HotspotGate.Observe(state, Looking, Start.AddMinutes(1) + HotspotGate.SettleTime - TimeSpan.FromSeconds(1));
        Assert.False(state.Open);
    }

    [Fact]
    public void AnOpenGateClosesOnlyAfterTheGracePeriodOnceAWifiNetworkConnects()
    {
        var state = OpenGate();

        state = HotspotGate.Observe(state, Connected, Start.AddMinutes(10));
        Assert.True(state.Open);

        state = HotspotGate.Observe(state, Connected, Start.AddMinutes(10) + HotspotGate.CloseGrace);
        Assert.False(state.Open);
    }

    [Fact]
    public void AConnectionThatBlipsInsideTheGracePeriodStillRestartsTheSettleClock()
    {
        var state = OpenGate();
        state = HotspotGate.Observe(state, Connected, Start.AddMinutes(10));
        Assert.NotNull(state.ClosingSince);

        // Looking again inside the grace period keeps the gate open for now...
        state = HotspotGate.Observe(state, Looking, Start.AddMinutes(10).AddSeconds(5));
        Assert.True(state.Open);

        // ...but a connection is a connection: the settle time starts over, and the grace runs out first.
        state = HotspotGate.Observe(state, Looking, Start.AddMinutes(10) + HotspotGate.CloseGrace);
        Assert.False(state.Open);
        state = HotspotGate.Observe(state, Looking, Start.AddMinutes(10).AddSeconds(5) + HotspotGate.SettleTime);
        Assert.True(state.Open);
    }

    [Fact]
    public void ARunningHotspotKeepsTheGateOpenEvenWithWifiOff()
    {
        // Starting a hotspot can switch the Wi-Fi client off; that must not cut the hotspot it began.
        var state = OpenGate();
        state = HotspotGate.Observe(state, Running, Start.AddMinutes(10));
        state = HotspotGate.Observe(state, Running, Start.AddHours(5));
        Assert.True(state.Open);
        Assert.Null(state.ClosingSince);
    }

    [Fact]
    public void ARunningHotspotOpensTheGateEvenFromClosed()
    {
        var state = HotspotGate.Observe(HotspotState.Closed, Running, Start);
        Assert.True(state.Open);
    }

    [Fact]
    public void WhenTheHotspotStopsWithAWifiNetworkConnectedTheGateCloses()
    {
        var state = HotspotGate.Observe(OpenGate(), Running, Start.AddMinutes(10));
        state = HotspotGate.Observe(state, Connected, Start.AddMinutes(30));
        state = HotspotGate.Observe(state, Connected, Start.AddMinutes(30) + HotspotGate.CloseGrace);
        Assert.False(state.Open);
    }

    [Fact]
    public void NextCheckNamesWhenTheSettleTimeEnds()
    {
        var state = HotspotGate.Observe(HotspotState.Closed, Looking, Start);
        Assert.Equal(Start + HotspotGate.SettleTime, HotspotGate.NextCheck(state));
    }

    [Fact]
    public void NextCheckNamesWhenTheGracePeriodEnds()
    {
        var state = HotspotGate.Observe(OpenGate(), Connected, Start.AddMinutes(10));
        Assert.Equal(Start.AddMinutes(10) + HotspotGate.CloseGrace, HotspotGate.NextCheck(state));
    }

    [Fact]
    public void NextCheckIsNullWhenNothingIsWaiting()
    {
        Assert.Null(HotspotGate.NextCheck(HotspotState.Closed));
        Assert.Null(HotspotGate.NextCheck(HotspotGate.Observe(HotspotState.Closed, WifiOff, Start)));
        Assert.Null(HotspotGate.NextCheck(OpenGate()));
    }

    [Fact]
    public void WordsAreQuietWhileTheHotspotIsAvailable()
    {
        Assert.Null(HotspotGate.Words(OpenGate(), Looking));
    }

    [Fact]
    public void WordsSayToTurnWifiOnWhenItIsOff()
    {
        var words = HotspotGate.Words(HotspotState.Closed, WifiOff);
        Assert.NotNull(words);
        Assert.Contains("Wi-Fi", words);
        Assert.Contains("on", words);
    }

    [Fact]
    public void WordsSayWhyWhenAWifiNetworkIsConnected()
    {
        var words = HotspotGate.Words(HotspotState.Closed, Connected);
        Assert.NotNull(words);
        Assert.Contains("connected", words);
    }

    [Fact]
    public void WordsSayThePhoneIsStillLookingDuringTheSettleTime()
    {
        var state = HotspotGate.Observe(HotspotState.Closed, Looking, Start);
        var words = HotspotGate.Words(state, Looking);
        Assert.NotNull(words);
        Assert.Contains("Looking", words);
    }

    [Theory]
    [InlineData(false, false, false, SavedNetworkSight.Unknown)]
    [InlineData(true, false, false, SavedNetworkSight.None)]
    [InlineData(true, true, false, SavedNetworkSight.Seen)]
    [InlineData(true, false, false, SavedNetworkSight.Seen)]
    [InlineData(true, false, false, SavedNetworkSight.Unknown)]
    [InlineData(false, false, true, SavedNetworkSight.Unknown)]
    public void WordsCarryNoDigitsAndNoStraightApostrophes(bool wifiOn, bool connected, bool running, SavedNetworkSight sight)
    {
        var facts = new HotspotFacts(wifiOn, connected, running, sight);
        var words = HotspotGate.Words(HotspotState.Closed, facts);
        if (words is null)
        {
            return;
        }
        Assert.DoesNotContain(words, char.IsDigit);
        Assert.DoesNotContain("'", words);
        Assert.DoesNotContain("please", words, StringComparison.OrdinalIgnoreCase);
    }

    private static HotspotState OpenGate()
    {
        var state = HotspotGate.Observe(HotspotState.Closed, Looking, Start);
        return HotspotGate.Observe(state, Looking, Start + HotspotGate.SettleTime);
    }
}
