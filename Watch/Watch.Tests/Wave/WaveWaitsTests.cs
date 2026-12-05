using Watch.Domain.Wave;

namespace Watch.Tests.Wave;

/// <summary>
/// Wave's Data Layer waits (P14 C1): every call to Play services is waited for at most these, as Dash's are (B4). The keys
/// ask outlasts Score's own turn on the phone (45 s: the gate, the fetch and the answer), so an answer Score does send
/// still finds the wrist listening. Chosen, not measured.
/// </summary>
public class WaveWaitsTests
{
    [Fact]
    public void TheWaitsAreTheChosenOnes()
    {
        Assert.Equal(TimeSpan.FromSeconds(5), WaveWaits.Find);
        Assert.Equal(TimeSpan.FromSeconds(10), WaveWaits.Deliver);
        Assert.Equal(TimeSpan.FromSeconds(50), WaveWaits.KeysAnswer);
        Assert.Equal(TimeSpan.FromSeconds(30), WaveWaits.AccountFetch);
        Assert.Equal(TimeSpan.FromMinutes(3), WaveWaits.Screen);
    }

    [Fact]
    public void TheKeysAskOutlastsThePhonesTurn()
    {
        Assert.True(WaveWaits.KeysAnswer > TimeSpan.FromSeconds(45));
    }

    [Fact]
    public void ThePlayersWaitsAreTheChosenOnes()
    {
        Assert.Equal(TimeSpan.FromSeconds(20), WaveWaits.Answer);
        Assert.Equal(TimeSpan.FromSeconds(30), WaveWaits.RemoteAnswer);
        Assert.Equal(TimeSpan.FromSeconds(5), WaveWaits.PositionEvery);
        Assert.Equal(TimeSpan.FromSeconds(1), WaveWaits.Redraw);
        Assert.Equal(TimeSpan.FromSeconds(20), WaveWaits.Fetch);
        Assert.Equal(TimeSpan.FromSeconds(20), WaveWaits.Token);
        Assert.Equal(TimeSpan.FromSeconds(5), WaveWaits.PlayerReady);
    }

    [Fact]
    public void AControlOutlastsThePhonesThread()
    {
        // Score carries a control out on its player's thread within five seconds, behind its fifteen-second gate (C2).
        Assert.True(WaveWaits.RemoteAnswer > TimeSpan.FromSeconds(20));
        Assert.True(WaveWaits.RemoteAnswer >= WaveWaits.Answer);
    }

    [Fact]
    public void TheTokenWaitIsNoLongerThanARead()
    {
        // The player's fetch waits for a token no longer than a read: past that the play is better said than stalled.
        Assert.True(WaveWaits.Token <= WaveWaits.Fetch);
        Assert.True(WaveWaits.Redraw < WaveWaits.PositionEvery);
    }

    [Fact]
    public void TheTileIsDrawnOnceAChangeSettles()
    {
        // The release C fix round, finding 7: a run of player changes asks the tile to be drawn once, a moment after the last.
        Assert.InRange(WaveWaits.TileSettles, TimeSpan.FromMilliseconds(250), TimeSpan.FromSeconds(3));
    }
}

