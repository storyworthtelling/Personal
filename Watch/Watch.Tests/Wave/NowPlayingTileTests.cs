using Watch.Domain.Kit;
using Watch.Domain.Wave;
using static Watch.Tests.Wave.NowPlayingScreenTests;
using static Watch.Tests.Wave.WaveFixtures;

namespace Watch.Tests.Wave;

/// <summary>
/// The Now playing tile (P14 C5, W-6.1.7, A72; mock: Tile: Now playing): Now playing's own decision drawn glyph-led, the wave
/// bright as far as it played, the title under it and where it plays, a tap on the wave to pause or play. No count, and no
/// service named (A73).
/// </summary>
public class NowPlayingTileTests
{
    private static WaveTileFace Tile(WaveScene scene) => NowPlayingTile.Of(NowPlayingScreen.Of(scene));

    [Fact]
    public void TheWatchPlayingShowsItsTitleAndThisWatch()
    {
        var tile = Tile(Scene(watch: Playing(WaveSide.Watch)));

        Assert.Equal("Field Notes", tile.Title);
        Assert.Equal(WaveWords.OnThisWatch, tile.Where);
        Assert.True(tile.Playing);
        Assert.False(tile.Flat);
        Assert.Equal(0.5, tile.Progress, 3);
        Assert.Null(tile.Sentence);
    }

    [Fact]
    public void ThePhonePlayingSaysYourPhone()
    {
        var tile = Tile(Scene(phone: Playing(WaveSide.Phone, volume: 70)));

        Assert.Equal(WaveWords.OnYourPhone, tile.Where);
        Assert.Equal(70, tile.Volume);
    }

    [Fact]
    public void PausedLiesFlat()
    {
        var tile = Tile(Scene(watch: Playing(WaveSide.Watch, playing: false)));

        Assert.True(tile.Flat);
        Assert.False(tile.Playing);
        Assert.Equal(WaveWords.OnThisWatch, tile.Where);
    }

    [Fact]
    public void AStreamedTrackWithThePhoneAwayIsDimAndNeedsThePhone()
    {
        var queue = MusicQueue with { Items = [new QueueEntry(HarborLights, TimeSpan.Zero, DateTimeOffset.UnixEpoch)] };
        var tile = Tile(Scene(music: queue, near: false));

        Assert.True(tile.Dim);
        Assert.Equal(WaveWords.NeedsPhone, tile.Where);
        Assert.Equal("Harbor Lights", tile.Title);
    }

    [Fact]
    public void TheQueuesHeadSaysNoPlace()
    {
        var tile = Tile(Scene(music: MusicQueue));

        Assert.Equal("Field Notes", tile.Title);
        Assert.Null(tile.Where);
        Assert.True(tile.Flat);
    }

    [Fact]
    public void NothingSaysNothingIsQueued()
    {
        var tile = Tile(Scene());

        Assert.Null(tile.Title);
        Assert.Null(tile.Where);
        Assert.Equal(WaveWords.NothingQueued, tile.Sentence);
        Assert.Equal(WaveWords.NothingQueued, tile.Description);
    }

    [Fact]
    public void ALibraryNotYetHeldDrawsNoTitleAndSaysNoFinding()
    {
        // The tile gathers no library; "Finding the song." would never end on it.
        var tile = Tile(Scene(watch: Playing(WaveSide.Watch), library: new HeldLibrary()));

        Assert.Null(tile.Title);
        Assert.Null(tile.Sentence);
        Assert.Equal(WaveWords.OnThisWatch, tile.Where);
        Assert.Null(Tile(Scene(finding: true)).Sentence);
    }

    [Fact]
    public void WhatTheLastActSaidIsSaid()
    {
        Assert.Equal(WaveWords.NoHeadphones, Tile(Scene(music: MusicQueue, said: WaveWords.NoHeadphones)).Sentence);
    }

    [Fact]
    public void TalkBackHearsTheTitleAndThePlace()
    {
        Assert.Equal("Field Notes, On this watch", Tile(Scene(watch: Playing(WaveSide.Watch))).Description);
        Assert.Equal("Field Notes", Tile(Scene(music: MusicQueue)).Description);
    }

    [Fact]
    public void ItsWordsAreWavesAndNameNoService()
    {
        string[] places = [WaveWords.OnThisWatch, WaveWords.OnYourPhone, WaveWords.NeedsPhone];
        foreach (var words in places)
        {
            Assert.DoesNotContain('!', words);
            Assert.DoesNotMatch("(?i)tidal|drive|spotify|google|score|wave", words);
        }
        Assert.Equal("On this watch", WaveWords.OnThisWatch);
        Assert.Equal("On your phone", WaveWords.OnYourPhone);
        Assert.Equal("Now playing", WaveWords.NowPlaying);
    }

    [Fact]
    public void ItCarriesNoCount()
    {
        var names = typeof(WaveTileFace).GetProperties().Select(property => property.Name).ToList();

        Assert.DoesNotContain(names, name => name.Contains("Count", StringComparison.Ordinal) || name.Contains("Number", StringComparison.Ordinal));
    }

