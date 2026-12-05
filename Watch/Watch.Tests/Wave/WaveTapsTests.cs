using Watch.Domain.Kit;
using Watch.Domain.Wave;
using static Watch.Tests.Wave.NowPlayingScreenTests;
using static Watch.Tests.Wave.WaveFixtures;

namespace Watch.Tests.Wave;

/// <summary>
/// Now playing's touches (A19, A20, A62, A72): tap the wave to pause or play, the left edge to go back, the right edge to skip,
/// the crown for the volume, the quiet line to move playback. Each goes to the device that plays; with nothing playing, a tap
/// starts the item shown by the owner's start rules; and anything that can't happen says why in one sentence.
/// </summary>
public class WaveTapsTests
{
    private const string Act = "w-1";

    private static (WaveScene Scene, NowPlayingFace Face) On(WaveScene scene) => (scene, NowPlayingScreen.Of(scene));

    private static WaveAct? Tap(WaveScene scene, WaveTarget target)
    {
        var (shown, face) = On(scene);
        return WaveTaps.Tap(shown, face, target, Act);
    }

    private static WaveQueue Queued(params string[] ids) => QueueMerge.Edit(QueueMerge.Empty(WaveMedium.Music), ids, WaveSide.Phone, T0);

    // ---- the watch plays ----

    [Fact]
    public void ATapPausesTheWatch() =>
        Assert.Equal(new ActHere(HereCommand.Pause), Tap(Scene(watch: Playing(WaveSide.Watch)), WaveTarget.PlayPause));

    [Fact]
    public void ATapPlaysTheWatchAgain() =>
        Assert.Equal(new ActHere(HereCommand.Play), Tap(Scene(watch: Playing(WaveSide.Watch, playing: false)), WaveTarget.PlayPause));

    [Fact]
    public void WithoutHeadphonesTheWatchSaysSo() =>
        Assert.Equal(new SayWhy(WaveWords.NoHeadphones), Tap(Scene(watch: Playing(WaveSide.Watch, playing: false), headphones: false), WaveTarget.PlayPause));

    [Theory]
    [InlineData(WaveTarget.Back, HereCommand.Previous)]
    [InlineData(WaveTarget.Skip, HereCommand.Next)]
    public void TheEdgesSkipOnTheWatch(WaveTarget target, HereCommand command) =>
        Assert.Equal(new ActHere(command), Tap(Scene(watch: Playing(WaveSide.Watch)), target));

    // ---- the phone plays ----

    [Theory]
    [InlineData(true, RemoteCommand.Pause)]
    [InlineData(false, RemoteCommand.Play)]
    public void ATapControlsThePhone(bool playing, RemoteCommand command)
    {
        var act = Assert.IsType<TellPhone>(Tap(Scene(phone: Playing(WaveSide.Phone, playing: playing)), WaveTarget.PlayPause));

        Assert.Equal(new WaveRemote(Act, command), act.Remote);
    }

    [Theory]
    [InlineData(WaveTarget.Back, RemoteCommand.Previous)]
    [InlineData(WaveTarget.Skip, RemoteCommand.Next)]
    public void TheEdgesSkipOnThePhone(WaveTarget target, RemoteCommand command)
    {
        var act = Assert.IsType<TellPhone>(Tap(Scene(phone: Playing(WaveSide.Phone)), target));

        Assert.Equal(new WaveRemote(Act, command), act.Remote);
    }

    [Fact]
    public void APhoneOutOfReachCantBeControlled() =>
        Assert.Equal(new SayWhy(WaveWords.NeedsPhone), Tap(Scene(phone: Playing(WaveSide.Phone), near: false, reachable: false), WaveTarget.PlayPause));

    [Fact]
    public void APhoneReachedThroughTheCloudIsStillControlled()
    {
        // Not near (no Bluetooth), but the Data Layer reaches it: either device controls the other (A20).
        Assert.IsType<TellPhone>(Tap(Scene(phone: Playing(WaveSide.Phone), near: false, reachable: true), WaveTarget.Skip));
    }

    // ---- nothing playing: a tap starts the item shown ----

    [Fact]
    public void WithHeadphonesATapStartsHereFromTheResumePoint()
    {
        Assert.Equal(
            new StartHere(WaveMedium.Music, FieldNotes, TimeSpan.FromSeconds(90), true, 1000),
            Tap(Scene(music: MusicQueue), WaveTarget.PlayPause));
    }

    [Fact]
    public void WithoutHeadphonesTheNearPhonePlaysIt()
    {
        // A20: the one paired to the headphones plays.
        var act = Assert.IsType<TellPhone>(Tap(Scene(music: MusicQueue, headphones: false), WaveTarget.PlayPause));

        Assert.Equal(new WaveRemote(Act, RemoteCommand.Play) { Item = FieldNotes, Medium = WaveMedium.Music }, act.Remote);
    }

    [Fact]
    public void WithoutHeadphonesOrThePhoneItSaysWhy() =>
        Assert.Equal(new SayWhy(WaveWords.NoHeadphones), Tap(Scene(music: MusicQueue, headphones: false, near: false, reachable: false), WaveTarget.PlayPause));

    [Fact]
    public void AStreamedTrackStartsOnThePhone()
    {
        // A62: it plays only through the phone.
        var act = Assert.IsType<TellPhone>(Tap(Scene(music: Queued(HarborLights)), WaveTarget.PlayPause));

        Assert.Equal(HarborLights, act.Remote.Item);
        Assert.Equal(RemoteCommand.Play, act.Remote.Command);
    }

