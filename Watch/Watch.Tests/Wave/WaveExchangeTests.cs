using Watch.Domain;
using Watch.Domain.Wave;
using static Watch.Tests.Wave.WaveFixtures;

namespace Watch.Tests.Wave;

/// <summary>
/// The wrist matches each of Score's answers to the ask waiting for it (P14 C3), as Dash does Post's: Score answers on the path
/// it was asked on, once (C2). A page by its part and number, a queue by its medium, a control and a batch by the wrist's own
/// name, a picture by its item; the watch's own position report is told, and nothing answers it.
/// </summary>
public class WaveExchangeTests
{
    public static TheoryData<string, string> Pairs => new()
    {
        { "tracks ask", "tracks" },
        { "episodes ask", "episodes" },
        { "queue ask", "podcast queue" },
        { "position ask", "playing" },
        { "play", "done" },
        { "signals", "kept" },
        { "settings ask", "settings" },
    };

    [Theory]
    [MemberData(nameof(Pairs))]
    public void AnAnswerIsForItsAsk(string ask, string answer)
    {
        var awaits = WaveExchange.Awaits(Messages[ask]);

        Assert.NotNull(awaits);
        Assert.Equal(awaits, WaveExchange.Answers(Messages[answer]));
    }

    [Fact]
    public void APictureIsForItsItem()
    {
        Assert.Equal(WaveExchange.Awaits(new ArtAsk(FieldNotes)), WaveExchange.Answers(new WaveArt(FieldNotes, Jpeg)));
        Assert.NotEqual(WaveExchange.Awaits(new ArtAsk(FieldNotes)), WaveExchange.Answers(new WaveArt(Episode42, Jpeg)));
    }

    [Fact]
    public void OnePageIsNotAnother()
    {
        var first = WaveExchange.Awaits(new LibraryAsk(LibraryPart.Tracks, 0));

        Assert.NotEqual(first, WaveExchange.Answers(new LibraryTracks(1, 3, Edition, [Owned])));
        Assert.NotEqual(first, WaveExchange.Answers(new LibraryEpisodes(0, 3, Edition, [Episode])));
        Assert.NotEqual(first, WaveExchange.Awaits(new LibraryAsk(LibraryPart.Playlists, 0)));
    }

    [Fact]
    public void OneQueueIsNotTheOther()
    {
        Assert.NotEqual(WaveExchange.Awaits(new QueueAsk(WaveMedium.Music)), WaveExchange.Answers(PodcastQueue));
        Assert.Equal(WaveExchange.Awaits(new QueueAsk(WaveMedium.Music)), WaveExchange.Answers(MusicQueue));
    }

    [Fact]
    public void TheWristsOwnEditIsAnsweredWithTheMergedQueue()
    {
        Assert.Equal(WaveExchange.Awaits(MusicQueue), WaveExchange.Answers(MusicQueue with { Revision = 9 }));
    }

    [Fact]
    public void OneControlIsNotAnother()
    {
        Assert.NotEqual(WaveExchange.Awaits(new WaveRemote("ctl-1", RemoteCommand.Pause)), WaveExchange.Answers(new RemoteDone("ctl-2", RemoteOutcome.Done)));
    }

    [Fact]
    public void TheWatchsOwnReportIsTold()
    {
        var report = new WavePosition(new NowPlaying(WaveSide.Watch, WaveMedium.Music, FieldNotes, TimeSpan.FromSeconds(9), true, 1000, 50), 4, T0);

        Assert.Null(WaveExchange.Awaits(report));
    }

    [Fact]
    public void AnAnswersPathIsItsAsks()
    {
        foreach (var (ask, _) in Pairs.Select(row => ((string)row[0], (string)row[1])))
        {
            Assert.Equal(Messages[ask].Path, WaveExchange.Awaits(Messages[ask])!.Value.Path);
        }
    }

    [Fact]
    public void AnAskIsNoAnswer()
    {
        Assert.Null(WaveExchange.Answers(new LibraryAsk(LibraryPart.Tracks, 0)));
        Assert.Null(WaveExchange.Answers(new PositionAsk()));
        Assert.Null(WaveExchange.Answers(new WaveRemote("ctl-1", RemoteCommand.Pause)));
    }

    [Fact]
    public void AControlWaitsLonger()
    {
        Assert.Equal(WaveWaits.RemoteAnswer, WaveExchange.WaitFor(new WaveRemote("ctl-1", RemoteCommand.Pause)));
        Assert.Equal(WaveWaits.Answer, WaveExchange.WaitFor(new PositionAsk()));
        Assert.Equal(WaveWaits.Answer, WaveExchange.WaitFor(new LibraryAsk(LibraryPart.Tracks, 4)));
        Assert.Equal(WatchIdentity.WaveRemotePath, WaveExchange.Awaits(new WaveRemote("ctl-1", RemoteCommand.Pause))!.Value.Path);
    }
}
