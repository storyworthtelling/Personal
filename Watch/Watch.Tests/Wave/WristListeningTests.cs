using Watch.Domain.Wave;
using static Watch.Tests.Wave.WaveFixtures;

namespace Watch.Tests.Wave;

/// <summary>
/// Listening counted for what the watch played (A18, W-6.1.8): one launch signal a play (a queue is an album launch), a replay
/// when it finished earlier in the sitting, completed past nine tenths or off the end, skipped before a fifth; episodes not
/// counted; a play handed to the phone dropped, since the phone counts it (C2's ListeningOnce).
/// </summary>
public class WristListeningTests
{
    private static readonly TimeZoneInfo Zone = TimeZoneInfo.CreateCustomTimeZone("Wave test", TimeSpan.FromHours(-5), "Wave test", "Wave test");

    private static WristListening Recorder()
    {
        var count = 0;
        return new WristListening(() => $"sit-{++count}");
    }

    private static IReadOnlyList<WaveHeard> Play(WristListening listening, string track, double seconds, double length = 200, DateTimeOffset? at = null, bool ended = false)
    {
        var start = at ?? T0;
        listening.Began(track, TimeSpan.FromSeconds(length), start);
        listening.At(TimeSpan.FromSeconds(seconds), start.AddSeconds(seconds));
        return listening.Left(start.AddSeconds(seconds), Zone, ended);
    }

    [Fact]
    public void APlayToTheEndIsCompleted()
    {
        var heard = Play(Recorder(), FieldNotes, 199, ended: true);

        Assert.Equal([WaveSignal.FromAlbum, WaveSignal.Completed], heard.Select(entry => entry.Signal));
        Assert.All(heard, entry => Assert.Equal(FieldNotes, entry.Track));
    }

    [Fact]
    public void NineTenthsIsCompleted()
    {
        Assert.Contains(Play(Recorder(), FieldNotes, 181), entry => entry.Signal == WaveSignal.Completed);
    }

    [Fact]
    public void LeftEarlyIsSkipped()
    {
        Assert.Equal([WaveSignal.FromAlbum, WaveSignal.Skipped], Play(Recorder(), FieldNotes, 30).Select(entry => entry.Signal));
    }

    [Fact]
    public void LeftHalfwayIsTheLaunchAlone()
    {
        Assert.Equal([WaveSignal.FromAlbum], Play(Recorder(), FieldNotes, 100).Select(entry => entry.Signal));
    }

    [Fact]
    public void NearTheEndIsTheEnd()
    {
        // Within two seconds of the end, as Score's recorder reads it, though short of nine tenths.
        Assert.Contains(Play(Recorder(), FieldNotes, 8.5, length: 10), entry => entry.Signal == WaveSignal.Completed);
    }

    [Fact]
    public void PlayedAgainInTheSittingIsAReplay()
    {
        var listening = Recorder();
        Play(listening, FieldNotes, 199, ended: true);

        var again = Play(listening, FieldNotes, 50, at: T0.AddMinutes(4));

        Assert.Contains(again, entry => entry.Signal == WaveSignal.Replayed);
    }

    [Fact]
    public void ANewSittingForgetsWhatFinished()
    {
        var listening = Recorder();
        var first = Play(listening, FieldNotes, 199, ended: true);

        var later = Play(listening, FieldNotes, 50, at: T0.AddHours(2));

        Assert.DoesNotContain(later, entry => entry.Signal == WaveSignal.Replayed);
        Assert.NotEqual(first[0].Session, later[0].Session);
    }

    [Fact]
    public void PlaysCloseTogetherShareASitting()
    {
        var listening = Recorder();
        var first = Play(listening, FieldNotes, 199, ended: true);
        var second = Play(listening, LowTide, 100, at: T0.AddMinutes(20));

        Assert.Equal(first[0].Session, second[0].Session);
        Assert.Equal(30, WristListening.SittingGap.TotalMinutes);
    }

    [Fact]
    public void TheHourIsTheOwnersOwn()
    {
        // 16:20 at UTC is 11:20 five hours west.
        Assert.All(Play(Recorder(), FieldNotes, 30), entry => Assert.Equal(11, entry.Hour));
    }

    [Fact]
    public void TheMomentIsWhenItWasLeft()
    {
        Assert.All(Play(Recorder(), FieldNotes, 30), entry => Assert.Equal(T0.AddSeconds(30), entry.At));
    }

    [Fact]
    public void AnEpisodeIsNotCounted()
    {
        Assert.Empty(Play(Recorder(), Episode42, 3000, length: 3120, ended: true));
    }

    [Fact]
    public void APlayHandedToThePhoneIsDropped()
    {
        var listening = Recorder();
        listening.Began(FieldNotes, TimeSpan.FromSeconds(200), T0);
        listening.At(TimeSpan.FromSeconds(120), T0.AddSeconds(120));

        listening.Drop();

        Assert.Empty(listening.Left(T0.AddSeconds(121), Zone));
    }

