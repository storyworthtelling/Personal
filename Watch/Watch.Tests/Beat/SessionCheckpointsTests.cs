using Watch.Domain.Beat;
using static Watch.Tests.Beat.BeatFixtures;

namespace Watch.Tests.Beat;

/// <summary>
/// Release D fix round, part 2: the session survives a process that dies. Every minute, and when its service stops, the live
/// session is sealed as a checkpoint: the session as it would stand were it stopped now, under its own id. On the next open, a
/// checkpoint with no live session behind it is handed back as a stopped session; once a session is handed back normally its
/// checkpoint is let go, and the same id means the phone's AlreadyKept answers any copy that slipped through.
/// </summary>
public class SessionCheckpointsTests
{
    private const string Live = "beat-0123456789abcdef0123456789abcdef";

    private const string Dead = "beat-fedcba9876543210fedcba9876543210";

    private const string Finished = "beat-00112233445566778899aabbccddeeff";

    [Fact]
    public void TheFirstCheckpointIsDueAtOnceAndThenEveryMinute()
    {
        Assert.Equal(TimeSpan.FromMinutes(1), SessionCheckpoints.Every);
        Assert.True(SessionCheckpoints.Due(null, T0));
        Assert.False(SessionCheckpoints.Due(T0, T0.AddSeconds(59)));
        Assert.True(SessionCheckpoints.Due(T0, T0.AddMinutes(1)));
    }

    [Fact]
    public void AClockThatWentBackIsDueAtOnce()
    {
        Assert.True(SessionCheckpoints.Due(T0, T0.AddMinutes(-5)));
    }

    [Fact]
    public void ACheckpointIsTheSessionStoppedNowUnderItsOwnId()
    {
        var sets = new[] { new SetDone(0, 1, 10, TimeSpan.FromSeconds(60)) };
        var heart = new[] { new HeartPoint(TimeSpan.FromSeconds(5), 92) };

        var checkpoint = SessionRecord.Checkpoint(Live, Strength, T0, T0.AddMinutes(12).AddMilliseconds(400), sets, heart, [], [], 0);

        Assert.Equal(Live, checkpoint.Id);
        Assert.Equal(SessionEnd.Stopped, checkpoint.Ended);
        Assert.Equal(T0, checkpoint.Start);
        Assert.Equal(T0.AddMinutes(12), checkpoint.End);
        Assert.Equal(sets, checkpoint.Sets);
        Assert.Equal(heart, checkpoint.Heart);
    }

    [Fact]
    public void ACheckpointWithNothingLiveBehindItIsHandedBack()
    {
        var recovery = SessionCheckpoints.Recover([], [Dead], live: null);

        Assert.Equal([Dead], recovery.Promote);
        Assert.Empty(recovery.Discard);
    }

    [Fact]
    public void TheLiveSessionsOwnCheckpointIsLeftAlone()
    {
        var recovery = SessionCheckpoints.Recover([], [Live, Dead], live: Live);

        Assert.Equal([Dead], recovery.Promote);
        Assert.Empty(recovery.Discard);
    }

    [Fact]
    public void ACheckpointOfASessionAlreadyHandedBackIsLetGo()
    {
        // The finished session was written down before its checkpoint went: the finished copy is the whole session.
        var recovery = SessionCheckpoints.Recover([Finished], [Finished, Dead], live: null);

        Assert.Equal([Dead], recovery.Promote);
        Assert.Equal([Finished], recovery.Discard);
    }

    [Fact]
    public void AFinishedLiveSessionStillLetsItsCheckpointGo()
    {
        var recovery = SessionCheckpoints.Recover([Live], [Live], live: Live);

        Assert.Empty(recovery.Promote);
        Assert.Equal([Live], recovery.Discard);
    }

    [Fact]
    public void ANameThatIsNotTheWristsOwnIsLetGo()
    {
        var recovery = SessionCheckpoints.Recover([], ["not-a-session!", Dead], live: null);

        Assert.Equal([Dead], recovery.Promote);
        Assert.Equal(["not-a-session!"], recovery.Discard);
    }

    [Fact]
    public void NothingToRecoverIsNothing()
    {
        var recovery = SessionCheckpoints.Recover([Finished], [], live: null);

        Assert.Empty(recovery.Promote);
        Assert.Empty(recovery.Discard);
    }
}
