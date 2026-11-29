using Watch.Domain.Wave;
using static Watch.Tests.Wave.WaveFixtures;

namespace Watch.Tests.Wave;

/// <summary>
/// What the wrist holds of playback (P14 C3): the phone's latest answer as the phone's state, heard by the watch's own clock;
/// the two queues merged with the phone's; and the run of reports, so the watch's own reports follow the newest either side made.
/// </summary>
public class HeldPlaybackTests
{
    private static WavePosition PhoneReport(long seq, bool playing = true) =>
        new(new NowPlaying(WaveSide.Phone, WaveMedium.Music, FieldNotes, TimeSpan.FromSeconds(60), playing, 1000, 50), seq, T0);

    [Fact]
    public void NothingHeardIsNothing()
    {
        var phone = new HeldPlayback().Phone(T0);

        Assert.False(phone.Heard);
        Assert.Null(phone.Now);
    }

    [Fact]
    public void ThePhonesReportIsHeldWithWhenItWasHeard()
    {
        var held = new HeldPlayback();
        Assert.True(held.Heard(PhoneReport(4), T0));

        var phone = held.Phone(T0.AddSeconds(12));

        Assert.True(phone.Heard);
        Assert.Equal(FieldNotes, phone.Now!.Item);
        Assert.Equal(TimeSpan.FromSeconds(12), phone.HeardAgo);
    }

    [Fact]
    public void ThePhonesLatestAnswerIsItsState()
    {
        // A phone that restarted counts its run again from one; its answer is still what it plays.
        var held = new HeldPlayback();
        held.Heard(PhoneReport(9), T0);
        held.Heard(PhoneReport(1, playing: false), T0.AddSeconds(5));

        Assert.False(held.Phone(T0.AddSeconds(5)).Now!.Playing);
    }

    [Fact]
    public void ThePhoneSayingNothingPlaysIsHeld()
    {
        var held = new HeldPlayback();
        held.Heard(PhoneReport(4), T0);
        held.Heard(new WavePosition(null, 5, T0), T0.AddSeconds(1));

        var phone = held.Phone(T0.AddSeconds(1));
        Assert.True(phone.Heard);
        Assert.Null(phone.Now);
    }

    [Fact]
    public void AReportNamingTheWatchIsNotThePhones()
    {
        var held = new HeldPlayback();
        var watch = new WavePosition(new NowPlaying(WaveSide.Watch, WaveMedium.Music, FieldNotes, TimeSpan.Zero, true, 1000, 50), 3, T0);

        Assert.False(held.Heard(watch, T0));
        Assert.False(held.Phone(T0).Heard);
    }

    [Fact]
    public void TheWatchsReportFollowsTheNewestHeard()
    {
        var held = new HeldPlayback();
        held.Heard(PhoneReport(7), T0);
        var now = new NowPlaying(WaveSide.Watch, WaveMedium.Music, FieldNotes, TimeSpan.FromSeconds(3), true, 1000, 50);

        var first = held.Report(now, T0.AddSeconds(1));
        var second = held.Report(now, T0.AddSeconds(2));

        Assert.Equal(8, first.Seq);
        Assert.Equal(9, second.Seq);
        Assert.Equal(now, first.Now);
        Assert.Equal(T0.AddSeconds(1), first.At);
    }

    [Fact]
    public void TheWatchsFirstReportIsTheRunsFirst()
    {
        Assert.Equal(1, new HeldPlayback().Report(null, T0).Seq);
    }

    [Fact]
    public void TheWatchsReportDoesntReplaceThePhones()
    {
        var held = new HeldPlayback();
        held.Heard(PhoneReport(7), T0);
        held.Report(null, T0.AddSeconds(1));

        Assert.Equal(FieldNotes, held.Phone(T0.AddSeconds(1)).Now!.Item);
    }

    [Fact]
    public void AnOlderPhoneReportDoesntSetTheRunBack()
    {
        var held = new HeldPlayback();
        held.Heard(PhoneReport(7), T0);
        held.Heard(PhoneReport(2), T0.AddSeconds(1));

        Assert.Equal(8, held.Report(null, T0.AddSeconds(2)).Seq);
    }

    // ---- the queues ----

    [Fact]
    public void NoQueueHeardIsEmpty()
    {
        Assert.Empty(new HeldPlayback().Queue(WaveMedium.Music).Items);
        Assert.Equal(WaveMedium.Podcast, new HeldPlayback().Queue(WaveMedium.Podcast).Medium);
    }

    [Fact]
    public void AQueueHeardIsMerged()
    {
        var held = new HeldPlayback();
        held.Heard(MusicQueue);
        var later = QueueMerge.Edit(MusicQueue, [LowTide, FieldNotes], WaveSide.Phone, T0.AddMinutes(1));

        var merged = held.Heard(later);

        Assert.Equal([LowTide, FieldNotes], merged.Items.Select(item => item.Id));
        Assert.Equal(merged, held.Queue(WaveMedium.Music));
        Assert.Empty(held.Queue(WaveMedium.Podcast).Items);
    }

    [Fact]
    public void AnOlderQueueChangesNothing()
    {
        var held = new HeldPlayback();
        var later = QueueMerge.Edit(MusicQueue, [LowTide], WaveSide.Phone, T0.AddMinutes(1));
        held.Heard(later);

        held.Heard(MusicQueue);

        Assert.Equal([LowTide], held.Queue(WaveMedium.Music).Items.Select(item => item.Id));
    }

    [Fact]
    public void AResumePointIsKeptWithoutAnEdit()
    {
        var held = new HeldPlayback();
        held.Heard(MusicQueue);

        var resumed = held.Resumed(WaveMedium.Music, LowTide, TimeSpan.FromSeconds(31), T0.AddMinutes(2));

        Assert.Equal(MusicQueue.Revision, resumed.Revision);
        Assert.Equal(TimeSpan.FromSeconds(31), resumed.Items.Single(item => item.Id == LowTide).Resume);
        Assert.Equal(resumed, held.Queue(WaveMedium.Music));
    }
}