    [Fact]
    public void LeavingWithNothingBegunIsNothing()
    {
        Assert.Empty(Recorder().Left(T0, Zone));
    }

    [Fact]
    public void APlayIsLeftOnce()
    {
        var listening = Recorder();
        Play(listening, FieldNotes, 30);

        Assert.Empty(listening.Left(T0.AddSeconds(40), Zone));
    }

    [Fact]
    public void BeginningAnotherLeavesTheFirst()
    {
        // Callers leave a play before beginning the next; one that doesn't loses nothing: the first is left as it stood.
        var listening = Recorder();
        listening.Began(FieldNotes, TimeSpan.FromSeconds(200), T0);
        listening.At(TimeSpan.FromSeconds(10), T0.AddSeconds(10));
        listening.Began(LowTide, TimeSpan.FromSeconds(251), T0.AddSeconds(10));
        listening.At(TimeSpan.FromSeconds(240), T0.AddSeconds(250));

        var heard = listening.Left(T0.AddSeconds(250), Zone);

        Assert.Equal([FieldNotes, FieldNotes, LowTide, LowTide], heard.Select(entry => entry.Track));
        Assert.Equal([WaveSignal.FromAlbum, WaveSignal.Skipped, WaveSignal.FromAlbum, WaveSignal.Completed], heard.Select(entry => entry.Signal));
    }

    [Fact]
    public void TheThresholdsAreScoresOwn()
    {
        // Score's SignalDeriver and MusicListeningRecorder; Codex.Tests holds the two equal by their source.
        Assert.Equal(0.9, WristListening.CompletionFraction);
        Assert.Equal(0.2, WristListening.SkipFraction);
        Assert.Equal(TimeSpan.FromSeconds(2), WristListening.EndWindow);
    }

    [Fact]
    public void TheSittingsNameIsTheWristsOwn()
    {
        Assert.All(Play(Recorder(), FieldNotes, 30), entry => Assert.True(WaveIds.IsAct(entry.Session), entry.Session));
    }
}

/// <summary>What the watch heard, waiting to be told to Score in batches of at most a hundred that keep their names until kept.</summary>
public class SignalBatchesTests
{
    private static WaveHeard Heard(int minute) => new(FieldNotes, WaveSignal.Completed, 11, "sit-1", T0.AddMinutes(minute));

    private static SignalBatches Batches()
    {
        var count = 0;
        return new SignalBatches(() => $"heard-{++count}");
    }

    [Fact]
    public void NothingWaitingIsNoBatch() => Assert.Null(Batches().Next());

    [Fact]
    public void WhatWasHeardIsOneBatch()
    {
        var batches = Batches();
        batches.Add([Heard(1), Heard(2)]);

        var batch = batches.Next();

        Assert.Equal("heard-1", batch!.Id);
        Assert.Equal([Heard(1), Heard(2)], batch.Heard);
    }

    [Fact]
    public void ABatchKeepsItsNameUntilKept()
    {
        var batches = Batches();
        batches.Add([Heard(1)]);
        var first = batches.Next();
        batches.Add([Heard(2)]);

        var again = batches.Next();

        Assert.Equal(first!.Id, again!.Id);
        Assert.Equal([Heard(1)], again.Heard);
    }

    [Fact]
    public void AKeptBatchGoes()
    {
        var batches = Batches();
        batches.Add([Heard(1)]);
        var first = batches.Next()!;
        batches.Add([Heard(2)]);

        batches.Kept(new SignalsKept(first.Id, 1));
        var next = batches.Next();

        Assert.Equal("heard-2", next!.Id);
        Assert.Equal([Heard(2)], next.Heard);
        Assert.Equal(1, batches.Waiting);
    }

    [Fact]
    public void ABatchNotSentIsNotKept()
    {
        var batches = Batches();
        batches.Add([Heard(1)]);

        batches.Kept(new SignalsKept("heard-9", 1));

        Assert.Equal(1, batches.Waiting);
    }

    [Fact]
    public void ABatchIsAtMostTheWiresHundred()
    {
        var batches = Batches();
        batches.Add(Enumerable.Range(0, 130).Select(Heard));

        Assert.Equal(WaveLimits.Signals, batches.Next()!.Heard.Count);
    }

    [Fact]
    public void PastTheMostTheOldestGo()
    {
        var batches = Batches();
        batches.Add(Enumerable.Range(0, SignalBatches.Most + 20).Select(Heard));

        Assert.Equal(SignalBatches.Most, batches.Waiting);
        Assert.Equal(T0.AddMinutes(20), batches.Next()!.Heard[0].At);
        Assert.Equal(500, SignalBatches.Most);
    }

    [Fact]
    public void ABatchsNameIsAWristsName()
    {
        var batches = Batches();
        batches.Add([Heard(1)]);

        Assert.True(WaveIds.IsAct(batches.Next()!.Id));
    }
}
