using Codex.Domain.Audio;
using Codex.Infrastructure.Wave;
using Watch.Domain.Wave;
using Xunit;
using static Codex.Tests.Wave.ScoreFixtures;

namespace Codex.Tests.Wave;

/// <summary>
/// A control from the wrist on the phone (A19, A20, A62, P14 C2): an act on what the player holds, a queue started by
/// Score's own rules, a move either way with one tap, a streamed track kept on the phone, and why not when there is
/// nothing to act on. Each control is done once.
/// </summary>
public class WaveRemotesTests
{
    private static readonly PlayerState Playing = new(FieldNotesFile, TimeSpan.FromSeconds(90), TimeSpan.FromSeconds(222), true, 1.0f, 60);

    private static readonly PlaybackProgress[] Progress =
    [
        new("lf-42", TimeSpan.FromMinutes(14), TimeSpan.FromMinutes(52), T0.AddDays(-2)),
        new(LowTideFile, TimeSpan.FromSeconds(100), TimeSpan.FromSeconds(251), T0.AddMinutes(-5)),
    ];

    private static IReadOnlyList<string> Queues(WaveMedium medium) =>
        medium == WaveMedium.Music ? [FieldNotesFile, LowTideFile, HarborLightsId] : ["lf-trailer", "ks-bread", "lf-42"];

    private static RemotePlan Plan(WaveRemote remote, PlayerState? state = null, (NowPlaying, TimeSpan)? wrist = null) =>
        WaveRemotes.Plan(remote, state, Library(), Queues, Progress, wrist, T0);

    private static WaveRemote Control(RemoteCommand command) => new("ctl-1", command);

    [Fact]
    public void PlayWithNoItemPlaysWhatThePhoneHolds()
    {
        Assert.Equal(new ActOnPlayer(PlayerAct.Play), Plan(Control(RemoteCommand.Play), Playing with { Playing = false }));
        Assert.Equal(new RemoteAnswer(RemoteOutcome.Nothing), Plan(Control(RemoteCommand.Play)));
        Assert.Equal(new RemoteAnswer(RemoteOutcome.Nothing), Plan(Control(RemoteCommand.Play), Playing with { MediaId = null }));
    }

    [Fact]
    public void AnEpisodeStartsInItsQueueWhereItWasLeftLessTheRewind()
    {
        var plan = Assert.IsType<StartOnPhone>(Plan(Control(RemoteCommand.Play) with { Item = WaveIds.Episode("lf-42"), Medium = WaveMedium.Podcast }));

        // The trailer has no audio and is pruned before the index is taken (QueueStart's rule); two days away rewinds.
        var rewound = new PlaybackProgressBook(Progress).ResumeWithRewind("lf-42", T0)!.Value;
        Assert.Equal(["ks-bread", "lf-42"], plan.MediaIds);
        Assert.Equal((WaveMedium.Podcast, 1, rewound, true, false), (plan.Medium, plan.Index, plan.From, plan.Play, plan.TakenFromWrist));
        Assert.True(rewound < TimeSpan.FromMinutes(14));
    }

    [Fact]
    public void ATrackStartsInItsQueueFromItsStart()
    {
        var plan = Assert.IsType<StartOnPhone>(Plan(Control(RemoteCommand.Play) with { Item = WaveIds.Track(LowTideFile), Medium = WaveMedium.Music }));

        Assert.Equal([FieldNotesFile, LowTideFile, HarborLightsId], plan.MediaIds);
        Assert.Equal((1, TimeSpan.Zero, true, false), (plan.Index, plan.From, plan.Play, plan.TakenFromWrist));
    }

    [Fact]
    public void AnItemInNoQueueIsUnknown()
    {
        Assert.Equal(new RemoteAnswer(RemoteOutcome.Unknown),
            Plan(Control(RemoteCommand.Play) with { Item = WaveIds.Track(HiddenId), Medium = WaveMedium.Music }));
        Assert.Equal(new RemoteAnswer(RemoteOutcome.Unknown),
            Plan(Control(RemoteCommand.Play) with { Item = WaveIds.Track("1NotScoresFile"), Medium = WaveMedium.Music }));
    }

