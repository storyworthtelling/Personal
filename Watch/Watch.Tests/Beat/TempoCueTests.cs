using Watch.Domain;
using Watch.Domain.Beat;
using Watch.Domain.Updates;

namespace Watch.Tests.Beat;

/// <summary>
/// The <c>beat/tempo</c> contract (P14 D4, PC3): Beat tells Wave, on the same watch, the beat a minute through an explicit
/// broadcast under a signature permission, with two integer extras, <c>v</c> and <c>beat</c>, and nothing else. A receiver
/// refuses a newer <c>v</c> before it reads anything, and a beat that isn't one. The sender checks before it sends, since a
/// broadcast says nothing about where it went, and every line names the contract and the outcome, never the beat.
/// </summary>
public class TempoCueTests
{
    [Fact]
    public void ABeatIsRead()
    {
        var read = TempoCue.Read(1, 168);

        Assert.Equal(ContractRefusal.None, read.Refusal);
        Assert.Equal(1, read.Version);
        Assert.Equal(new BeatTempoCue(168), read.Message);
    }

    [Fact]
    public void NoVersionIsTheFirst()
    {
        // As the suite's contracts read a broadcast with no v (ContractBroadcast.ReadVersion).
        Assert.Equal(1, TempoCue.Read(0, 120).Version);
        Assert.True(TempoCue.Read(0, 120).Accepted);
    }

    [Fact]
    public void ANewerVersionIsRefusedBeforeTheBeatIsRead()
    {
        var read = TempoCue.Read(2, -1);

        Assert.Equal(ContractRefusal.Newer, read.Refusal);
        Assert.Equal(2, read.Version);
        Assert.Null(read.Message);
    }

    [Theory]
    [InlineData(TempoCue.Missing)]
    [InlineData(-5)]
    [InlineData(301)]
    public void ABeatThatIsntOneIsUnreadable(int beat)
    {
        Assert.Equal(ContractRefusal.Unreadable, TempoCue.Read(1, beat).Refusal);
    }

    [Fact]
    public void StillAndTheFastestAreBeats()
    {
        Assert.True(TempoCue.Read(1, 0).Accepted);
        Assert.True(TempoCue.Read(1, TempoCue.Highest).Accepted);
        Assert.Equal(BeatLimits.Cadence, TempoCue.Highest);
    }

    [Theory]
    [InlineData(true, true, TempoSendOutcome.Sent)]
    [InlineData(false, true, TempoSendOutcome.WaveAbsent)]
    [InlineData(false, false, TempoSendOutcome.WaveAbsent)]
    [InlineData(true, false, TempoSendOutcome.NotPermitted)]
    public void TheSenderChecksBeforeItSends(bool waveInstalled, bool holdsPermission, TempoSendOutcome outcome)
    {
        Assert.Equal(outcome, TempoCue.Before(waveInstalled, holdsPermission));
    }

    [Fact]
    public void TheContractsNamesAreFrozen()
    {
        Assert.Equal("beat/tempo", WatchIdentity.BeatTempoContract);
        Assert.Equal("com.storyworthtelling.focusphone.audio.RECEIVE_BEAT_TEMPO", WatchIdentity.BeatTempoPermission);
        Assert.Equal("com.storyworthtelling.focusphone.audio.action.BEAT_TEMPO", WatchIdentity.BeatTempoAction);
        Assert.Equal("com.storyworthtelling.focusphone.audio.wave.BeatTempoReceiver", WatchIdentity.BeatTempoReceiverName);
        Assert.Equal("v", WatchIdentity.BeatTempoVersionExtra);
        Assert.Equal("beat", WatchIdentity.BeatTempoBeatExtra);
        Assert.Equal(1, TempoCue.Version);
        Assert.Equal(-1, TempoCue.Missing);
    }

    [Fact]
    public void TheContractIsNoDataLayerPath()
    {
        Assert.DoesNotContain(WatchIdentity.BeatPaths, path => path.Contains("tempo", StringComparison.Ordinal));
        Assert.StartsWith(WatchIdentity.WavePackage + ".", WatchIdentity.BeatTempoReceiverName, StringComparison.Ordinal);
        Assert.StartsWith(WatchIdentity.WavePackage + ".", WatchIdentity.BeatTempoPermission, StringComparison.Ordinal);
    }

    [Fact]
    public void TheSendersLinesAreTheContractAndTheOutcome()
    {
        Assert.Equal("CONTRACT beat/tempo: sent v1", BeatLogLines.TempoSent());
        Assert.Equal("CONTRACT beat/tempo: not sent, WaveAbsent", BeatLogLines.TempoNotSent(TempoSendOutcome.WaveAbsent));
        Assert.Equal("CONTRACT beat/tempo: not sent, NotPermitted", BeatLogLines.TempoNotSent(TempoSendOutcome.NotPermitted));
        Assert.Equal("CONTRACT beat/tempo: not sent, InvalidOperationException", BeatLogLines.TempoNotSent(new InvalidOperationException("168 bpm")));
    }

    [Fact]
    public void TheSendersLinesNeverCarryTheBeat()
    {
        foreach (var outcome in Enum.GetValues<TempoSendOutcome>())
        {
            Assert.DoesNotMatch(@"\d{2,}", BeatLogLines.TempoNotSent(outcome));
        }
        Assert.DoesNotContain("168", BeatLogLines.TempoNotSent(new InvalidOperationException("168")), StringComparison.Ordinal);
    }
}
