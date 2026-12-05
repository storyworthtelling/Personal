using Watch.Domain.Beat;
using static Watch.Tests.Beat.BeatFixtures;

namespace Watch.Tests.Beat;

/// <summary>
/// The finished session as the wrist hands it back (P14 D3, W-7.1.4): every series, set and mark inside the session and the
/// contract's limits, the series thinned so even the longest session fits one message, and nothing the codec would refuse.
/// </summary>
public class SessionRecordTests
{
    [Fact]
    public void TheWristNamesItsOwnSession()
    {
        var id = SessionRecord.NewId(new Guid("0f1e2d3c-4b5a-6978-8796-a5b4c3d2e1f0"));

        Assert.Equal("beat-0f1e2d3c4b5a69788796a5b4c3d2e1f0", id);
        Assert.True(BeatIds.IsAct(id));
    }

    [Fact]
    public void AShortSessionComesBackAsItWas()
    {
        var sets = new[] { new SetDone(0, 1, 10, TimeSpan.FromSeconds(60)), new SetDone(0, 2, 10, TimeSpan.FromSeconds(150)) };
        var heart = new[] { new HeartPoint(TimeSpan.FromSeconds(5), 92), new HeartPoint(TimeSpan.FromSeconds(10), 110) };
        var marks = new[] { new EaseOffMark(TimeSpan.FromSeconds(140), EaseOffReason.NotRecovering) };

        var session = SessionRecord.Build("beat-1", Strength, T0, T0.AddMinutes(38), SessionEnd.Done, sets, heart, [], marks, 0);

        Assert.Equal("beat-1", session.Id);
        Assert.Equal(StrengthId, session.Workout);
        Assert.Equal(T0, session.Start);
        Assert.Equal(T0.AddMinutes(38), session.End);
        Assert.Equal(sets, session.Sets);
        Assert.Equal(heart, session.Heart);
        Assert.Empty(session.Cadence);
        Assert.Equal(marks, session.EaseOffs);
        AssertReads(session);
    }

    [Fact]
    public void TheClockIsCutToWholeSeconds()
    {
        // The contract carries instants in milliseconds and series in whole seconds; a start with a fraction of a second would
        // make a reading at the very end fall past the decoded length.
        var start = T0.AddMilliseconds(740);
        var end = T0.AddSeconds(90).AddMilliseconds(130);

        var session = SessionRecord.Build("beat-2", Strength, start, end, SessionEnd.Stopped, [], [new HeartPoint(TimeSpan.FromSeconds(90.9), 120)], [], [], 0);

        Assert.Equal(T0, session.Start);
        Assert.Equal(T0.AddSeconds(90), session.End);
        Assert.Equal([new HeartPoint(TimeSpan.FromSeconds(90), 120)], session.Heart);
        AssertReads(session);
    }

    [Fact]
    public void ASessionLeftRunningIsCutAtTheLongest()
    {
        var session = SessionRecord.Build("beat-3", Strength, T0, T0.AddHours(9), SessionEnd.Stopped,
            [new SetDone(0, 1, 10, TimeSpan.FromHours(1)), new SetDone(0, 2, 10, TimeSpan.FromHours(7))],
            [new HeartPoint(TimeSpan.FromHours(2), 100), new HeartPoint(TimeSpan.FromHours(8), 100)], [], [], 0);

        Assert.Equal(T0 + BeatLimits.Session, session.End);
        Assert.Equal([new SetDone(0, 1, 10, TimeSpan.FromHours(1))], session.Sets);
        Assert.Equal([new HeartPoint(TimeSpan.FromHours(2), 100)], session.Heart);
        AssertReads(session);
    }