    [Theory]
    [InlineData(RemoteCommand.Pause, PlayerAct.Pause)]
    [InlineData(RemoteCommand.Next, PlayerAct.Next)]
    [InlineData(RemoteCommand.Previous, PlayerAct.Previous)]
    public void ATransportControlActsOnWhatThePhoneHolds(RemoteCommand command, PlayerAct act)
    {
        Assert.Equal(new ActOnPlayer(act), Plan(Control(command), Playing));
        Assert.Equal(new RemoteAnswer(RemoteOutcome.Nothing), Plan(Control(command)));
    }

    [Fact]
    public void ASeekIsNeverPastTheEnd()
    {
        Assert.Equal(new ActOnPlayer(PlayerAct.Seek, TimeSpan.FromSeconds(120)), Plan(Control(RemoteCommand.Seek) with { Position = TimeSpan.FromSeconds(120) }, Playing));
        Assert.Equal(new ActOnPlayer(PlayerAct.Seek, TimeSpan.FromSeconds(222)), Plan(Control(RemoteCommand.Seek) with { Position = TimeSpan.FromSeconds(900) }, Playing));
        Assert.Equal(new ActOnPlayer(PlayerAct.Seek, TimeSpan.FromSeconds(900)),
            Plan(Control(RemoteCommand.Seek) with { Position = TimeSpan.FromSeconds(900) }, Playing with { Duration = TimeSpan.Zero }));
        Assert.Equal(new RemoteAnswer(RemoteOutcome.Nothing), Plan(Control(RemoteCommand.Seek) with { Position = TimeSpan.FromSeconds(1) }));
    }

    [Fact]
    public void TheVolumeIsThePhonesWhateverPlays()
    {
        Assert.Equal(new ActOnPlayer(PlayerAct.Volume, Level: 35), Plan(Control(RemoteCommand.Volume) with { Level = 35 }));
        Assert.Equal(new ActOnPlayer(PlayerAct.Volume, Level: 35), Plan(Control(RemoteCommand.Volume) with { Level = 35 }, Playing));
    }

    [Fact]
    public void AMoveToTheWatchPausesThePhoneAndLetsThePlayGo()
    {
        Assert.Equal(new ActOnPlayer(PlayerAct.HandToWrist, TimeSpan.FromSeconds(90), MediaId: FieldNotesFile),
            Plan(Control(RemoteCommand.Move) with { To = WaveSide.Watch }, Playing));
    }

    [Fact]
    public void AStreamedTrackStaysOnThePhone()
    {
        Assert.Equal(new RemoteAnswer(RemoteOutcome.Failed),
            Plan(Control(RemoteCommand.Move) with { To = WaveSide.Watch }, Playing with { MediaId = HarborLightsId }));
    }

    [Fact]
    public void AMoveWithNothingToMoveIsNothing()
    {
        Assert.Equal(new RemoteAnswer(RemoteOutcome.Nothing), Plan(Control(RemoteCommand.Move) with { To = WaveSide.Watch }));
        Assert.Equal(new RemoteAnswer(RemoteOutcome.Nothing), Plan(Control(RemoteCommand.Move) with { To = WaveSide.Phone }));
        Assert.Equal(new RemoteAnswer(RemoteOutcome.Failed),
            Plan(Control(RemoteCommand.Move) with { To = WaveSide.Watch }, Playing with { MediaId = "tidal:55555" }));
    }

    [Fact]
    public void AMoveToThePhoneTakesTheWristsPlaybackUpWhereItIsNow()
    {
        var wrist = new NowPlaying(WaveSide.Watch, WaveMedium.Music, WaveIds.Track(LowTideFile), TimeSpan.FromSeconds(60), true, 1000, 30);

        var plan = Assert.IsType<StartOnPhone>(Plan(Control(RemoteCommand.Move) with { To = WaveSide.Phone }, wrist: (wrist, TimeSpan.FromSeconds(10))));

        Assert.Equal([FieldNotesFile, LowTideFile, HarborLightsId], plan.MediaIds);
        Assert.Equal((WaveMedium.Music, 1, TimeSpan.FromSeconds(70), true, true), (plan.Medium, plan.Index, plan.From, plan.Play, plan.TakenFromWrist));
    }

