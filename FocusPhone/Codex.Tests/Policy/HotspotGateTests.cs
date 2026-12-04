using Codex.Domain.Policy;
using Xunit;

namespace Codex.Tests.Policy;

public class HotspotGateTests
{
    private static readonly DateTimeOffset Start = new(2026, 12, 4, 9, 0, 0, TimeSpan.Zero);

    private static HotspotFacts Looking => new(WifiOn: true, WifiConnected: false, HotspotRunning: false);
    private static HotspotFacts Connected => new(WifiOn: true, WifiConnected: true, HotspotRunning: false);
    private static HotspotFacts WifiOff => new(WifiOn: false, WifiConnected: false, HotspotRunning: false);
    private static HotspotFacts Running => new(WifiOn: false, WifiConnected: false, HotspotRunning: true);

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
    [InlineData(false, false, false)]
    [InlineData(true, false, false)]
    [InlineData(true, true, false)]
    [InlineData(false, false, true)]
    public void WordsCarryNoDigitsAndNoStraightApostrophes(bool wifiOn, bool connected, bool running)
    {
        var facts = new HotspotFacts(wifiOn, connected, running);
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