    [Fact]
    public void WhilePlayingItIsAskedForEveryMinute()
    {
        Assert.Equal(TimeSpan.FromMinutes(1), NowPlayingTile.Freshness(Tile(Scene(watch: Playing(WaveSide.Watch)))));
        Assert.Equal(TimeSpan.FromMinutes(15), NowPlayingTile.Freshness(Tile(Scene(music: MusicQueue))));
    }

    [Fact]
    public void TheVersionMovesWithTheBrightPartAndCarriesNoWords()
    {
        var half = Tile(Scene(watch: Playing(WaveSide.Watch, seconds: 111)));
        var more = Tile(Scene(watch: Playing(WaveSide.Watch, seconds: 133)));
        var hardly = Tile(Scene(watch: Playing(WaveSide.Watch, seconds: 111.5)));

        var version = NowPlayingTile.Version(half, 0x7F102030, 384, 384);
        Assert.NotEqual(version, NowPlayingTile.Version(more, 0x7F102030, 384, 384));
        Assert.Equal(version, NowPlayingTile.Version(hardly, 0x7F102030, 384, 384));
        Assert.NotEqual(version, NowPlayingTile.Version(half, 0x7F102031, 384, 384));
        Assert.Matches("^t[0-9a-f]{16}$", version);
        Assert.DoesNotContain("Field", version, StringComparison.Ordinal);
    }

    [Fact]
    public void AToggleIsActedOnOnce()
    {
        var id = NowPlayingTile.ToggleId("t0123456789abcdef");

        Assert.True(NowPlayingTile.IsToggle(id, null));
        Assert.False(NowPlayingTile.IsToggle(id, id));
        Assert.True(NowPlayingTile.IsToggle(id, NowPlayingTile.ToggleId("t1111111111111111")));
        Assert.False(NowPlayingTile.IsToggle(NowPlayingTile.OpenId, null));
        Assert.False(NowPlayingTile.IsToggle(null, null));
        Assert.False(NowPlayingTile.IsToggle(string.Empty, null));
    }

    [Fact]
    public void ATapPausesTheWatch()
    {
        var scene = Scene(watch: Playing(WaveSide.Watch));

        Assert.Equal(new ActHere(HereCommand.Pause), NowPlayingTile.Toggle(scene, NowPlayingScreen.Of(scene), "w-1"));
    }

    [Fact]
    public void ATapPausesThePhone()
    {
        var scene = Scene(phone: Playing(WaveSide.Phone));

        var act = Assert.IsType<TellPhone>(NowPlayingTile.Toggle(scene, NowPlayingScreen.Of(scene), "w-1"));
        Assert.Equal(RemoteCommand.Pause, act.Remote.Command);
        Assert.Equal("w-1", act.Remote.Id);
    }

    [Fact]
    public void ATapStartsTheQueuesHead()
    {
        var scene = Scene(music: MusicQueue);

        var start = Assert.IsType<StartHere>(NowPlayingTile.Toggle(scene, NowPlayingScreen.Of(scene), "w-1"));
        Assert.Equal(FieldNotes, start.Item);
        Assert.Equal(TimeSpan.FromSeconds(90), start.From);
    }

    [Fact]
    public void ATapOnNothingDoesNothing()
    {
        var scene = Scene();

        Assert.Null(NowPlayingTile.Toggle(scene, NowPlayingScreen.Of(scene), "w-1"));
    }

    [Fact]
    public void TheWaveIsAsTallAsTheVolume()
    {
        Assert.Equal(WaveVolume.AmplitudeFor(60), NowPlayingTile.Amplitude(Tile(Scene(watch: Playing(WaveSide.Watch, volume: 60)))));
        Assert.Equal(WaveGeometry.Quietest, NowPlayingTile.Amplitude(Tile(Scene(watch: Playing(WaveSide.Watch, volume: 0)))));
    }

    // ---- the release C fix round, finding 6: a tile can't start the player from the background ----

    [Fact]
    public void AStartWithThePlayerDownOpensNowPlaying()
    {
        // Android refuses a service started with nothing in front: the wave's tap opens Now playing, where the start is made.
        var scene = Scene(music: MusicQueue);
        var toggle = NowPlayingTile.Toggle(scene, NowPlayingScreen.Of(scene), "w-1");

        Assert.True(NowPlayingTile.TapOpens(toggle, playerUp: false));
        Assert.False(NowPlayingTile.TapOpens(toggle, playerUp: true));
    }

    [Fact]
    public void APauseOrAPhoneControlStaysOnTheTile()
    {
        Assert.False(NowPlayingTile.TapOpens(new ActHere(HereCommand.Pause), playerUp: false));
        Assert.False(NowPlayingTile.TapOpens(new TellPhone(new WaveRemote("w-1", RemoteCommand.Pause)), playerUp: false));
        Assert.False(NowPlayingTile.TapOpens(new SayWhy(WaveWords.NeedsPhone), playerUp: false));
        Assert.False(NowPlayingTile.TapOpens(null, playerUp: false));
    }
}

