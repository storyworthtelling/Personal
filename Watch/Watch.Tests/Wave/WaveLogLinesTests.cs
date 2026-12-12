using System.Text.RegularExpressions;
using Watch.Domain;
using Watch.Domain.Updates;
using Watch.Domain.Wave;
using Watch.Domain.Wave.Sources;
using static Watch.Tests.Wave.WaveFixtures;

namespace Watch.Tests.Wave;

/// <summary>
/// Wave's log lines say the contract and the outcome only, never the payload (plan §2.5, §5): no title, no name, no id.
/// Every message is run through every line with words in it that must not come out.
/// </summary>
public class WaveLogLinesTests
{
    private const string SentinelTitle = "Juniper Sentinel";
    private const string SentinelName = "Robin Sentinel";

    private static readonly WaveMessage[] Sentinels =
    [
        new LibraryTracks(0, 1, Edition, [Owned with { Title = SentinelTitle, Artist = SentinelName }]),
        new LibraryPlaylists(0, 1, Edition, [new WavePlaylist(RoadTrip, SentinelTitle, [FieldNotes])]),
        new LibraryEpisodes(0, 1, Edition, [Episode with { Title = SentinelTitle, ShowTitle = SentinelName }]),
        MusicQueue,
        Messages["playing"],
        Messages["play an item"],
        Messages["signals"],
        Messages["settings"],
        Messages["art"],
    ];

    private static readonly Regex Shape = new(
        @"^(CONTRACT wave/[a-z]+: (received v\d+|refused v\d+, newer than (Score|Wave) reads|refused, unreadable|sent v\d+|not sent, [A-Za-z][A-Za-z0-9]*)|WAVE wave/[a-z]+: [A-Za-z]+( \d+)?)$");

    [Fact]
    public void TheSourceLinesSayContractAndOutcomeOnly()
    {
        // P14 C2: a source's line names the contract and the outcome; never the file, the address or the item.
        const string File = "1SentinelFileIdForTheTests";
        const string Address = "https://sentinel.example.com/episode-42.mp3";
        SourceMessage[] sources =
        [
            new SourceAsk(FieldNotes),
            new TrackSource(FieldNotes, File, TimeSpan.Zero, TimeSpan.Zero),
            new EpisodeSource(Episode42, Address),
            new NoSource(HarborLights, SourceRefusal.Phone),
        ];

        var lines = new List<string>();
        foreach (var message in sources)
        {
            var read = SourceCodec.Decode(message.Path, SourceCodec.Encode(message));
            Assert.True(read.Accepted, message.GetType().Name);
            foreach (var end in Enum.GetValues<WaveEnd>())
            {
                lines.Add(WaveLogLines.Receipt(message.Path, read, end));
            }
            lines.Add(WaveLogLines.Receipt(message.Path, SourceCodec.Decode(message.Path, [1, 2, 3]), WaveEnd.Score));
            lines.Add(WaveLogLines.Sent(message.Path));
            lines.Add(WaveLogLines.NotSent(message.Path, new InvalidOperationException($"{File} {Address}")));
            lines.Add(WaveLogLines.Outcome(message.Path, WaveOutcome.Answered, 1));
        }

        Assert.All(lines, line =>
        {
            Assert.DoesNotContain(File, line, StringComparison.Ordinal);
            Assert.DoesNotContain("sentinel", line, StringComparison.Ordinal);
            Assert.DoesNotContain(FieldNotes, line, StringComparison.Ordinal);
            Assert.DoesNotContain(Episode42, line, StringComparison.Ordinal);
            Assert.StartsWith("CONTRACT wave/source: ", line.Replace("WAVE wave/source: ", "CONTRACT wave/source: ", StringComparison.Ordinal), StringComparison.Ordinal);
            Assert.Matches(Shape, line);
        });
    }

    [Fact]
    public void TheLinesSayContractAndOutcomeOnly()
    {
        var lines = new List<string>();
        foreach (var message in Sentinels)
        {
            var read = WaveCodec.Decode(message.Path, WaveCodec.Encode(message));
            Assert.True(read.Accepted, message.GetType().Name);
            foreach (var end in Enum.GetValues<WaveEnd>())
            {
                lines.Add(WaveLogLines.Receipt(message.Path, read, end));
            }
            lines.Add(WaveLogLines.Sent(message.Path));
            lines.Add(WaveLogLines.NotSent(message.Path, new InvalidOperationException($"{SentinelTitle} {FieldNotes}")));
            foreach (var outcome in Enum.GetValues<WaveOutcome>())
            {
                lines.Add(WaveLogLines.Outcome(message.Path, outcome, 3));
            }
        }

        Assert.All(lines, line =>
        {
            Assert.DoesNotContain(SentinelTitle, line, StringComparison.Ordinal);
            Assert.DoesNotContain(SentinelName, line, StringComparison.Ordinal);
            Assert.DoesNotContain(FieldNotes, line, StringComparison.Ordinal);
            Assert.DoesNotContain(Edition, line, StringComparison.Ordinal);
            Assert.Matches(Shape, line);
        });
    }

    [Fact]
    public void AReceiptSaysTheContractAndVersion()
    {
        var read = WaveCodec.Decode(MusicQueue.Path, WaveCodec.Encode(MusicQueue));

        Assert.Equal("CONTRACT wave/queue: received v1", WaveLogLines.Receipt(WatchIdentity.WaveQueuePath, read, WaveEnd.Score));
    }

    [Fact]
    public void ANewerOneIsRefusedByVersion()
    {
        var read = ContractRead<WaveMessage>.Refused(ContractRefusal.Newer, 3);

        Assert.Equal("CONTRACT wave/remote: refused v3, newer than Wave reads", WaveLogLines.Receipt(WatchIdentity.WaveRemotePath, read, WaveEnd.Wave));
    }

