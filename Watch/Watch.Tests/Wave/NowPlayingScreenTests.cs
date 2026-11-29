using Watch.Domain.Wave;
using static Watch.Tests.Wave.WaveFixtures;

namespace Watch.Tests.Wave;

/// <summary>
/// Now playing, the home screen (A19, A72, A73; mock: Now playing, Paused, Playing on the phone, A streamed track with the
/// phone away): whose playback shows, how far along the wave is bright, how tall it is, when it lies flat or dims, and the one
/// quiet line or sentence under it. A streamed track looks no different from an owned one.
/// </summary>
public class NowPlayingScreenTests
{
    internal static HeldLibrary Library()
    {
        var library = new HeldLibrary();
        library.Hold(LibraryPart.Tracks, Edition, [WaveItem.Of(Owned), WaveItem.Of(Second), WaveItem.Of(Streamed)]);
        library.Hold(LibraryPart.Episodes, Edition, [WaveItem.Of(Episode)]);
        return library;
    }

    internal static WaveScene Scene(
        NowPlaying? watch = null, NowPlaying? phone = null, TimeSpan heardAgo = default, WaveQueue? music = null, WaveQueue? podcasts = null,
        bool near = true, bool reachable = true, bool headphones = true, int volume = 40, bool finding = false, string? said = null, HeldLibrary? library = null) =>
        new(watch, phone, heardAgo, music ?? QueueMerge.Empty(WaveMedium.Music), podcasts ?? QueueMerge.Empty(WaveMedium.Podcast),
            library ?? Library(), near, reachable, headphones, volume, finding, said);

    internal static NowPlaying Playing(WaveSide side, string item = FieldNotes, double seconds = 111, bool playing = true, int rate = 1000, int volume = 60) =>
        new(side, WaveIds.IsEpisode(item) ? WaveMedium.Podcast : WaveMedium.Music, item, TimeSpan.FromSeconds(seconds), playing, rate, volume);

    // ---- nothing ----

    [Fact]
    public void NothingQueuedSaysSo()
    {
        var face = NowPlayingScreen.Of(Scene());

        Assert.Equal(ShownFrom.Nothing, face.From);
        Assert.Equal(WaveWords.NothingQueued, face.Sentence);
        Assert.True(face.Flat);
        Assert.Null(face.Title);
        Assert.Equal(WaveLine.None, face.Line);
        Assert.Equal(0, face.Progress);
    }

    [Fact]
    public void WhileTheFirstAnswersComeItsFinding()
    {
        Assert.Equal(WaveWords.Finding, NowPlayingScreen.Of(Scene(finding: true)).Sentence);
    }

    [Fact]
    public void WithNothingAndNoPhoneItSaysThePhoneIsAway()
    {
        Assert.Equal(WaveWords.PhoneAway, NowPlayingScreen.Of(Scene(near: false, reachable: false)).Sentence);
    }

    [Fact]
    public void WhatTheLastActSaidComesFirst()
    {
        Assert.Equal(WaveWords.NoHeadphones, NowPlayingScreen.Of(Scene(finding: true, said: WaveWords.NoHeadphones)).Sentence);
    }

    [Fact]
    public void NothingDrawsTheWatchsVolume()
    {
        Assert.Equal(40, NowPlayingScreen.Of(Scene(volume: 40)).Volume);
    }

    // ---- the watch plays ----

    [Fact]
    public void TheWatchPlayingIsShown()
    {
        var face = NowPlayingScreen.Of(Scene(watch: Playing(WaveSide.Watch)));

        Assert.Equal(ShownFrom.Watch, face.From);
        Assert.Equal(FieldNotes, face.Item);
        Assert.Equal(WaveMedium.Music, face.Medium);
        Assert.Equal("Field Notes", face.Title);
        Assert.Equal("The Juniper Trio", face.Artist);
        Assert.Equal(0.5, face.Progress, 3);
        Assert.Equal(60, face.Volume);
        Assert.False(face.Flat);
        Assert.False(face.Quiet);
        Assert.False(face.Dim);
        Assert.Null(face.Sentence);
        Assert.Equal(TimeSpan.Zero, face.HeardAgo);
    }

