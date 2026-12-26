using System.Net;
using Codex.Domain.Music;
using Codex.Infrastructure.Music;
using Xunit;

namespace Codex.Tests.Music;

public class ArtistPhotoFinderTests
{
    private const string Artist = "The Lantern Choir";
    private const string MbSearch =
        "https://musicbrainz.org/ws/2/artist/?query=artist%3A%22The%20Lantern%20Choir%22&limit=5&fmt=json";
    private const string MbArtist = "https://musicbrainz.org/ws/2/artist/mb-1?inc=url-rels&fmt=json";
    private const string Site = "https://lanternchoir.example.com/";
    private const string SitePhoto = "https://lanternchoir.example.com/press.jpg";
    private const string TidalSearch =
        "https://openapi.tidal.com/v2/searchResults?filter%5Bquery%5D=The%20Lantern%20Choir&countryCode=US";
    private const string TidalResult = "https://openapi.tidal.com/v2/searchResults/sr-1?countryCode=US&include=artists";
    private const string TidalArtist = "https://openapi.tidal.com/v2/artists/t-7?countryCode=US&include=profileArt";
    private const string TidalPhoto = "https://resources.tidal.example.com/750.jpg";
    private const string DeezerSearch = "https://api.deezer.com/search/artist?q=The%20Lantern%20Choir";
    private const string DeezerPhoto = "https://cdn.deezer.example.com/images/artist/abc/1000x1000.jpg";

    private FakeHttpMessageHandler answers = new();

    private (ArtistPhotoFinder Finder, FakeHttpMessageHandler Handler) Build()
    {
        answers = new FakeHttpMessageHandler();
        return (new ArtistPhotoFinder(new HttpClient(answers)), answers);
    }

    private static void Picture(FakeHttpMessageHandler handler, string url, string body = "jpeg-bytes") =>
        handler.Respond(url, body, "image/jpeg");

    private static void SiteWithPhoto(FakeHttpMessageHandler handler)
    {
        handler.Respond(MbSearch, """{"artists":[{"id":"mb-1","name":"The Lantern Choir","score":100}]}""");
        handler.Respond(MbArtist, """
            {"relations":[
              {"type":"discogs","url":{"resource":"https://www.discogs.example.com/artist/1"}},
              {"type":"official homepage","ended":false,"url":{"resource":"https://lanternchoir.example.com/"}}]}
            """);
        handler.Respond(Site, """<html><head><meta property="og:image" content="/press.jpg"></head></html>""", "text/html");
        Picture(handler, SitePhoto, "site-photo");
    }

    private static void TidalWithPhoto(FakeHttpMessageHandler handler)
    {
        handler.Respond(TidalSearch, """{"data":[{"id":"sr-1","type":"searchResults"}]}""");
        handler.Respond(TidalResult, """
            {"data":{"id":"sr-1","type":"searchResults"},
             "included":[{"id":"t-9","type":"artists","attributes":{"name":"Lantern"}},
                         {"id":"t-7","type":"artists","attributes":{"name":"The Lantern Choir"}}]}
            """);
        handler.Respond(TidalArtist, """
            {"data":{"id":"t-7","type":"artists","attributes":{"name":"The Lantern Choir"}},
             "included":[{"id":"art-1","type":"artworks","attributes":{"files":[
               {"href":"https://resources.tidal.example.com/160.jpg","meta":{"width":160,"height":160}},
               {"href":"https://resources.tidal.example.com/750.jpg","meta":{"width":750,"height":750}},
               {"href":"https://resources.tidal.example.com/1080.jpg","meta":{"width":1080,"height":1080}}]}}]}
            """);
        Picture(handler, TidalPhoto, "tidal-photo");
    }

    private static void DeezerWithPhoto(FakeHttpMessageHandler handler)
    {
        handler.Respond(DeezerSearch, """
            {"data":[{"id":4,"name":"The Lantern Choir","picture_xl":"https://cdn.deezer.example.com/images/artist/abc/1000x1000.jpg"}]}
            """);
        Picture(handler, DeezerPhoto, "deezer-photo");
    }

    private Task<ArtistPhotoSearch> Find(ArtistPhotoFinder finder, string? token = "token", Func<byte[], bool>? usable = null) =>
        finder.FindAsync(Artist, new TidalArtistPictures(new HttpClient(answers), token, "US"), usable ?? (_ => true), CancellationToken.None);

