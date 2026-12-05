using Codex.Domain.Audio;
using Codex.Domain.Music;
using Codex.Infrastructure.Wave;
using Watch.Domain;
using Watch.Domain.Wave;
using Watch.Domain.Wave.Sources;
using Xunit;
using static Codex.Tests.Wave.ScoreFixtures;

namespace Codex.Tests.Wave;

/// <summary>
/// Score's listener's decisions (P14 C2), in the shape Post's gave Dash: each message from the wrist is an answer from
/// Score's stores and rules, or a plan for the head to carry out, and each store is read only for a message that needs it.
/// </summary>
public class WaveInboxTests
{
    private static readonly PlayerState Playing = new(FieldNotesFile, TimeSpan.FromSeconds(90), TimeSpan.FromSeconds(222), true, 1.0f, 60);

    private static ScoreReads Reads(PlayerState? player = null, QueueEdit? held = null) => new(
        Library,
        medium => medium == WaveMedium.Music ? [FieldNotesFile, LowTideFile] : ["lf-42"],
        medium => held,
        () => [],
        () => player,
        () => new PlaybackSettingsSnapshot(new PlaybackSettings(1.2f, true), []),
        () => new EqualizerSettings(true, [100, -100]));

    // Reads that must not be made: each throws, so a message that reads what it does not need fails the test.
    private static ScoreReads Untouched() => new(
        () => throw new InvalidOperationException("library read"),
        medium => throw new InvalidOperationException("queue read"),
        medium => throw new InvalidOperationException("edit read"),
        () => throw new InvalidOperationException("progress read"),
        () => throw new InvalidOperationException("player read"),
        () => throw new InvalidOperationException("settings read"),
        () => throw new InvalidOperationException("equalizer read"));

    private static readonly WaveConditions On = new(T0, LearningEnabled: true);

    private static WaveTurn Turn(WaveMessage message, ScoreReads? reads = null, PositionBook? positions = null, RemoteBook? remotes = null,
        WaveConditions? conditions = null, Func<ArtAsk, WaveLibrary, string?>? art = null) =>
        WaveInbox.Turn(message, reads ?? Reads(), positions ?? new PositionBook(), remotes ?? new RemoteBook(), art ?? ((ask, library) => null), conditions ?? On);

    [Fact]
    public void ALibraryAskIsAnsweredWithItsPage()
    {
        var answer = Assert.IsType<WaveAnswer>(Turn(new LibraryAsk(LibraryPart.Tracks, 0)));

        Assert.Equal(WatchIdentity.WaveLibraryPath, answer.Path);
        Assert.Equal((WaveOutcome.Answered, 4), (answer.Outcome, answer.Count));
        Assert.IsType<LibraryTracks>(answer.Reply);
    }

    [Fact]
    public void APagePastTheLastIsUnknown()
    {
        Assert.Equal(new WaveNoTurn(WatchIdentity.WaveLibraryPath, WaveOutcome.Unknown), Turn(new LibraryAsk(LibraryPart.Episodes, 4)));
    }

    [Fact]
    public void AQueueAskIsAnsweredWithScoresQueueAndANewEditIsKept()
    {
        var turn = Assert.IsType<QueueTurn>(Turn(new QueueAsk(WaveMedium.Music)));

        Assert.Equal(WaveMedium.Music, turn.Medium);
        Assert.Equal([WaveIds.Track(FieldNotesFile), WaveIds.Track(LowTideFile)], turn.Reply.Items.Select(item => item.Id));
        Assert.True(turn.KeepEdit);
        Assert.Null(turn.Order);
        Assert.Empty(turn.Resumes);
    }

    [Fact]
    public void AQueueAskOverTheHeldEditKeepsNothingNew()
    {
        var held = new QueueEdit(3, WaveSide.Watch, T0.AddMinutes(-5), [FieldNotesFile, LowTideFile]);

        var turn = Assert.IsType<QueueTurn>(Turn(new QueueAsk(WaveMedium.Music), Reads(held: held)));

        Assert.False(turn.KeepEdit);
        Assert.Equal(3, turn.Reply.Revision);
    }

    [Fact]
    public void AWristQueueIsMergedWrittenAndAnswered()
    {
        var held = new QueueEdit(3, WaveSide.Phone, T0.AddMinutes(-5), [FieldNotesFile, LowTideFile]);
        var wrist = new WaveQueue(WaveMedium.Music, [new QueueEntry(WaveIds.Track(LowTideFile), TimeSpan.FromSeconds(30), T0)], 4, WaveSide.Watch, T0);

        var turn = Assert.IsType<QueueTurn>(Turn(wrist, Reads(held: held)));

        Assert.Equal([LowTideFile], turn.Order);
        Assert.True(turn.KeepEdit);
        Assert.Equal(4, turn.Reply.Revision);
        Assert.Equal([new ResumePoint(LowTideFile, TimeSpan.FromSeconds(30), T0)], turn.Resumes);
    }

    [Fact]
    public void APositionAskIsAnsweredFromThePlayer()
    {
        var positions = new PositionBook();

        var answer = Assert.IsType<WaveAnswer>(Turn(new PositionAsk(), Reads(Playing), positions));

        var position = Assert.IsType<WavePosition>(answer.Reply);
        Assert.Equal(WaveIds.Track(FieldNotesFile), position.Now!.Item);
        Assert.Equal(position, positions.Held);
    }