    [Fact]
    public void APausedMoveStaysPausedAndAnItemOutsideTheQueueGoesAlone()
    {
        var wrist = new NowPlaying(WaveSide.Watch, WaveMedium.Music, WaveIds.Track(HiddenId), TimeSpan.FromSeconds(30), false, 1000, 30);

        var plan = Assert.IsType<StartOnPhone>(Plan(Control(RemoteCommand.Move) with { To = WaveSide.Phone }, wrist: (wrist, TimeSpan.FromMinutes(5))));

        Assert.Equal([HiddenId], plan.MediaIds);
        Assert.Equal((0, TimeSpan.FromSeconds(30), false), (plan.Index, plan.From, plan.Play));
    }

    [Fact]
    public void AMoveToWhereItAlreadyPlaysIsDone()
    {
        var wrist = new NowPlaying(WaveSide.Watch, WaveMedium.Music, WaveIds.Track(FieldNotesFile), TimeSpan.FromSeconds(60), true, 1000, 30);

        Assert.Equal(new RemoteAnswer(RemoteOutcome.Done),
            Plan(Control(RemoteCommand.Move) with { To = WaveSide.Phone }, Playing, (wrist, TimeSpan.FromSeconds(1))));
    }

    [Fact]
    public void AMoveOfAnItemScoreCannotNameIsUnknown()
    {
        var wrist = new NowPlaying(WaveSide.Watch, WaveMedium.Music, WaveIds.Track("1NotScoresFile"), TimeSpan.FromSeconds(60), true, 1000, 30);

        Assert.Equal(new RemoteAnswer(RemoteOutcome.Unknown), Plan(Control(RemoteCommand.Move) with { To = WaveSide.Phone }, wrist: (wrist, TimeSpan.Zero)));
    }

    [Fact]
    public void AControlIsDoneOnceAndAnsweredAsItWent()
    {
        var book = new RemoteBook();

        Assert.Null(book.Heard("ctl-1"));
        book.Done("ctl-1", RemoteOutcome.Done);
        book.Done("ctl-2", RemoteOutcome.Failed);

        Assert.Equal(RemoteOutcome.Done, book.Heard("ctl-1"));
        Assert.Equal(RemoteOutcome.Failed, book.Heard("ctl-2"));
    }

    [Fact]
    public void TheBookKeepsTheLastControlsOnly()
    {
        var book = new RemoteBook();
        for (var n = 0; n < RemoteBook.Most + 1; n++)
        {
            book.Done($"ctl-{n}", RemoteOutcome.Done);
        }

        Assert.Equal(64, RemoteBook.Most);
        Assert.Null(book.Heard("ctl-0"));
        Assert.Equal(RemoteOutcome.Done, book.Heard($"ctl-{RemoteBook.Most}"));
    }

    // ---- the release C fix round, finding 4: a start reaches Score's player even when Score isn't open ----

    [Fact]
    public void AStartWakesThePlayer()
    {
        // Play on the phone and a move to the phone are starts: with no playback service running they connect to it first.
        Assert.True(WaveRemotes.Wakes(new StartOnPhone(WaveMedium.Music, ["1FileA"], 0, TimeSpan.Zero, true, TakenFromWrist: true)));
        Assert.True(WaveRemotes.Wakes(new StartOnPhone(WaveMedium.Podcast, ["lf-42"], 0, TimeSpan.Zero, true, TakenFromWrist: false)));
    }

    [Fact]
    public void AnActOnNothingWakesNothing()
    {
        // A pause, a skip or a volume with nothing playing has nothing to act on; the service isn't started for it.
        Assert.All(Enum.GetValues<PlayerAct>(), act => Assert.False(WaveRemotes.Wakes(new ActOnPlayer(act))));
        Assert.False(WaveRemotes.Wakes(new RemoteAnswer(RemoteOutcome.Nothing)));
    }
}
