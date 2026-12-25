using Codex.Domain.Music;
using Codex.Infrastructure.Music;
using Xunit;

namespace Codex.Tests.Music;

/// <summary>Looking up an owned artist's releases in Deezer's keyless catalogue (the Score card's board 2).</summary>
public class ArtistReleaseFinderTests
{
    private const string Search = "https://api.deezer.com/search/artist?q=Wren%20Abbott";
    private const string Albums = "https://api.deezer.com/artist/77/albums?limit=25";

    private static (ArtistReleaseFinder Finder, FakeHttpMessageHandler Handler) Build()
    {
        var handler = new FakeHttpMessageHandler();
        return (new ArtistReleaseFinder(new HttpClient(handler)), handler);
    }

    [Fact]
    public async Task TheArtistIsFoundByNameAndTheirReleasesRead()
    {
        var (finder, handler) = Build();
        handler.Respond(Search, """{"data":[{"id":5,"name":"Wren Abbott Tribute"},{"id":77,"name":"Wren Abbott"}]}""");
        handler.Respond(Albums, """
            {"data":[
              {"id":1,"title":"Low Tide Letters","release_date":"2026-12-18","record_type":"album"},
              {"id":2,"title":"Lighthouse Hours","release_date":"1998-04-01","record_type":"album"},
              {"id":3,"title":"Undated"}]}
            """);

        var found = await finder.FindAsync("Wren Abbott", CancellationToken.None);

        Assert.Equal("found", found.Outcome);
        Assert.Equal(
            [new ArtistRelease("Wren Abbott", "Low Tide Letters", new DateOnly(2026, 12, 18)),
             new ArtistRelease("Wren Abbott", "Lighthouse Hours", new DateOnly(1998, 4, 1))],
            found.Releases);
    }

    [Fact]
    public async Task AnArtistDeezerDoesNotKnowIsNoMatch()
    {
        var (finder, handler) = Build();
        handler.Respond(Search, """{"data":[{"id":5,"name":"Someone Else"}]}""");

        var found = await finder.FindAsync("Wren Abbott", CancellationToken.None);

        Assert.Equal("no match", found.Outcome);
        Assert.Empty(found.Releases);
        Assert.True(found.Answered);
    }

    [Fact]
    public async Task AFailureIsAnOutcomeNotAnException()
    {
        var (finder, _) = Build(); // every address answers 404

        var found = await finder.FindAsync("Wren Abbott", CancellationToken.None);

        Assert.False(found.Answered);
        Assert.Empty(found.Releases);
    }
}

/// <summary>A Friday's run over the owned artists: what is new, and one line of counts.</summary>
public class ArtistReleaseRunTests
{
    private static Track Song(string title, string artist, string album) =>
        new($"{artist}-{title}", title, artist, album, artist, 1, 1, "Folk", TimeSpan.FromMinutes(4));

    [Fact]
    public async Task EachArtistIsAskedOnceAndTheLineIsCountsOnly()
    {
        var friday = new DateOnly(2026, 12, 18);
        var handler = new FakeHttpMessageHandler();
        handler.Respond("https://api.deezer.com/search/artist?q=Wren%20Abbott", """{"data":[{"id":77,"name":"Wren Abbott"}]}""");
        handler.Respond("https://api.deezer.com/artist/77/albums?limit=25",
            """{"data":[{"title":"Low Tide Letters","release_date":"2026-12-18"},{"title":"Old","release_date":"2001-01-01"}]}""");
        handler.Respond("https://api.deezer.com/search/artist?q=Ivo%20Marsh", """{"data":[]}""");
        Track[] library =
        [
            Song("A", "Wren Abbott", "Lighthouse Hours"), Song("B", "Wren Abbott", "Lighthouse Hours"),
            Song("C", "Ivo Marsh", "Tides"), Song("D", "Ivo Marsh", "Tides"),
            Song("E", "Dana Fell", "Single"),
        ];

        var run = await ArtistReleaseRun.FindAsync(
            new ArtistReleaseFinder(new HttpClient(handler)), library, CrateHistory.Empty, friday, CancellationToken.None);

        Assert.Equal(["Low Tide Letters"], run.Picks.Select(pick => pick.Title));
        Assert.Equal("NEW RELEASES 2 artists asked: 1 new, 1 no match, 0 failed", run.Line);
        Assert.DoesNotContain("Wren", run.Line);
        Assert.Equal(3, handler.Requests.Count);
    }
}
