using Watch.Domain;
using Watch.Domain.Beat;
using Watch.Domain.Updates;
using static Watch.Tests.Beat.BeatFixtures;

namespace Watch.Tests.Beat;

/// <summary>
/// Beat's log lines (P14 D1): the contract and the outcome only. The fixtures carry heart rates, distances and an exercise's
/// name as sentinels; no line may hold any of them.
/// </summary>
public class BeatLogLinesTests
{
    [Fact]
    public void AReceiptIsTheContractAndTheVersion()
    {
        var read = BeatCodec.Decode(WatchIdentity.BeatSessionPath, BeatCodec.Encode(Recorded));

        Assert.Equal("CONTRACT beat/session: received v1", BeatLogLines.Receipt(WatchIdentity.BeatSessionPath, read, BeatEnd.Constitution));
        Assert.Equal("CONTRACT beat/today: refused v2, newer than Beat reads",
            BeatLogLines.Receipt(WatchIdentity.BeatTodayPath, ContractRead<BeatMessage>.Refused(ContractRefusal.Newer, 2), BeatEnd.Beat));
        Assert.Equal("CONTRACT beat/today: refused, unreadable",
            BeatLogLines.Receipt(WatchIdentity.BeatTodayPath, ContractRead<BeatMessage>.Refused(ContractRefusal.Unreadable, 0), BeatEnd.Beat));
    }

    [Fact]
    public void TheOtherLines()
    {
        Assert.Equal("CONTRACT beat/today: sent v1", BeatLogLines.Sent(WatchIdentity.BeatTodayPath));
        Assert.Equal("CONTRACT beat/session: not sent, TimeoutException",
            BeatLogLines.NotSent(WatchIdentity.BeatSessionPath, new TimeoutException("Goblet squat 183 bpm 3600 m")));
        Assert.Equal("BEAT beat/session: Kept", BeatLogLines.Outcome(WatchIdentity.BeatSessionPath, BeatOutcome.Kept));
        Assert.Equal("BEAT beat/session: Held 2", BeatLogLines.Outcome(WatchIdentity.BeatSessionPath, BeatOutcome.Held, 2));
    }

    [Theory]
    [InlineData("/wave/queue")]
    [InlineData("/beat/day")]
    [InlineData("Goblet squat")]
    public void OnlyABeatPathMakesALine(string path)
    {
        Assert.Throws<ArgumentException>(() => BeatLogLines.Sent(path));
        Assert.Throws<ArgumentException>(() => BeatLogLines.Outcome(path, BeatOutcome.Answered));
    }

    [Fact]
    public void NoLineCarriesWhatTheMessageCarried()
    {
        var lines = new List<string>();
        foreach (var message in Messages.Values)
        {
            var read = BeatCodec.Decode(message.Path, BeatCodec.Encode(message));
            lines.Add(BeatLogLines.Receipt(message.Path, read, BeatEnd.Constitution));
            lines.Add(BeatLogLines.NotSent(message.Path, new InvalidOperationException("Goblet squat 131 bpm beat-1 " + StrengthId)));
            lines.AddRange(Enum.GetValues<BeatOutcome>().Select(outcome => BeatLogLines.Outcome(message.Path, outcome, 3)));
        }

        string[] sentinels = ["Goblet", "Push-up", "131", "183", "166", "3600", "beat-1", StrengthId, RunId, "2026"];
        Assert.All(lines, line => Assert.DoesNotContain(sentinels, sentinel => line.Contains(sentinel, StringComparison.Ordinal)));
    }
}
