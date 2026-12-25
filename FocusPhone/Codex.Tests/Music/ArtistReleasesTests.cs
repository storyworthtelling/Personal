using Codex.Domain.Music;
using Xunit;

namespace Codex.Tests.Music;

/// <summary>New from your artists (the Score card's approved board 2).</summary>
public class ArtistReleasesTests
{
    private static readonly DateOnly Friday = new(2026, 12, 18);

    private static Track Song(string title, string artist, string album) =>
        new($"{artist}-{title}", title, artist, album, artist, 1, 1, "Folk", TimeSpan.FromMinutes(4));

    private static readonly Track[] Library =
    [
        Song("Harbour Light", "Wren Abbott", "Lighthouse Hours"),
        Song("Fog Bell", "Wren Abbott", "Lighthouse Hours"),
        Song("Kitchen Light", "Wren Abbott", "Small Rooms"),
        Song("Salt", "Ivo Marsh", "Tides"),
        Song("Paper", "Ivo Marsh", "Tides"),
        Song("Once", "Dana Fell", "Single"),
    ];

    [Fact]
    public void OnlyArtistsWithAtLeastTwoSongsAreAskedAboutMostFirst()
    {
        Assert.Equal(["Wren Abbott", "Ivo Marsh"], ArtistReleases.Artists(Library));
    }

    [Fact]
    public void AnArtistIsOneArtistHoweverTheTagsSpellIt()
    {
        Track[] library = [Song("A", "Wren Abbott", "X"), Song("B", "wren abbott ", "Y")];

        Assert.Equal(["Wren Abbott"], ArtistReleases.Artists(library));
    }

    [Fact]
    public void AReleaseFromTheLastWeekIsANewAlbumPickFromYourArtist()
    {
        var picks = ArtistReleases.Picks(
            [new ArtistRelease("Wren Abbott", "Low Tide Letters", Friday)], Library, CrateHistory.Empty, Friday);

        var pick = Assert.Single(picks);
        Assert.Equal("Low Tide Letters", pick.Title);
        Assert.Equal("Wren Abbott", pick.Artist);
        Assert.Equal(DiscoveryKind.Album, pick.Kind);
        Assert.True(pick.FromYourArtist);
        Assert.Equal("You have 2 of their albums.", pick.Why);
    }

    [Fact]
    public void OlderAndNotYetOutReleasesAreLeftOut()
    {
        var picks = ArtistReleases.Picks(
        [
            new ArtistRelease("Wren Abbott", "Last Month", Friday.AddDays(-8)),
            new ArtistRelease("Wren Abbott", "Next Month", Friday.AddDays(1)),
            new ArtistRelease("Wren Abbott", "Last Saturday", Friday.AddDays(-6)),
        ], Library, CrateHistory.Empty, Friday);

        Assert.Equal(["Last Saturday"], picks.Select(pick => pick.Title));
    }

    [Fact]
    public void WhatYouOwnOrHaveBeenOfferedNeverComesBackAsNew()
    {
        var history = CrateHistory.Empty.Remember([new Recommendation("Offered", "Ivo Marsh", Kind: DiscoveryKind.Album)], Friday.AddDays(-7));

        var picks = ArtistReleases.Picks(
        [
            new ArtistRelease("Wren Abbott", "Small Rooms", Friday),
            new ArtistRelease("Ivo Marsh", "Offered", Friday),
            new ArtistRelease("Ivo Marsh", "Fresh", Friday),
            new ArtistRelease("ivo marsh", "fresh", Friday),
        ], Library, history, Friday);

        Assert.Equal(["Fresh"], picks.Select(pick => pick.Title));
    }

    [Fact]
    public void TheNewestComesFirst()
    {
        var picks = ArtistReleases.Picks(
        [
            new ArtistRelease("Ivo Marsh", "Earlier", Friday.AddDays(-4)),
            new ArtistRelease("Wren Abbott", "Today", Friday),
        ], Library, CrateHistory.Empty, Friday);

        Assert.Equal(["Today", "Earlier"], picks.Select(pick => pick.Title));
    }

    [Fact]
    public void TheReasonSaysWhatYouHaveOfThem()
    {
        Assert.Equal("You have 2 of their albums.", ArtistReleases.Why("Wren Abbott", Library));
        Assert.Equal("You have their album Tides.", ArtistReleases.Why("Ivo Marsh", Library));
    }

    [Fact]
    public void FridayOpensWithTheArtistsNewThenLaterThenTheFinds()
    {
        var kept = new Recommendation("Kept", "Someone", Kind: DiscoveryKind.Album);
        var find = new Recommendation("Find", "Another", Kind: DiscoveryKind.Album);
        var released = new Recommendation("Low Tide Letters", "Wren Abbott", Kind: DiscoveryKind.Album, FromYourArtist: true);

        var next = PileCarry.Next([kept], [Discoveries.Key(kept)], [find, released]);

        Assert.Equal(["Low Tide Letters", "Kept", "Find"], next.Select(pick => pick.Title));
    }

    [Fact]
    public void TheCountUnderThePileNamesTheNewOnesFirst()
    {
        Assert.Equal("2 more new from your artists, then 9 new finds", PileWords.Remaining(11, fromYourArtists: 2));
        Assert.Equal("1 more new from your artists, then 1 new find", PileWords.Remaining(2, fromYourArtists: 1));
        Assert.Equal("3 more new from your artists", PileWords.Remaining(3, fromYourArtists: 3));
        Assert.Equal(PileWords.Remaining(4), PileWords.Remaining(4, fromYourArtists: 0));
    }

    [Fact]
    public void TheHeaderLineLeadsWithYourArtistsWhileTheirNewIsInThePile()
    {
        Assert.Equal("New from your artists first", PileWords.Header([DiscoveryKind.Album], anyFromYourArtists: true));
        Assert.Equal("New albums, one at a time", PileWords.Header([DiscoveryKind.Album], anyFromYourArtists: false));
    }

    [Fact]
    public void ThePileCountsTheNewOnesStillUnderTheTop()
    {
        var pile = new DiscoveryPile(
        [
            new CratePick("a", "A", "X", Kind: DiscoveryKind.Album, New: true),
            new CratePick("b", "B", "X", Kind: DiscoveryKind.Album, New: true),
            new CratePick("c", "C", "Y", Kind: DiscoveryKind.Album),
        ]);

        Assert.Equal(1, pile.RemainingNew);
        Assert.True(pile.AnyNew);
        pile.PassOn();
        pile.PassOn();
        Assert.Equal(0, pile.RemainingNew);
        Assert.False(pile.AnyNew);
    }
}