    [Fact]
    public void AReadingTheContractWouldRefuseIsLeftOut()
    {
        // A sensor can report the same second twice, out of order, or a value no heart has (a lost contact).
        var heart = new[]
        {
            new HeartPoint(TimeSpan.FromSeconds(10), 120), new HeartPoint(TimeSpan.FromSeconds(4), 100), new HeartPoint(TimeSpan.FromSeconds(10.5), 121),
            new HeartPoint(TimeSpan.FromSeconds(12), BeatLimits.HighestHeart + 1), new HeartPoint(TimeSpan.FromSeconds(13), BeatLimits.LowestHeart - 1),
            new HeartPoint(TimeSpan.FromSeconds(-1), 90), new HeartPoint(TimeSpan.FromSeconds(20), 130),
        };
        var cadence = new[] { new CadencePoint(TimeSpan.FromSeconds(3), -2), new CadencePoint(TimeSpan.FromSeconds(6), 150), new CadencePoint(TimeSpan.FromSeconds(7), BeatLimits.Cadence + 1) };

        var session = SessionRecord.Build("beat-4", Run, T0, T0.AddMinutes(1), SessionEnd.Done, [], heart, cadence, [], 0);

        Assert.Equal(
            [new HeartPoint(TimeSpan.FromSeconds(4), 100), new HeartPoint(TimeSpan.FromSeconds(10), 120), new HeartPoint(TimeSpan.FromSeconds(20), 130)],
            session.Heart);
        Assert.Equal([new CadencePoint(TimeSpan.FromSeconds(6), 150)], session.Cadence);
        AssertReads(session);
    }

    [Fact]
    public void SetsAndMarksKeepToTheirLimits()
    {
        var sets = Enumerable.Range(0, BeatLimits.SetsDone + 25).Select(index => new SetDone(0, 1, 10, TimeSpan.FromSeconds(index))).ToList();
        var marks = Enumerable.Range(0, BeatLimits.EaseOffs + 5).Select(index => new EaseOffMark(TimeSpan.FromSeconds(index), EaseOffReason.AboveMaximum)).ToList();

        var session = SessionRecord.Build("beat-5", Strength, T0, T0.AddHours(1), SessionEnd.Done, sets, [], [], marks, BeatLimits.Metres + 9);

        Assert.Equal(BeatLimits.SetsDone, session.Sets.Count);
        Assert.Equal(BeatLimits.EaseOffs, session.EaseOffs.Count);
        Assert.Equal(BeatLimits.Metres, session.Metres);
        AssertReads(session);
    }

    [Fact]
    public void TheLongestSessionStillFitsOneMessage()
    {
        // Six hours of a reading every second in both series, every set and mark the contract allows, every number at its
        // widest: thinned, it is one message under the budget, and Constitution reads it back whole.
        var seconds = (int)BeatLimits.Session.TotalSeconds;
        var heart = Enumerable.Range(0, seconds + 1).Select(second => new HeartPoint(TimeSpan.FromSeconds(second), BeatLimits.HighestHeart)).ToList();
        var cadence = Enumerable.Range(0, seconds + 1).Select(second => new CadencePoint(TimeSpan.FromSeconds(second), BeatLimits.Cadence)).ToList();
        var sets = Enumerable.Range(0, BeatLimits.SetsDone).Select(index => new SetDone(BeatLimits.Exercises - 1, BeatLimits.Sets, BeatLimits.Reps, TimeSpan.FromSeconds(seconds - BeatLimits.SetsDone + index))).ToList();
        var marks = Enumerable.Range(0, BeatLimits.EaseOffs).Select(index => new EaseOffMark(TimeSpan.FromSeconds(seconds - BeatLimits.EaseOffs + index), EaseOffReason.NotRecovering)).ToList();
        var id = SessionRecord.NewId(Guid.Empty);

        var session = SessionRecord.Build(id, Strength, T0, T0 + BeatLimits.Session, SessionEnd.Stopped, sets, heart, cadence, marks, BeatLimits.Metres);
        var bytes = BeatCodec.Encode(session);

        Assert.Equal(BeatLimits.SeriesPoints, session.Heart.Count);
        Assert.Equal(BeatLimits.SeriesPoints, session.Cadence.Count);
        Assert.True(bytes.Length <= BeatLimits.MaxBytes, $"The longest session encodes to {bytes.Length} bytes.");
        AssertReads(session);
    }

    private static void AssertReads(BeatSession session)
    {
        var read = BeatCodec.Decode(session.Path, BeatCodec.Encode(session));
        Assert.Equal(session, read.Message);
    }
}