    [Fact]
    public void AStreamedTrackWithThePhoneAwayNeedsIt() =>
        Assert.Equal(new SayWhy(WaveWords.NeedsPhone), Tap(Scene(music: Queued(HarborLights), near: false, reachable: false), WaveTarget.PlayPause));

    [Fact]
    public void AnEpisodeStartsAsAnEpisode()
    {
        Assert.Equal(
            new StartHere(WaveMedium.Podcast, Episode42, TimeSpan.FromMinutes(14), true, 1000),
            Tap(Scene(podcasts: PodcastQueue), WaveTarget.PlayPause));
    }

    [Theory]
    [InlineData(WaveTarget.Back)]
    [InlineData(WaveTarget.Skip)]
    public void TheEdgesDoNothingWithNothingPlaying(WaveTarget target)
    {
        Assert.Null(Tap(Scene(music: MusicQueue), target));
        Assert.Null(Tap(Scene(), target));
    }

    [Fact]
    public void ATapOnNothingDoesNothing() => Assert.Null(Tap(Scene(), WaveTarget.PlayPause));

    // ---- the quiet line moves it (A20) ----

    [Fact]
    public void TheLineMovesTheWatchsPlayToThePhone()
    {
        var (scene, face) = On(Scene(watch: Playing(WaveSide.Watch)));

        var act = Assert.IsType<MoveToPhone>(WaveTaps.Line(scene, face, Act));

        Assert.Equal(new WaveRemote(Act, RemoteCommand.Move) { To = WaveSide.Phone }, act.Remote);
    }

    [Fact]
    public void TheLineMovesThePhonesPlayHere()
    {
        var now = Playing(WaveSide.Phone, seconds: 60);
        var (scene, face) = On(Scene(phone: now, heardAgo: TimeSpan.FromSeconds(4)));

        var act = Assert.IsType<MoveHere>(WaveTaps.Line(scene, face, Act));

        Assert.Equal(new WaveRemote(Act, RemoteCommand.Move) { To = WaveSide.Watch }, act.Remote);
        Assert.Equal(now, act.Now);
        Assert.Equal(TimeSpan.FromSeconds(222), act.Length);
    }

    [Fact]
    public void AStreamedTrackStaysOnThePhone()
    {
        var (scene, face) = On(Scene(phone: Playing(WaveSide.Phone, HarborLights)));

        Assert.Equal(new SayWhy(WaveWords.PlaysOnPhone), WaveTaps.Line(scene, face, Act));
    }

    [Fact]
    public void AMoveHereNeedsHeadphones()
    {
        var (scene, face) = On(Scene(phone: Playing(WaveSide.Phone), headphones: false));

        Assert.Equal(new SayWhy(WaveWords.NoHeadphones), WaveTaps.Line(scene, face, Act));
    }

    [Fact]
    public void ALineThatMovesNothingDoesNothing()
    {
        var (paused, pausedFace) = On(Scene(watch: Playing(WaveSide.Watch, playing: false)));
        var (away, awayFace) = On(Scene(phone: Playing(WaveSide.Phone), near: false));

        Assert.Null(WaveTaps.Line(paused, pausedFace, Act));
        Assert.Null(WaveTaps.Line(away, awayFace, Act));
    }

    [Fact]
    public void TheMovedPlayIsTakenUpWhereItIsNow()
    {
        var move = new MoveHere(new WaveRemote(Act, RemoteCommand.Move) { To = WaveSide.Watch }, Playing(WaveSide.Phone, seconds: 60, rate: 1500), TimeSpan.FromSeconds(222));

        Assert.Equal(new StartHere(WaveMedium.Music, FieldNotes, TimeSpan.FromSeconds(75), true, 1500), WaveTaps.Arrived(move, TimeSpan.FromSeconds(10)));
    }

    [Fact]
    public void APausedMoveArrivesPaused()
    {
        var move = new MoveHere(new WaveRemote(Act, RemoteCommand.Move) { To = WaveSide.Watch }, Playing(WaveSide.Phone, seconds: 60, playing: false), TimeSpan.FromSeconds(222));

        Assert.Equal(new StartHere(WaveMedium.Music, FieldNotes, TimeSpan.FromSeconds(60), false, 1000), WaveTaps.Arrived(move, TimeSpan.FromMinutes(2)));
    }

    // ---- the crown (A19) ----

    [Fact]
    public void TheCrownSetsTheWatchsVolume()
    {
        var (scene, face) = On(Scene(watch: Playing(WaveSide.Watch)));

        Assert.Equal(new VolumeHere(66), WaveTaps.Crown(scene, face, 66, Act));
    }

    [Fact]
    public void TheCrownSetsThePhonesVolume()
    {
        var (scene, face) = On(Scene(phone: Playing(WaveSide.Phone)));

        var act = Assert.IsType<TellPhone>(WaveTaps.Crown(scene, face, 66, Act));

        Assert.Equal(new WaveRemote(Act, RemoteCommand.Volume) { Level = 66 }, act.Remote);
    }

    [Fact]
    public void WithNothingPlayingTheCrownSetsTheWatchsVolume()
    {
        var (scene, face) = On(Scene(music: MusicQueue));

        Assert.Equal(new VolumeHere(12), WaveTaps.Crown(scene, face, 12, Act));
    }

    [Fact]
    public void TheCrownIsHeldToTheWire()
    {
        var (scene, face) = On(Scene(phone: Playing(WaveSide.Phone)));

        var act = Assert.IsType<TellPhone>(WaveTaps.Crown(scene, face, 140, Act));

        Assert.Equal(100, act.Remote.Level);
    }
}
