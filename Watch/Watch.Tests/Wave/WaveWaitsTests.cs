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
}