    [Fact]
    public void TheWatchPlayingOffersThePhone()
    {
        // mock: Now playing, "Play on phone" under the artist.
        Assert.Equal(WaveLine.PlayOnPhone, NowPlayingScreen.Of(Scene(watch: Playing(WaveSide.Watch))).Line);
        Assert.Equal(WaveLine.None, NowPlayingScreen.Of(Scene(watch: Playing(WaveSide.Watch), near: false)).Line);
    }

    [Fact]
    public void TheWatchPlayingWinsOverThePhonesReport()
    {
        var face = NowPlayingScreen.Of(Scene(watch: Playing(WaveSide.Watch, LowTide), phone: Playing(WaveSide.Phone, FieldNotes)));

        Assert.Equal(ShownFrom.Watch, face.From);
        Assert.Equal(LowTide, face.Item);
    }

    // ---- the phone plays ----

    [Fact]
    public void ThePhonePlayingIsCarriedForwardByTheWatchsClock()
    {
        var face = NowPlayingScreen.Of(Scene(phone: Playing(WaveSide.Phone, seconds: 60), heardAgo: TimeSpan.FromSeconds(51)));

        Assert.Equal(ShownFrom.Phone, face.From);
        Assert.Equal(111.0 / 222, face.Progress, 3);
        Assert.Equal(TimeSpan.FromSeconds(51), face.HeardAgo);
    }

    [Fact]
    public void ThePhonesSpeedCarriesItFaster()
    {
        var face = NowPlayingScreen.Of(Scene(phone: Playing(WaveSide.Phone, seconds: 0, rate: 1500), heardAgo: TimeSpan.FromSeconds(74)));

        Assert.Equal(111.0 / 222, face.Progress, 3);
    }

    [Fact]
    public void ThePhonePlayingSaysSo()
    {
        // mock: Playing on the phone.
        var face = NowPlayingScreen.Of(Scene(phone: Playing(WaveSide.Phone)));

        Assert.Equal(WaveLine.PlayingOnPhone, face.Line);
        Assert.False(face.Flat);
    }

    [Fact]
    public void ThePhonePlayingOutOfReachNeedsIt()
    {
        Assert.Equal(WaveLine.NeedsPhone, NowPlayingScreen.Of(Scene(phone: Playing(WaveSide.Phone), near: false)).Line);
    }

    [Fact]
    public void ThePhonePlayingWinsOverTheWatchPaused()
    {
        var face = NowPlayingScreen.Of(Scene(watch: Playing(WaveSide.Watch, LowTide, playing: false), phone: Playing(WaveSide.Phone)));

        Assert.Equal(ShownFrom.Phone, face.From);
    }

    [Fact]
    public void AStreamedTrackLooksTheSameAsAnOwnedOne()
    {
        // A73: the same wave, the same line; only its own words differ.
        var owned = NowPlayingScreen.Of(Scene(phone: Playing(WaveSide.Phone, FieldNotes, seconds: 100)));
        var streamed = NowPlayingScreen.Of(Scene(phone: Playing(WaveSide.Phone, HarborLights, seconds: 100)));

        Assert.Equal(owned.Line, streamed.Line);
        Assert.Equal((owned.Flat, owned.Dim, owned.Quiet, owned.Volume, owned.Sentence), (streamed.Flat, streamed.Dim, streamed.Quiet, streamed.Volume, streamed.Sentence));
        Assert.True(streamed.PhoneOnly);
        Assert.False(owned.PhoneOnly);
    }

    // ---- paused ----

    [Fact]
    public void PausedLiesFlatAndQuiet()
    {
        // mock: Paused: the wave flat, the title in the grey, no line.
        var face = NowPlayingScreen.Of(Scene(watch: Playing(WaveSide.Watch, playing: false)));

        Assert.True(face.Flat);
        Assert.True(face.Quiet);
        Assert.Equal(WaveLine.None, face.Line);
        Assert.Equal(0.5, face.Progress, 3);
    }

    [Fact]
    public void PausedOnTheWatchWinsOverPausedOnThePhone()
    {
        var face = NowPlayingScreen.Of(Scene(watch: Playing(WaveSide.Watch, LowTide, playing: false), phone: Playing(WaveSide.Phone, playing: false)));

        Assert.Equal(ShownFrom.Watch, face.From);
    }

