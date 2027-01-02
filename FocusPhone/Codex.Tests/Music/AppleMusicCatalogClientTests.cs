using System.Net;
using Codex.Domain.Music;
using Codex.Infrastructure.Music;
using Xunit;

namespace Codex.Tests.Music;

public class AppleMusicCatalogClientTests
{
    private const string Catalog = "https://api.music.apple.com/v1/catalog/us/";
    private const string Song = """
        {"id":"101","type":"songs","attributes":{"name":"Harbour Light","artistName":"Mara Lind","albumName":"Low Tide",
         "trackNumber":3,"discNumber":1,"durationInMillis":214000,"genreNames":["Folk","Music"],
         "artwork":{"url":"https://art.example.com/{w}x{h}bb.jpg","width":3000,"height":3000},
         "playParams":{"id":"101","kind":"song"}},
         "relationships":{"albums":{"data":[{"id":"900","type":"albums"}]}}}
        """;

    private readonly FakeHttpMessageHandler handler = new();

    private AppleMusicCatalogClient Client() => new(new HttpClient(handler), "developer", "us");

    [Fact]
    public async Task ASearchReadsEachSong()
    {
        handler.Respond(Catalog + "search?types=songs&limit=25&term=harbour%20light",
            """{"results":{"songs":{"data":[""" + Song + "]}}}");

        var track = Assert.Single(await Client().SearchAsync(" harbour light ", CancellationToken.None));

        Assert.Equal(new Track("apple:101", "Harbour Light", "Mara Lind", "Low Tide", "Mara Lind", 3, 1, "Folk",
            TimeSpan.FromMilliseconds(214000), Availability: TrackAvailability.Streaming), track);
        Assert.Equal("Bearer developer", handler.Requests[0].Headers.Authorization!.ToString());
        Assert.False(handler.Requests[0].Headers.Contains("Music-User-Token"));
    }

    // A song Apple lists and doesn't stream here has no play parameters; offering it would offer a song that can't start.
    [Fact]
    public async Task ASongThatCantBePlayedIsntOffered()
    {
        handler.Respond(Catalog + "search?types=songs&limit=25&term=tide",
            """{"results":{"songs":{"data":[{"id":"5","type":"songs","attributes":{"name":"Tide"}}]}}}""");

        Assert.Empty(await Client().SearchAsync("tide", CancellationToken.None));
    }

    [Theory]
    [InlineData("{}")]
    [InlineData("not json")]
    [InlineData("""{"results":{}}""")]
    public async Task ASearchThatFindsNothingOrCantBeReadIsEmpty(string body)
    {
        handler.Respond(Catalog + "search?types=songs&limit=25&term=tide", body);

        Assert.Empty(await Client().SearchAsync("tide", CancellationToken.None));
        Assert.Empty(await Client().SearchAsync("  ", CancellationToken.None));
    }

    [Fact]
    public async Task ASongsAlbumComesWholeInItsOwnOrder()
    {
        handler.Respond(Catalog + "songs/101?include=albums", $$"""{"data":[{{Song}}]}""");
        handler.Respond(Catalog + "albums/900", """
            {"data":[{"id":"900","type":"albums","attributes":{"name":"Low Tide","artistName":"Mara Lind & Friends"},
              "relationships":{"tracks":{"data":[
                {"id":"99","type":"songs","attributes":{"name":"One","artistName":"Mara Lind","trackNumber":1,"playParams":{"id":"99"}}},
                {"id":"77","type":"music-videos","attributes":{"name":"One (video)","playParams":{"id":"77"}}},
                {"id":"100","type":"songs","attributes":{"name":"Two","artistName":"Mara Lind","trackNumber":2,"playParams":{"id":"100"}}}]}}}]}
            """);

        var tracks = await Client().AlbumTracksAsync("apple:101", CancellationToken.None);

        Assert.Equal(["apple:99", "apple:100"], tracks.Select(track => track.Id));
        Assert.All(tracks, track => Assert.Equal("Mara Lind & Friends", track.AlbumArtist));
    }

