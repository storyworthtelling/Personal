using System.Net;
using Codex.Domain.Music;
using Codex.Infrastructure.Music;
using Codex.Infrastructure.Podcasts;
using Xunit;

namespace Codex.Tests.Music;

public class PickCoverFinderTests
{
    private const string AlbumSearch =
        "https://api.deezer.com/search/album?q=artist%3A%22Mara%20Lind%22%20album%3A%22Sleeping%20Fox%22";
    private const string TrackSearch =
        "https://api.deezer.com/search?q=artist%3A%22Mara%20Lind%22%20track%3A%22Low%20Field%22";
    private const string Album = "https://api.deezer.com/album/42";
    private const string Cover = "https://cdn.deezer.example.com/images/cover/abc/1000x1000.jpg";

    private sealed class FakeShows(params PodcastSearchResult[] shows) : IPodcastSearch
    {
        public string? Asked { get; private set; }

        public Task<IReadOnlyList<PodcastSearchResult>> SearchAsync(string query, CancellationToken cancellationToken)
        {
            Asked = query;
            return Task.FromResult<IReadOnlyList<PodcastSearchResult>>(shows);
        }
    }

    private static (PickCoverFinder Finder, FakeHttpMessageHandler Handler) Build(IPodcastSearch? shows = null)
    {
        var handler = new FakeHttpMessageHandler();
        return (new PickCoverFinder(new HttpClient(handler), shows ?? new FakeShows()), handler);
    }

    private static void TheAlbum(FakeHttpMessageHandler handler) =>
        handler.Respond(Album, $$"""{"id":42,"title":"Sleeping Fox","nb_tracks":10,"release_date":"2026-12-04","cover_xl":"{{Cover}}"}""");

    [Fact]
    public async Task AnAlbumIsFoundByNameWithItsCoverSongsAndDate()
    {
        var (finder, handler) = Build();
        handler.Respond(AlbumSearch, $$"""
            {"data":[
              {"id":7,"title":"Sleeping Fox (Live)","artist":{"name":"Mara Lind"},"cover_xl":"https://x.example.com/no.jpg"},
              {"id":42,"title":"Sleeping Fox","artist":{"name":"Mara Lind"},"cover_xl":"{{Cover}}"}]}
            """);
        TheAlbum(handler);
        handler.Respond(Cover, "jpeg-bytes", "image/jpeg");

        var found = await finder.FindAsync(new Recommendation("Sleeping Fox", "Mara Lind", Kind: DiscoveryKind.Album), CancellationToken.None);

        Assert.Equal("found", found.Outcome);
        Assert.Equal("jpeg-bytes", System.Text.Encoding.UTF8.GetString(found.Picture!));
        Assert.Equal(10, found.Songs);
        Assert.Equal(new DateOnly(2026, 12, 4), found.Released);
        Assert.True(found.Answered);
    }

    [Fact]
    public async Task AnAlbumBySomeoneElseIsNotTaken()
    {
        var (finder, handler) = Build();
        handler.Respond(AlbumSearch, """{"data":[{"id":42,"title":"Sleeping Fox","artist":{"name":"Another Band"}}]}""");

        var found = await finder.FindAsync(new Recommendation("Sleeping Fox", "Mara Lind", Kind: DiscoveryKind.Album), CancellationToken.None);

        Assert.Equal("no match", found.Outcome);
        Assert.Null(found.Picture);
        Assert.True(found.Answered);
    }

    [Fact]
    public async Task ASongTakesItsAlbumsCoverAndName()
    {
        var (finder, handler) = Build();
        handler.Respond(TrackSearch, """
            {"data":[{"title":"Low Field","artist":{"name":"Mara Lind"},"album":{"id":42,"title":"Sleeping Fox"}}]}
            """);
        TheAlbum(handler);
        handler.Respond(Cover, "jpeg-bytes", "image/jpeg");

        var found = await finder.FindAsync(new Recommendation("Low Field", "Mara Lind", Kind: DiscoveryKind.Song), CancellationToken.None);

        Assert.Equal("found", found.Outcome);
        Assert.Equal("Sleeping Fox", found.Album);
        Assert.NotNull(found.Picture);
    }

    [Fact]
    public async Task AShowTakesItsDirectoryArtwork()
    {
        var shows = new FakeShows(
            new PodcastSearchResult("Another Show", "Someone", "https://feeds.example.com/a", "https://art.example.com/a.jpg"),
            new PodcastSearchResult("Field Notes", "Paper Radio", "https://feeds.example.com/f", "https://art.example.com/f.jpg"));
        var (finder, handler) = Build(shows);
        handler.Respond("https://art.example.com/f.jpg", "show-art", "image/jpeg");

        var found = await finder.FindAsync(new Recommendation("Field Notes", "Paper Radio", Kind: DiscoveryKind.Podcast), CancellationToken.None);

        Assert.Equal("Field Notes", shows.Asked);
        Assert.Equal("show-art", System.Text.Encoding.UTF8.GetString(found.Picture!));
    }

    [Fact]
    public async Task APictureThatIsNotAnImageIsPassedOverButTheRestIsKept()
    {
        var (finder, handler) = Build();
        handler.Respond(AlbumSearch, """{"data":[{"id":42,"title":"Sleeping Fox","artist":{"name":"Mara Lind"}}]}""");
        TheAlbum(handler);
        handler.Respond(Cover, "<html/>", "text/html");

        var found = await finder.FindAsync(new Recommendation("Sleeping Fox", "Mara Lind", Kind: DiscoveryKind.Album), CancellationToken.None);

        Assert.Equal("picture unusable", found.Outcome);
        Assert.Null(found.Picture);
        Assert.Equal(10, found.Songs);
    }

    [Fact]
    public async Task ACatalogueThatDoesNotAnswerIsNotNothingFound()
    {
        var (finder, handler) = Build();
        handler.Respond(AlbumSearch, "down", "text/plain", HttpStatusCode.ServiceUnavailable);

        var found = await finder.FindAsync(new Recommendation("Sleeping Fox", "Mara Lind", Kind: DiscoveryKind.Album), CancellationToken.None);

        Assert.False(found.Answered);
        Assert.Equal("failed (HttpRequestException)", found.Outcome);
    }
}