    [Fact]
    public async Task TheArtistsOwnSiteComesFirst()
    {
        var (finder, handler) = Build();
        SiteWithPhoto(handler);
        TidalWithPhoto(handler);

        var found = await Find(finder);

        Assert.Equal(ArtistPhotoSource.ArtistSite, found.Source);
        Assert.Equal("site-photo", System.Text.Encoding.UTF8.GetString(found.Bytes!));
        Assert.DoesNotContain(handler.Requests, r => r.RequestUri!.Host == "openapi.tidal.com");
    }

    // MusicBrainz turns away a client that doesn't name itself; the name says nothing about whose phone it is.
    [Fact]
    public async Task MusicBrainzIsToldWhoIsAsking()
    {
        var (finder, handler) = Build();
        SiteWithPhoto(handler);

        await Find(finder);

        var asked = handler.Requests.First(r => r.RequestUri!.Host == "musicbrainz.org");
        Assert.Contains("Score", asked.Headers.UserAgent.ToString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task WithNoSiteTheMusicServiceAnswers()
    {
        var (finder, handler) = Build();
        handler.Respond(MbSearch, """{"artists":[{"id":"mb-1","name":"The Lantern Choir","score":100}]}""");
        handler.Respond(MbArtist, """{"relations":[]}""");
        TidalWithPhoto(handler);

        var found = await Find(finder);

        Assert.Equal(ArtistPhotoSource.Tidal, found.Source);
        Assert.Equal("tidal-photo", System.Text.Encoding.UTF8.GetString(found.Bytes!));
        Assert.Contains("site: no homepage", found.Steps);
        var tidal = handler.Requests.First(r => r.RequestUri!.Host == "openapi.tidal.com");
        Assert.Equal("Bearer token", tidal.Headers.Authorization!.ToString());
    }

    // MusicBrainz's search scores by likeness; a near name is someone else, and their site is not this artist's.
    [Fact]
    public async Task AnotherArtistWithANearNameIsNotThem()
    {
        var (finder, handler) = Build();
        handler.Respond(MbSearch, """{"artists":[{"id":"mb-2","name":"The Lantern Choirs","score":95}]}""");
        TidalWithPhoto(handler);

        var found = await Find(finder);

        Assert.Equal(ArtistPhotoSource.Tidal, found.Source);
        Assert.Contains("site: no match", found.Steps);
    }

    [Fact]
    public async Task AnEndedHomepageIsPassedOver()
    {
        var (finder, handler) = Build();
        handler.Respond(MbSearch, """{"artists":[{"id":"mb-1","name":"The Lantern Choir","score":100}]}""");
        handler.Respond(MbArtist, """{"relations":[{"type":"official homepage","ended":true,"url":{"resource":"https://old.example.com/"}}]}""");
        TidalWithPhoto(handler);

        var found = await Find(finder);

        Assert.Equal(ArtistPhotoSource.Tidal, found.Source);
        Assert.DoesNotContain(handler.Requests, r => r.RequestUri!.Host == "old.example.com");
    }

    [Fact]
    public async Task ASitePictureTooSmallToBeAPhotoGoesOnToTheService()
    {
        var (finder, handler) = Build();
        SiteWithPhoto(handler);
        TidalWithPhoto(handler);

        var found = await Find(finder, usable: bytes => System.Text.Encoding.UTF8.GetString(bytes) != "site-photo");

        Assert.Equal(ArtistPhotoSource.Tidal, found.Source);
        Assert.Contains("site: picture unusable", found.Steps);
    }

    [Fact]
    public async Task WithoutATidalSignInDeezerAnswers()
    {
        var (finder, handler) = Build();
        handler.Respond(MbSearch, """{"artists":[]}""");
        DeezerWithPhoto(handler);

        var found = await Find(finder, token: null);

        Assert.Equal(ArtistPhotoSource.Deezer, found.Source);
        Assert.Contains("tidal: not signed in", found.Steps);
        Assert.DoesNotContain(handler.Requests, r => r.RequestUri!.Host == "openapi.tidal.com");
    }

    // Apple's catalogue answers with Score's own token, signed in or not; its picture's address leaves the size to fill in.
    [Fact]
    public async Task AppleMusicsPictureIsAskedForAtAPagesSize()
    {
        var (finder, handler) = Build();
        handler.Respond(MbSearch, """{"artists":[]}""");
        handler.Respond("https://api.music.apple.com/v1/catalog/us/search?types=artists&limit=5&term=The%20Lantern%20Choir", """
            {"results":{"artists":{"data":[
              {"id":"1","type":"artists","attributes":{"name":"Lantern"}},
              {"id":"2","type":"artists","attributes":{"name":"The Lantern Choir",
                "artwork":{"url":"https://art.example.com/{w}x{h}bb.jpg","width":2400,"height":2400}}}]}}}
            """);
        Picture(handler, "https://art.example.com/1000x1000bb.jpg", "apple-photo");

        var found = await finder.FindAsync(
            Artist, new AppleMusicCatalogClient(new HttpClient(handler), "token", "us"), _ => true, CancellationToken.None);

        Assert.Equal(ArtistPhotoSource.AppleMusic, found.Source);
        Assert.Equal("apple-photo", System.Text.Encoding.UTF8.GetString(found.Bytes!));
        Assert.Contains("apple: found", found.Steps);
    }

    [Fact]
    public async Task WithNoServiceSetUpTheLookGoesStraightOn()
    {
        var (finder, handler) = Build();
        handler.Respond(MbSearch, """{"artists":[]}""");
        DeezerWithPhoto(handler);

        var found = await finder.FindAsync(Artist, null, _ => true, CancellationToken.None);

        Assert.Equal(["site: no match", "deezer: found"], found.Steps);
    }

    // Deezer gives every artist a picture address; one with no picture has an empty hash in it and shows a silhouette.
    [Fact]
    public async Task DeezersEmptySilhouetteIsNoPhoto()
    {
        var (finder, handler) = Build();
        handler.Respond(MbSearch, """{"artists":[]}""");
        handler.Respond(DeezerSearch, """
            {"data":[{"id":4,"name":"The Lantern Choir","picture_xl":"https://cdn.deezer.example.com/images/artist//1000x1000.jpg"}]}
            """);

        var found = await Find(finder, token: null);

        Assert.Null(found.Source);
        Assert.Contains("deezer: no picture", found.Steps);
    }

    [Fact]
    public async Task AFailureAnywhereIsNoPhotoNeverAnException()
    {
        var (finder, handler) = Build();
        handler.Respond(MbSearch, "oops", status: HttpStatusCode.ServiceUnavailable);
        handler.Respond(TidalSearch, "{", status: HttpStatusCode.OK);
        handler.Respond(DeezerSearch, "not json");

        var found = await Find(finder);

        Assert.Null(found.Source);
        Assert.Null(found.Bytes);
        Assert.Equal(3, found.Steps.Count);
        Assert.False(found.Answered); // so the phone looks again next time, rather than noting "none" for a month
    }

    [Fact]
    public async Task ASourceThatAnsweredWithNothingCountsAsAnswered()
    {
        var (finder, handler) = Build();
        handler.Respond(MbSearch, """{"artists":[]}""");

        var found = await Find(finder, token: null);

        Assert.Null(found.Source);
        Assert.True(found.Answered);
    }

    // A page that answers with a web page, not a picture, is no photo.
    [Fact]
    public async Task AnAddressThatIsNotAPictureIsRefused()
    {
        var (finder, handler) = Build();
        SiteWithPhoto(handler);
        handler.Respond(SitePhoto, "<html></html>", "text/html");
        handler.Respond(TidalSearch, """{"data":[]}""");
        handler.Respond(DeezerSearch, """{"data":[]}""");

        var found = await Find(finder);

        Assert.Null(found.Source);
    }

    // The steps reach the log, so they name sources and outcomes and never the artist.
    [Fact]
    public async Task TheStepsNeverNameTheArtist()
    {
        var (finder, handler) = Build();
        handler.Respond(MbSearch, """{"artists":[]}""");

        var found = await Find(finder);

        Assert.All(found.Steps, step => Assert.DoesNotContain("Lantern", step, StringComparison.OrdinalIgnoreCase));
    }
}