    [Fact]
    public async Task ACoverIsAskedForNoLargerThanItIs()
    {
        handler.Respond(Catalog + "songs/101", $$"""{"data":[{{Song}}]}""");
        handler.Respond(Catalog + "songs/7", """
            {"data":[{"id":"7","type":"songs","attributes":{"name":"Small",
              "artwork":{"url":"https://art.example.com/{w}x{h}{c}.{f}","width":300,"height":300}}}]}
            """);

        Assert.Equal("https://art.example.com/600x600bb.jpg", await Client().ArtworkUrlAsync("apple:101", CancellationToken.None));
        Assert.Equal("https://art.example.com/300x300bb.jpg", await Client().ArtworkUrlAsync("apple:7", CancellationToken.None));
        Assert.Null(await Client().ArtworkUrlAsync("apple:8", CancellationToken.None));
    }

    // Only Apple saying so strikes a saved song off; being offline or turned away doesn't.
    [Fact]
    public async Task NotCarriedAndNotAnsweredAreDifferent()
    {
        handler.Respond(Catalog + "songs/101", $$"""{"data":[{{Song}}]}""");
        handler.Respond(Catalog + "songs/3", "{}", status: HttpStatusCode.TooManyRequests);

        Assert.Equal("apple:101", (await Client().LookUpAsync("apple:101", CancellationToken.None)).Track!.Id);
        Assert.Equal(StreamLookup.NotCarried, await Client().LookUpAsync("apple:2", CancellationToken.None));
        Assert.Equal(StreamLookup.Unanswered, await Client().LookUpAsync("apple:3", CancellationToken.None));
    }

    [Fact]
    public async Task ManySongsAreOneAsk()
    {
        handler.Respond(Catalog + "songs?ids=101,2", "{\"data\":[" + Song + "]}");

        var answers = await Client().LookUpManyAsync(["apple:101", "apple:2"], CancellationToken.None);

        Assert.Equal("Harbour Light", answers["apple:101"].Track!.Title);
        Assert.Equal(StreamLookup.NotCarried, answers["apple:2"]);
        Assert.Empty(await Client().LookUpManyAsync(["apple:3"], CancellationToken.None));
    }

    [Theory]
    [InlineData(HttpStatusCode.OK, AppleKeyCheck.Works)]
    [InlineData(HttpStatusCode.Unauthorized, AppleKeyCheck.Refused)]
    [InlineData(HttpStatusCode.Forbidden, AppleKeyCheck.Refused)]
    [InlineData(HttpStatusCode.InternalServerError, AppleKeyCheck.Unreachable)]
    public async Task TheKeyIsCheckedAgainstApple(HttpStatusCode status, AppleKeyCheck expected)
    {
        handler.Respond("https://api.music.apple.com/v1/storefronts/us", "{}", status: status);

        Assert.Equal(expected, await Client().CheckAsync(CancellationToken.None));
    }

    // Apple's player says REQUEST_ERROR for a key Apple turned away (seen with its own script, Dec 2026).
    [Theory]
    [InlineData(HttpStatusCode.Unauthorized, HttpStatusCode.Unauthorized, StreamFailure.KeyRefused)]
    [InlineData(HttpStatusCode.OK, HttpStatusCode.Forbidden, StreamFailure.NotSignedIn)]
    [InlineData(HttpStatusCode.OK, HttpStatusCode.OK, StreamFailure.Retryable)]
    [InlineData(HttpStatusCode.InternalServerError, HttpStatusCode.InternalServerError, StreamFailure.Retryable)]
    public async Task AVagueFailureIsTracedToWhatAppleRefused(HttpStatusCode key, HttpStatusCode person, StreamFailure expected)
    {
        handler.Respond("https://api.music.apple.com/v1/storefronts/us", "{}", status: key);
        handler.Respond("https://api.music.apple.com/v1/me/storefront", "{}", status: person);

        Assert.Equal(expected, await Client().ExplainAsync(StreamFailure.Retryable, "person", CancellationToken.None));
    }

    [Fact]
    public async Task AFailureAlreadyPlainIsntAskedAbout()
    {
        Assert.Equal(StreamFailure.NotInRegion, await Client().ExplainAsync(StreamFailure.NotInRegion, "person", CancellationToken.None));
        Assert.Empty(handler.Requests);
    }

    [Fact]
    public async Task TheSignedInPersonsCountryIsTheirOwn()
    {
        handler.Respond("https://api.music.apple.com/v1/me/storefront", """{"data":[{"id":"gb","type":"storefronts"}]}""");

        Assert.Equal("gb", await Client().StorefrontOfAsync("person", CancellationToken.None));
        Assert.Equal("person", Assert.Single(handler.Requests[0].Headers.GetValues("Music-User-Token")));
    }
}