    [Fact]
    public void PausedOnThePhoneStaysPut()
    {
        var face = NowPlayingScreen.Of(Scene(phone: Playing(WaveSide.Phone, seconds: 111, playing: false), heardAgo: TimeSpan.FromMinutes(3)));

        Assert.Equal(ShownFrom.Phone, face.From);
        Assert.Equal(0.5, face.Progress, 3);
    }

    // ---- the queue's head ----

    [Fact]
    public void NothingPlayingShowsWhatATapWouldStart()
    {
        // The music queue's first item, from its resume point, paused.
        var face = NowPlayingScreen.Of(Scene(music: MusicQueue, podcasts: PodcastQueue));

        Assert.Equal(ShownFrom.Queue, face.From);
        Assert.Equal(FieldNotes, face.Item);
        Assert.Equal(90.0 / 222, face.Progress, 3);
        Assert.True(face.Flat);
        Assert.True(face.Quiet);
        Assert.Equal(WaveLine.None, face.Line);
        Assert.Equal(40, face.Volume);
        Assert.Null(face.Now);
    }

    [Fact]
    public void WithNoMusicQueuedTheEpisodeIsShown()
    {
        var face = NowPlayingScreen.Of(Scene(podcasts: PodcastQueue));

        Assert.Equal(Episode42, face.Item);
        Assert.Equal(WaveMedium.Podcast, face.Medium);
        Assert.Equal("The Long Field", face.Artist);
    }

    [Fact]
    public void AStreamedTrackWithThePhoneAwayDimsAndSaysWhy()
    {
        // mock: A streamed track, phone away: the wave flat and dim, nothing bright, the title in the grey, the line.
        var queue = QueueMerge.Edit(QueueMerge.Empty(WaveMedium.Music), [HarborLights], WaveSide.Phone, T0);

        var face = NowPlayingScreen.Of(Scene(music: queue, near: false, reachable: false));

        Assert.Equal(HarborLights, face.Item);
        Assert.True(face.Dim);
        Assert.True(face.Flat);
        Assert.True(face.Quiet);
        Assert.Equal(0, face.Progress);
        Assert.Equal(WaveLine.NeedsPhone, face.Line);
    }

    [Fact]
    public void AStreamedTrackWithThePhoneNearIsReady()
    {
        var queue = QueueMerge.Edit(QueueMerge.Empty(WaveMedium.Music), [HarborLights], WaveSide.Phone, T0);

        var face = NowPlayingScreen.Of(Scene(music: queue));

        Assert.False(face.Dim);
        Assert.Equal(WaveLine.None, face.Line);
    }

    // ---- words ----

    [Fact]
    public void AnItemNotGatheredYetIsBeingFound()
    {
        var face = NowPlayingScreen.Of(Scene(phone: Playing(WaveSide.Phone), library: new HeldLibrary()));

        Assert.Null(face.Title);
        Assert.Null(face.Artist);
        Assert.Equal(WaveWords.Finding, face.Sentence);
        Assert.Equal(0, face.Progress);
    }

    [Fact]
    public void ASentenceTakesTheLinesPlace()
    {
        var face = NowPlayingScreen.Of(Scene(phone: Playing(WaveSide.Phone), said: WaveWords.CantPlay));

        Assert.Equal(WaveWords.CantPlay, face.Sentence);
        Assert.Equal(WaveLine.None, face.Line);
        Assert.Equal("Field Notes", face.Title);
    }

    [Fact]
    public void ProgressNeverRunsPastTheEnd()
    {
        var face = NowPlayingScreen.Of(Scene(phone: Playing(WaveSide.Phone, seconds: 200), heardAgo: TimeSpan.FromMinutes(5)));

        Assert.Equal(1, face.Progress);
    }

    [Fact]
    public void AnUnknownLengthDrawsNothingBright()
    {
        var library = new HeldLibrary();
        library.Hold(LibraryPart.Tracks, Edition, [WaveItem.Of(Owned with { Length = TimeSpan.Zero })]);

        var face = NowPlayingScreen.Of(Scene(watch: Playing(WaveSide.Watch), library: library));

        Assert.Equal(0, face.Progress);
        Assert.Equal("Field Notes", face.Title);
    }
}
