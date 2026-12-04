using Codex.Infrastructure.Wave;
using Xunit;

namespace Codex.Tests.Wave;

/// <summary>The phone's waits for Wave's paths (P14 C2): the decided ones, and a missed answer counted and dropped.</summary>
public class WaveRepliesTests
{
    [Fact]
    public void TheWaitsAreTheDecidedOnes()
    {
        Assert.Equal(TimeSpan.FromSeconds(45), WaveReplies.TurnWait);
        Assert.Equal(TimeSpan.FromSeconds(15), WaveReplies.GateWait);
        Assert.Equal(TimeSpan.FromSeconds(5), WaveReplies.PlayerWait);
        Assert.Equal(TimeSpan.FromSeconds(10), WaveReplies.ArtWait);
        Assert.Equal(TimeSpan.FromSeconds(10), WaveReplies.ReplyWait);
        Assert.Equal(TimeSpan.FromMinutes(1), WaveReplies.LibraryLife);
    }

    [Fact]
    public void EveryPartOfATurnFitsInsideIt()
    {
        Assert.True(WaveReplies.GateWait + WaveReplies.PlayerWait + WaveReplies.ArtWait + WaveReplies.ReplyWait < WaveReplies.TurnWait);
    }

    [Fact]
    public void AMissedAnswerIsCountedUntilOneLands()
    {
        var replies = new WaveReplies();

        Assert.Equal(1, replies.Missed());
        Assert.Equal(2, replies.Missed());
        replies.Landed();
        Assert.Equal(1, replies.Missed());
    }

    [Fact]
    public void ALibraryReadServesTheNextMinute()
    {
        var read = new DateTimeOffset(2026, 11, 28, 16, 20, 0, TimeSpan.Zero);

        Assert.True(WaveReplies.Fresh(read, read.AddSeconds(59)));
        Assert.False(WaveReplies.Fresh(read, read.AddSeconds(60)));
        Assert.False(WaveReplies.Fresh(read, read.AddSeconds(-1)));
    }

    [Fact]
    public void ConnectingToThePlayerFitsTheTurn()
    {
        // The release C fix round, finding 4: binding Score's player and its thread answering fit inside one turn.
        Assert.True(WaveReplies.ConnectWait >= WaveReplies.PlayerWait);
        Assert.True(WaveReplies.ConnectWait + WaveReplies.PlayerWait + WaveReplies.ReplyWait < WaveReplies.TurnWait);
        Assert.InRange(WaveReplies.ConnectHold, TimeSpan.FromSeconds(1), TimeSpan.FromMinutes(1));
    }
}