    [Fact]
    public void AWristPositionIsHeldAndNotAnswered()
    {
        var positions = new PositionBook();
        var wrist = new WavePosition(new NowPlaying(WaveSide.Watch, WaveMedium.Music, WaveIds.Track(LowTideFile), TimeSpan.FromSeconds(5), true, 1000, 20), 4, T0);

        var turn = Turn(wrist, Untouched(), positions);

        Assert.Equal(new WaveNoTurn(WatchIdentity.WavePositionPath, WaveOutcome.Merged), turn);
        Assert.Equal(wrist, positions.Held);
    }

    [Fact]
    public void AControlIsPlannedAndThenBooked()
    {
        var remotes = new RemoteBook();

        var turn = Assert.IsType<RemoteTurn>(Turn(new WaveRemote("ctl-9", RemoteCommand.Pause), Reads(Playing), remotes: remotes));

        Assert.Equal(new ActOnPlayer(PlayerAct.Pause), turn.Plan);
        Assert.Equal(new RemoteDone("ctl-9", RemoteOutcome.Done), WaveInbox.Carried(turn, went: true, remotes));
        Assert.Equal(RemoteOutcome.Done, remotes.Heard("ctl-9"));
    }

    [Fact]
    public void AControlThatCouldNotBeCarriedOutFailed()
    {
        var remotes = new RemoteBook();
        var turn = Assert.IsType<RemoteTurn>(Turn(new WaveRemote("ctl-9", RemoteCommand.Pause), Reads(Playing), remotes: remotes));

        Assert.Equal(new RemoteDone("ctl-9", RemoteOutcome.Failed), WaveInbox.Carried(turn, went: false, remotes));
    }

    [Fact]
    public void AControlWithNothingToActOnIsAnsweredAsPlanned()
    {
        var remotes = new RemoteBook();
        var turn = Assert.IsType<RemoteTurn>(Turn(new WaveRemote("ctl-9", RemoteCommand.Pause), Reads(), remotes: remotes));

        Assert.Equal(new RemoteAnswer(RemoteOutcome.Nothing), turn.Plan);
        Assert.Equal(new RemoteDone("ctl-9", RemoteOutcome.Nothing), WaveInbox.Carried(turn, went: false, remotes));
    }

    [Fact]
    public void AControlHeardAgainIsAnsweredFromTheBookAndNotDoneTwice()
    {
        var remotes = new RemoteBook();
        remotes.Done("ctl-9", RemoteOutcome.Done);

        var answer = Assert.IsType<WaveAnswer>(Turn(new WaveRemote("ctl-9", RemoteCommand.Next), Untouched(), remotes: remotes));

        Assert.Equal(new RemoteDone("ctl-9", RemoteOutcome.Done), answer.Reply);
    }

    [Fact]
    public void SignalsAreTakenWhileGeniusIsOn()
    {
        var signals = new WaveSignals("heard-1", [new WaveHeard(WaveIds.Track(FieldNotesFile), WaveSignal.Completed, 7, "sitting-1", T0)]);

        var turn = Assert.IsType<SignalsTurn>(Turn(signals));

        Assert.Equal(signals, turn.Signals);
        Assert.Single(turn.Events);
    }

    [Fact]
    public void WithGeniusOffNothingTheWristHeardIsKept()
    {
        var signals = new WaveSignals("heard-1", [new WaveHeard(WaveIds.Track(FieldNotesFile), WaveSignal.Completed, 7, "sitting-1", T0)]);

        var answer = Assert.IsType<WaveAnswer>(Turn(signals, Untouched(), conditions: On with { LearningEnabled = false }));

        Assert.Equal(new SignalsKept("heard-1", 0), answer.Reply);
    }

    [Fact]
    public void TheSettingsAskIsAnswered()
    {
        var answer = Assert.IsType<WaveAnswer>(Turn(new SettingsAsk()));

        var settings = Assert.IsType<WaveSettings>(answer.Reply);
        Assert.Equal((1200, true, true), (settings.Rate, settings.SkipSilence, settings.Equalizer));
    }

    [Fact]
    public void AnArtAskWithAPictureIsATurnAndWithoutOneIsUnknown()
    {
        var ask = new ArtAsk(WaveIds.Track(FieldNotesFile));

        Assert.Equal(new ArtTurn(ask, "/data/art/low-country.jpg"), Turn(ask, art: (asked, library) => ArtRelay.PictureFor(asked, library, key => null, feed => null)));
        Assert.Equal(new WaveNoTurn(WatchIdentity.WaveArtPath, WaveOutcome.Unknown), Turn(ask));
    }

    [Fact]
    public void TheWatchsHalfArrivingAtThePhoneIsLeftAlone()
    {
        WaveMessage[] wristOnly =
        [
            new LibraryTracks(0, 1, WaveIds.Edition("x"), []),
            new RemoteDone("ctl-1", RemoteOutcome.Done),
            new SignalsKept("heard-1", 1),
            new WaveSettings(1000, false, [], false, []),
            new WaveArt(WaveIds.Track(FieldNotesFile), [0xFF, 0xD8, 0xFF]),
        ];

        Assert.All(wristOnly, message => Assert.Equal(new WaveNoTurn(message.Path, null), Turn(message, Untouched())));
    }

    [Fact]
    public void TheSourceAskIsAlwaysAnswered()
    {
        Assert.IsType<TrackSource>(WaveInbox.Source(new SourceAsk(WaveIds.Track(FieldNotesFile)), Library));
        Assert.Equal(new NoSource(WaveIds.Track("1Nowhere"), SourceRefusal.Unknown), WaveInbox.Source(new SourceAsk(WaveIds.Track("1Nowhere")), Library));
    }
}