    [Fact]
    public void AnUnreadableOneSaysSo()
    {
        var read = ContractRead<WaveMessage>.Refused(ContractRefusal.Unreadable, 0);

        Assert.Equal("CONTRACT wave/library: refused, unreadable", WaveLogLines.Receipt(WatchIdentity.WaveLibraryPath, read, WaveEnd.Score));
    }

    [Fact]
    public void ASendingSaysTheContract()
    {
        Assert.Equal("CONTRACT wave/position: sent v1", WaveLogLines.Sent(WatchIdentity.WavePositionPath));
    }

    [Fact]
    public void AFailureIsItsTypeOnly()
    {
        var line = WaveLogLines.NotSent(WatchIdentity.WaveSignalsPath, new TimeoutException($"{SentinelTitle} at {FieldNotes}"));

        Assert.Equal("CONTRACT wave/signals: not sent, TimeoutException", line);
    }

    [Fact]
    public void AnOutcomeIsAWordAndACount()
    {
        Assert.Equal("WAVE wave/art: Unfetched", WaveLogLines.Outcome(WatchIdentity.WaveArtPath, WaveOutcome.Unfetched));
        Assert.Equal("WAVE wave/settings: Unreached 4", WaveLogLines.Outcome(WatchIdentity.WaveSettingsPath, WaveOutcome.Unreached, 4));
    }

    [Fact]
    public void TheContractIsThePathWithoutItsSlash()
    {
        Assert.Equal(WatchIdentity.WavePaths.Select(path => path[1..]), WatchIdentity.WavePaths.Select(WaveLogLines.Contract));
    }

    [Theory]
    [InlineData(WatchIdentity.DashPeoplePath)]
    [InlineData(WatchIdentity.GoogleKeysPath)]
    [InlineData("Field Notes")]
    [InlineData("")]
    public void OnlyAWavePathIsAContract(string path)
    {
        Assert.Throws<ArgumentException>(() => WaveLogLines.Contract(path));
        Assert.Throws<ArgumentException>(() => WaveLogLines.Sent(path));
        Assert.Throws<ArgumentException>(() => WaveLogLines.Outcome(path, WaveOutcome.Answered));
    }

    // ---- the release C fix round, finding 1 ----

    private static readonly string[] EveryPathTheLinkSendsOn =
        [.. WatchIdentity.WavePaths, WatchIdentity.WaveSourcePath, WatchIdentity.WaveLogPath];

    [Fact]
    public void EveryPathTheLinkSendsOnHasLines()
    {
        // ScoreLink logs a send, a send that didn't go and an outcome on every path it delivers on, the log relay's
        // included: a line helper that throws there faults the whole send (the review's finding 1).
        Assert.All(EveryPathTheLinkSendsOn, path =>
        {
            Assert.Matches(Shape, WaveLogLines.Sent(path));
            Assert.Matches(Shape, WaveLogLines.NotSent(path, new TimeoutException()));
            Assert.All(Enum.GetValues<WaveOutcome>(), outcome => Assert.Matches(Shape, WaveLogLines.Outcome(path, outcome)));
        });
    }

    [Fact]
    public void TheLogSaysItsOwnVersion()
    {
        Assert.Equal("CONTRACT wave/log: sent v1", WaveLogLines.Sent(WatchIdentity.WaveLogPath));
    }

    [Fact]
    public void ARelayedLogIsNotHeldAgain()
    {
        // A line about sending the ring, held in the ring, would be sent again, so the relay would feed itself.
        Assert.False(WaveLogLines.HeldForScore(WatchIdentity.WaveLogPath));
        Assert.All([.. WatchIdentity.WavePaths, WatchIdentity.WaveSourcePath], (string path) => Assert.True(WaveLogLines.HeldForScore(path)));
    }

    // ---- the release C fix round, finding 8: the screens' poll is not the record ----

    [Fact]
    public void ThePollIsRoutine()
    {
        // Now playing asks for the queues, the position and the settings every five seconds while it is on screen.
        Assert.True(WavePoll.Is(new QueueAsk(WaveMedium.Music)));
        Assert.True(WavePoll.Is(new PositionAsk()));
        Assert.True(WavePoll.Is(new SettingsAsk()));
        Assert.True(WavePoll.Is(Messages["playing"]));
    }

    [Fact]
    public void WhatTheOwnerDidIsNotRoutine()
    {
        Assert.False(WavePoll.Is(MusicQueue));
        Assert.False(WavePoll.Is(Messages["play an item"]));
        Assert.False(WavePoll.Is(Messages["signals"]));
        Assert.False(WavePoll.Is(Messages["art"]));
        Assert.False(WavePoll.Is(new LibraryAsk(LibraryPart.Tracks, 0)));
    }

    [Fact]
    public void ThePollsAnswersAreRoutine()
    {
        Assert.True(WavePoll.Answers(MusicQueue));
        Assert.True(WavePoll.Answers(Messages["playing"]));
        Assert.True(WavePoll.Answers(Messages["settings"]));
        Assert.False(WavePoll.Answers(Messages["art"]));
        Assert.False(WavePoll.Answers(new RemoteDone("ctl-1", RemoteOutcome.Done)));
    }

    [Fact]
    public void AStepOverIsACountAlone()
    {
        // Phase 2, release 1: a run with the phone away went past what it couldn't play, and the weekly loop hears how many.
        Assert.Equal("WAVE phone away: stepped over 1 item it couldn’t play", WaveLogLines.SteppedOver(1));
        Assert.Equal("WAVE phone away: stepped over 3 items it couldn’t play", WaveLogLines.SteppedOver(3));
    }
}
