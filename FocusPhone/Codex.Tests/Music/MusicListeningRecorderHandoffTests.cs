using Codex.Domain.Music;
using Xunit;

namespace Codex.Tests.Music;

/// <summary>
/// A play that moves between the phone and the watch is counted by the device that finishes or leaves it (P14 C2, A20): the
/// phone drops a play it hands to the wrist, without taking the paused item it leaves behind for a new play, and tracks a
/// play it takes up from the wrist from where it was.
/// </summary>
public class MusicListeningRecorderHandoffTests
{
    private static readonly DateTimeOffset At = new(2026, 11, 28, 20, 0, 0, TimeSpan.Zero);

    private static Track Song(string id) =>
        new(id, "Title " + id, "The Juniper Trio", "Low Country", "The Juniper Trio", 1, 1, "Folk", TimeSpan.FromMinutes(4));

    private static MusicListeningRecorder Recorder() => new(() => At);

    private static TimeSpan Minutes(double minutes) => TimeSpan.FromMinutes(minutes);

    [Fact]
    public void AHandedOverPlayIsNotCountedHere()
    {
        var recorder = Recorder();
        recorder.BeginSelection([Song("a"), Song("b")], 0, PlaybackLaunch.Album, id => false);
        recorder.Observe("a", Minutes(1), Minutes(4));

        recorder.HandOver("a");
        var paused = Enumerable.Range(0, 5).SelectMany(tick => recorder.Observe("a", Minutes(1), Minutes(4))).ToList();
        var stopped = recorder.Stop();

        Assert.Empty(paused);
        Assert.Empty(stopped);
    }

    [Fact]
    public void AfterAHandOverTheNextTrackCountsAsUsual()
    {
        var recorder = Recorder();
        recorder.BeginSelection([Song("a"), Song("b")], 0, PlaybackLaunch.Album, id => false);
        recorder.Observe("a", Minutes(1), Minutes(4));
        recorder.HandOver("a");
        recorder.Observe("a", Minutes(1), Minutes(4));

        var leaving = recorder.Observe("b", TimeSpan.Zero, Minutes(4));
        recorder.Observe("b", Minutes(3.95), Minutes(4));
        var events = recorder.Stop();

        Assert.Empty(leaving);
        Assert.All(events, listening => Assert.Equal("b", listening.TrackId));
        Assert.Contains(ListeningSignal.Completed, events.Select(listening => listening.Signal));
    }

    [Fact]
    public void AHandOverOfAnotherTrackLeavesThePlayAlone()
    {
        var recorder = Recorder();
        recorder.BeginSelection([Song("a")], 0, PlaybackLaunch.Album, id => false);
        recorder.Observe("a", Minutes(3.95), Minutes(4));

        recorder.HandOver("z");

        Assert.Contains(ListeningSignal.Completed, recorder.Stop().Select(listening => listening.Signal));
    }

    [Fact]
    public void ANewSelectionClearsAHandOver()
    {
        var recorder = Recorder();
        recorder.BeginSelection([Song("a")], 0, PlaybackLaunch.Album, id => false);
        recorder.HandOver("a");

        recorder.BeginSelection([Song("a")], 0, PlaybackLaunch.Album, id => false);
        recorder.Observe("a", Minutes(3.95), Minutes(4));

        Assert.Contains(ListeningSignal.Completed, recorder.Stop().Select(listening => listening.Signal));
    }

    [Fact]
    public void ATakenOverPlayIsCountedFromWhereItWas()
    {
        var recorder = Recorder();

        var carried = recorder.TakeOver([Song("a"), Song("b")], 0, Minutes(3.5), PlaybackLaunch.Shuffle);
        recorder.Observe("a", Minutes(3.95), Minutes(4));
        var events = recorder.Observe("b", TimeSpan.Zero, Minutes(4));

        Assert.Empty(carried);
        var signals = events.Select(listening => listening.Signal).ToList();
        Assert.Equal([ListeningSignal.PlayedFromShuffle, ListeningSignal.Completed], signals);
        Assert.DoesNotContain(ListeningSignal.Replayed, signals);
        Assert.All(events, listening => Assert.Equal("a", listening.TrackId));
    }

    [Fact]
    public void ATakenOverPlayLeftAtOnceIsNoSkip()
    {
        // It was already three and a half minutes in: leaving it a moment later is not a skip.
        var recorder = Recorder();
        recorder.TakeOver([Song("a")], 0, Minutes(3.5), PlaybackLaunch.Album);

        var events = recorder.Stop();

        Assert.DoesNotContain(ListeningSignal.Skipped, events.Select(listening => listening.Signal));
    }

    [Fact]
    public void TakingOverFinalizesWhatWasInFlightInItsOwnSitting()
    {
        var recorder = Recorder();
        recorder.BeginSelection([Song("a")], 0, PlaybackLaunch.Album, id => false);
        recorder.Observe("a", Minutes(3.95), Minutes(4));

        var carried = recorder.TakeOver([Song("b")], 0, Minutes(1), PlaybackLaunch.Album);
        recorder.Observe("b", Minutes(3.95), Minutes(4));
        var taken = recorder.Stop();

        Assert.All(carried, listening => Assert.Equal("a", listening.TrackId));
        Assert.NotEmpty(carried);
        Assert.NotEqual(carried[0].SessionId, taken[0].SessionId);
    }

    [Fact]
    public void WithLearningOffNothingIsCounted()
    {
        var recorder = Recorder();
        recorder.LearningEnabled = false;

        Assert.Empty(recorder.TakeOver([Song("a")], 0, Minutes(1), PlaybackLaunch.Album));
        recorder.Observe("a", Minutes(3.95), Minutes(4));
        Assert.Empty(recorder.Stop());
    }
}
