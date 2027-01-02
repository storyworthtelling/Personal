using System.Net;
using System.Text.Json;
using Codex.Domain.Music;
using Codex.Infrastructure.Music;
using Storyworthtelling.Voice.Health;
using Xunit;

namespace Codex.Tests.Music;

/// <summary>Songs found through YouTube's Data API, which answers with videos.</summary>
public class YouTubeMusicCatalogClientTests
{
    private const string Api = "https://www.googleapis.com/youtube/v3/";
    private const string Label = "Provided to YouTube by A Label\n\nHarbour Light · Mara Lind · Sol\n\nLow Tide\n\n℗ 2020 A Label";

    private readonly FakeHttpMessageHandler handler = new();
    private readonly Health health = new();
    private readonly List<string> log = [];

    private YouTubeMusicCatalogClient Client() => new(new HttpClient(handler), "the-key", health, log.Add);

    private static object Video(string id, string title, string channel, string description, string length = "PT3M34S") => new
    {
        id, snippet = new { title, channelTitle = channel, description }, contentDetails = new { duration = length },
    };

    private void Finds(string query, int most, params object[] videos)
    {
        var ids = videos.Select(video => (string)video.GetType().GetProperty("id")!.GetValue(video)!).ToList();
        handler.Respond($"{Api}search?part=id&type=video&videoCategoryId=10&maxResults={most}&q={Uri.EscapeDataString(query)}",
            JsonSerializer.Serialize(new { items = ids.Select(videoId => new { id = new { videoId } }) }));
        Knows(videos, ids);
    }

    private void Knows(object[] videos, IEnumerable<string> ids) => handler.Respond(
        $"{Api}videos?part=snippet,contentDetails&maxResults=50&id={Uri.EscapeDataString(string.Join(',', ids))}",
        JsonSerializer.Serialize(new { items = videos }));

    [Fact]
    public async Task TheRecordingComesBeforeTheVideoOfIt()
    {
        Finds("harbour light", 25,
            Video("aaaaaaaaaaa", "Mara Lind - Harbour Light (Official Video)", "MaraLindVEVO", "Out now", "PT4M1S"),
            Video("bbbbbbbbbbb", "Harbour Light", "Mara Lind - Topic", Label));

        var tracks = await Client().SearchAsync("harbour light", CancellationToken.None);

        Assert.Equal(["ytm:bbbbbbbbbbb", "ytm:aaaaaaaaaaa"], tracks.Select(track => track.Id));
        Assert.Equal(("Harbour Light", "Mara Lind, Sol", "Low Tide"), (tracks[0].Title, tracks[0].ArtistName, tracks[0].AlbumName));
        Assert.Equal(TimeSpan.FromSeconds(214), tracks[0].Duration);
        Assert.Equal(TrackAvailability.Streaming, tracks[0].Availability);
        Assert.Equal(("Harbour Light", "Mara Lind"), (tracks[1].Title, tracks[1].ArtistName));
    }

    [Fact]
    public async Task ASongWhoseNamesAreKnownHasItsCoverWithoutAskingYouTube()
    {
        var song = new Track("ytm:aaaaaaaaaaa", "Harbour Light", "Mara Lind", "Low Tide", "Mara Lind", 0, 1, "", TimeSpan.Zero);

        Assert.Equal("https://i.ytimg.com/vi/aaaaaaaaaaa/hqdefault.jpg", await Client().CoverUrlAsync(song, CancellationToken.None));
        Assert.DoesNotContain(handler.Requests, asked => asked.RequestUri!.ToString().StartsWith(Api, StringComparison.Ordinal));
    }

    [Fact]
    public async Task TheKeyIsNeverInAnAddress()
    {
        await Client().SearchAsync("harbour light", CancellationToken.None);

        var asked = Assert.Single(handler.Requests);
        Assert.DoesNotContain("the-key", asked.RequestUri!.ToString());
        Assert.Equal("the-key", Assert.Single(asked.Headers.GetValues("X-Goog-Api-Key")));
    }

    [Fact]
    public async Task AVideoTakenDownIsntCarriedAndSilenceSaysNothing()
    {
        Knows([], ["aaaaaaaaaaa"]);

        Assert.Equal(StreamLookup.NotCarried, await Client().LookUpAsync("ytm:aaaaaaaaaaa", CancellationToken.None));
        Assert.Equal(StreamLookup.Unanswered, await Client().LookUpAsync("ytm:bbbbbbbbbbb", CancellationToken.None));
    }

    [Fact]
    public async Task ManySongsAreAskedAboutFiftyAtATime()
    {
        var ids = Enumerable.Range(0, 60).Select(n => $"song{n:0000000}").ToList();
        Knows([.. ids.Take(49).Select(id => Video(id, "Harbour Light", "Mara Lind - Topic", Label))], ids.Take(50));

        var answers = await Client().LookUpManyAsync([.. ids.Select(id => "ytm:" + id)], CancellationToken.None);

        Assert.Equal(2, handler.Requests.Count);
        Assert.Equal(50, answers.Count); // the second ask wasn't answered, which says nothing of its songs
        Assert.Equal("Harbour Light", answers["ytm:song0000000"].Track!.Title);
        Assert.Equal(StreamLookup.NotCarried, answers["ytm:song0000049"]);
    }

    [Fact]
    public async Task AnAlbumIsItsOwnRecordingsInTheRecordsOrder()
    {
        var song = Video("bbbbbbbbbbb", "Harbour Light", "Mara Lind - Topic", Label);
        Knows([song], ["bbbbbbbbbbb"]);
        Finds("Mara Lind Low Tide", 50, song,
            Video("ccccccccccc", "First Song", "Mara Lind - Topic", "Provided to YouTube by A Label\n\nFirst Song · Mara Lind\n\nLow Tide"),
            Video("ddddddddddd", "Another", "Mara Lind - Topic", "Provided to YouTube by A Label\n\nAnother · Mara Lind\n\nHigh Tide"),
            Video("eeeeeeeeeee", "Low Tide full album", "A Fan", "all of it"));
        handler.Respond("https://api.deezer.com/search/album?q=" + Uri.EscapeDataString("artist:\"Mara Lind\" album:\"Low Tide\""),
            """{"data":[{"id":7,"title":"Low Tide","artist":{"name":"Mara Lind"}}]}""");
        handler.Respond("https://api.deezer.com/album/7",
            """{"id":7,"cover_xl":"https://art.example.com/7.jpg","tracks":{"data":[{"title":"First Song"},{"title":"Harbour Light"}]}}""");

        var album = await Client().AlbumTracksAsync("ytm:bbbbbbbbbbb", CancellationToken.None);

        Assert.Equal([("First Song", 1), ("Harbour Light", 2)], album.Select(track => (track.Title, track.TrackNumber)));
        Assert.Equal("https://art.example.com/7.jpg", await Client().ArtworkUrlAsync("ytm:bbbbbbbbbbb", CancellationToken.None));
    }

    [Fact]
    public async Task AUsedUpDayIsNotTheKeysFault()
    {
        var search = $"{Api}search?part=id&type=video&videoCategoryId=10&maxResults=25&q=sol";
        handler.Respond(search, """{"error":{"errors":[{"reason":"quotaExceeded"}]}}""", status: HttpStatusCode.Forbidden);
        Assert.Empty(await Client().SearchAsync("sol", CancellationToken.None));
        Assert.Empty(health.Failing);
        Assert.Contains("used up", Assert.Single(log));

        handler.Respond(search, """{"error":{"status":"API_KEY_INVALID"}}""", status: HttpStatusCode.BadRequest);
        await Client().SearchAsync("sol", CancellationToken.None);
        Assert.Equal(["youtube"], health.Failing);
    }

    [Theory]
    [InlineData(HttpStatusCode.OK, true)]
    [InlineData(HttpStatusCode.Forbidden, false)]
    [InlineData(HttpStatusCode.InternalServerError, null)]
    public async Task TheKeyIsCheckedCheaply(HttpStatusCode status, bool? works)
    {
        handler.Respond(Api + "videos?part=id&id=dQw4w9WgXcQ", "{}", status: status);

        Assert.Equal(works, await Client().CheckAsync(CancellationToken.None));
    }

    [Fact]
    public async Task AListIsReadFromWhereThePageSends()
    {
        handler.Respond("https://www.youtube.com/watch_videos?video_ids=a,b", "", status: HttpStatusCode.RedirectMethod,
            headers: new Dictionary<string, string> { ["Location"] = "/watch?v=a&list=TLab_1" });
        var client = new HttpClient(handler);

        Assert.Equal("TLab_1", (await YouTubeMusicCatalogClient.ListOfAsync(client, ["a", "b"], CancellationToken.None)).List);
        Assert.Equal((null, "HTTP 404"), await YouTubeMusicCatalogClient.ListOfAsync(client, ["c", "d"], CancellationToken.None));
    }

    private sealed class Health : ICredentialHealthSink
    {
        public List<string> Failing { get; } = [];

        public void MarkOk(string credentialId)
        {
        }

        public void MarkFailing(string credentialId, string message) => Failing.Add(credentialId);
    }
}
