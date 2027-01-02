using System.Net;
using System.Text;

namespace Storyworthtelling.Cast.Tests;

/// <summary>How a queue is handed to YouTube's own player, against a made-up YouTube.</summary>
public sealed class YouTubeLoungeTests
{
    private static readonly YouTubeScreen Kitchen = new("screen-1", Music: true);

    private readonly FakeYouTube web = new();
    private readonly YouTubeLounge lounge;

    public YouTubeLoungeTests() => lounge = new(new HttpClient(web));

    [Fact]
    public async Task AQueueIsSetFromTheSecondAskedForAndFollowedByTheRest()
    {
        await lounge.SetAsync(Kitchen, ["aaa", "bbb", "ccc"], TimeSpan.FromSeconds(42.5), default);

        Assert.Equal("screen-1", web.Asked[0].Form["screen_ids"]);
        var (url, form, token) = web.Asked[^1];
        Assert.Contains("SID=sid-1", url, StringComparison.Ordinal);
        Assert.Contains("gsessionid=gs-1", url, StringComparison.Ordinal);
        Assert.Equal("token-1", token);
        Assert.Equal("2", form["count"]);
        Assert.Equal("setPlaylist", form["req0__sc"]);
        Assert.Equal("aaa", form["req0_videoId"]);
        Assert.Equal("aaa,bbb,ccc", form["req0_videoIds"]);
        Assert.Equal("42.5", form["req0_currentTime"]);
        Assert.Equal("DISABLED", form["req1_autoplayMode"]); // or it goes on to songs of its own

        // Its player isn't told without these.
        var hello = web.Asked[^2].Form;
        Assert.Equal(("m", "que"), (hello["theme"], hello["capabilities"]));

        await lounge.SetAsync(Kitchen with { Music = false }, ["aaa"], TimeSpan.Zero, default);
        Assert.Equal("cl", web.Asked[^2].Form["theme"]);
    }

    [Fact]
    public async Task ASpeakerIsAskedForItsTokenOnce()
    {
        await lounge.SetAsync(Kitchen, ["aaa"], TimeSpan.Zero, default);
        await lounge.ChangeAsync(Kitchen, ["bbb"], ["ccc"], default);

        Assert.Single(web.Asked, asked => asked.Form.ContainsKey("screen_ids"));
        var form = web.Asked[^1].Form;
        Assert.Equal(["removeVideo", "bbb", "addVideo", "ccc"], [form["req0__sc"], form["req0_videoId"], form["req1__sc"], form["req1_videoId"]]);
    }

    [Fact]
    public async Task ATokenThatHasRunOutIsAskedForAgain()
    {
        await lounge.SetAsync(Kitchen, ["aaa"], TimeSpan.Zero, default);
        web.Refusals = 1;
        await lounge.ChangeAsync(Kitchen, [], ["ccc"], default);

        Assert.Equal(2, web.Asked.Count(asked => asked.Form.ContainsKey("screen_ids")));
        Assert.Equal("token-2", web.Asked[^1].Token);
    }

    [Fact]
    public async Task ANoIsAFailure()
    {
        web.Refusals = 100;
        await Assert.ThrowsAsync<HttpRequestException>(() => lounge.SetAsync(Kitchen, ["aaa"], TimeSpan.Zero, default));
    }

    private sealed class FakeYouTube : HttpMessageHandler
    {
        private int tokens;
        private int binds;

        public List<(string Url, Dictionary<string, string> Form, string? Token)> Asked { get; } = [];

        public int Refusals { get; set; }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellation)
        {
            var form = (await request.Content!.ReadAsStringAsync(cancellation)).Split('&').Select(pair => pair.Split('='))
                .ToDictionary(pair => WebUtility.UrlDecode(pair[0]), pair => WebUtility.UrlDecode(pair[1]));
            var url = request.RequestUri!.ToString();
            Asked.Add((url, form, request.Headers.TryGetValues("X-YouTube-LoungeId-Token", out var token) ? token.Single() : null));
            if (url.Contains("get_lounge_token_batch", StringComparison.Ordinal))
            {
                return Say($$"""{"screens":[{"screenId":"screen-1","loungeToken":"token-{{++tokens}}"}]}""");
            }

            if (Refusals > 0)
            {
                Refusals--;
                return new(HttpStatusCode.Unauthorized);
            }

            if (url.Contains("SID=", StringComparison.Ordinal))
            {
                return Say("ok");
            }

            binds++;
            return Say($$"""
                99
                [[0,["c","sid-{{binds}}","",8]]
                ,[1,["S","gs-{{binds}}"]]
                ,[2,["loungeStatus",{}]]]
                """);
        }

        private static HttpResponseMessage Say(string words) => new(HttpStatusCode.OK) { Content = new StringContent(words, Encoding.UTF8) };
    }
}

/// <summary>YouTube's player told of as Google's own is, whatever it calls its songs and however it goes on.</summary>
public sealed class YouTubePlayerTests
{
    private readonly FakeScreen screen = new();
    private readonly FakeQueue queue = new();
    private readonly YouTubePlayer player;

    public YouTubePlayerTests() => player = new(screen, queue, TimeSpan.FromMilliseconds(50));

    private static CastSong Song(string id, int n) => new(YouTubePlayer.Address(n, id), id, null, null, null, TimeSpan.Zero, null);

    private static readonly CastSong[] Three = [Song("aaa", 1), Song("bbb", 2), Song("ccc", 3)];

    private string? Playing => Three.FirstOrDefault(song => song.Address == player.Status.Address)?.Title;

    [Fact]
    public async Task ItGoesThroughItsSongsByTheirAddresses()
    {
        await player.PlayAsync(Three, TimeSpan.FromSeconds(7));
        Assert.Equal(["aaa", "bbb", "ccc"], queue.Ids);
        Assert.Equal(TimeSpan.FromSeconds(7), queue.At);
        Assert.Null(Playing);

        screen.Say("aaa", CastState.Playing, 7);
        Assert.Equal("aaa", Playing);
        screen.Say("bbb", CastState.Buffering);
        Assert.Equal("bbb", Playing);
    }

    // What the speaker had on before is not the song asked for.
    [Fact]
    public async Task TheSongBeforeIsntTakenForTheNewOne()
    {
        screen.Say("old", CastState.Playing);
        await player.PlayAsync(Three, TimeSpan.Zero);
        screen.Say("old", CastState.Playing);
        screen.Say("old", CastState.Idle, why: IdleReason.Interrupted);
        Assert.Null(Playing);
        screen.Say("aaa", CastState.Playing);
        Assert.Equal("aaa", Playing);
    }

    // A song may come up under another id, its video's or an ad's.
    [Fact]
    public async Task AnotherIdInItsPlaceIsTheSong()
    {
        await player.PlayAsync(Three, TimeSpan.Zero);
        screen.Say("video-of-aaa", CastState.Playing);
        Assert.Equal("aaa", Playing);
        screen.Say("aaa", CastState.Playing);
        Assert.Equal("aaa", Playing);
        screen.Say("video-of-bbb", CastState.Playing);
        screen.Say("video-of-bbb", CastState.Paused);
        Assert.Equal("bbb", Playing);
        screen.Say("ccc", CastState.Playing);
        Assert.Equal("ccc", Playing);
    }

    [Fact]
    public async Task ASongOfYouTubesOwnAfterTheLastIsStopped()
    {
        await player.PlayAsync([Three[0]], TimeSpan.Zero);
        screen.Say("aaa", CastState.Playing, 100);
        screen.Say("something-like-it", CastState.Playing);

        Assert.Equal((CastState.Idle, IdleReason.Finished, false), (player.Status.State, player.Status.Why, player.Status.MoreComing));
        Assert.Equal("aaa", Playing);
        Assert.Equal(1, screen.Pauses);
        screen.Say("something-like-it", CastState.Paused);
        Assert.Equal(CastState.Idle, player.Status.State);
    }

    [Fact]
    public async Task HeldAtTheVeryEndOfTheLastItIsOver()
    {
        await player.PlayAsync([Three[0]], TimeSpan.Zero);
        screen.Say("aaa", CastState.Paused, 100);
        Assert.Equal(CastState.Paused, player.Status.State);
        screen.Say("aaa", CastState.Paused, 199.5);
        Assert.Equal(IdleReason.Finished, player.Status.Why);
    }

    [Fact]
    public async Task BetweenTwoSongsItIsOnItsWayAndThenItIsStuck()
    {
        await player.PlayAsync(Three, TimeSpan.Zero);
        screen.Say("aaa", CastState.Playing);
        var stuck = new TaskCompletionSource();
        player.StatusChanged += () =>
        {
            if (player.Status is { State: CastState.Idle, MoreComing: false })
            {
                stuck.TrySetResult();
            }
        };
        screen.Say("aaa", CastState.Idle, 200, IdleReason.Finished);
        Assert.True(player.Status.MoreComing);

        await stuck.Task.WaitAsync(TimeSpan.FromSeconds(10));
        Assert.Equal(IdleReason.Finished, player.Status.Why);
    }

    [Fact]
    public async Task OnlyWhatChangedOfWhatComesNextIsSent()
    {
        await player.PlayAsync(Three, TimeSpan.Zero);
        screen.Say("aaa", CastState.Playing);
        await player.FollowWithAsync([Song("bbb", 4), Song("ddd", 5)]);

        Assert.Equal(["ccc"], queue.Removed);
        Assert.Equal(["ddd"], queue.Added);
        screen.Say("bbb", CastState.Playing);
        Assert.Equal(YouTubePlayer.Address(4, "bbb"), player.Status.Address);
    }

    // YouTube keeps no song twice: what it has ends where one comes round again, and it says so, to be given the rest.
    [Fact]
    public async Task ASongThatComesRoundAgainIsLeftForTheNextHandOver()
    {
        await player.PlayAsync([Three[0], Three[1], Song("aaa", 3), Three[2]], TimeSpan.Zero);
        Assert.Equal(["aaa", "bbb"], queue.Ids);
        await player.AddAsync([Song("ddd", 5)]);
        Assert.Empty(queue.Added);

        screen.Say("bbb", CastState.Playing);
        Assert.Equal("bbb", Playing);
        screen.Say("bbb", CastState.Idle, 200, IdleReason.Finished);
        Assert.Equal((IdleReason.Finished, false), (player.Status.Why, player.Status.MoreComing));
    }

    [Fact]
    public async Task ASkipStartsItsQueueThere()
    {
        await player.PlayAsync(Three, TimeSpan.Zero);
        screen.Say("aaa", CastState.Playing);
        player.Jump(2);

        Assert.Equal(["ccc"], queue.Ids);
        screen.Say("aaa", CastState.Playing); // still, for a moment
        screen.Say("ccc", CastState.Playing);
        Assert.Equal("ccc", Playing);

        player.Jump(-1);
        Assert.Equal(["bbb", "ccc"], queue.Ids);
        screen.Say("bbb", CastState.Playing);
        Assert.Equal("bbb", Playing);
    }

    [Fact]
    public async Task WithSomethingElseOnTheSpeakerItSaysNothingAndTouchesNothing()
    {
        await player.PlayAsync(Three, TimeSpan.Zero);
        screen.Say("aaa", CastState.Playing);
        screen.ShowsYouTube = false;
        screen.Say("http://192.0.2.1/one-of-yours", CastState.Playing);
        player.Pause();

        Assert.Equal(CastStatus.Nothing, player.Status);
        Assert.Equal(0, screen.Pauses);
    }

    private sealed class FakeScreen : IYouTubeSpeaker
    {
        public CastStatus Status { get; private set; } = CastStatus.Nothing;

        public bool ShowsYouTube { get; set; } = true;

        public int Pauses { get; private set; }

        public event Action? StatusChanged;

        public Task<YouTubeScreen?> OpenYouTubeAsync(CancellationToken cancellation) =>
            Task.FromResult<YouTubeScreen?>(new("screen-1", Music: true));

        public void Resume()
        {
        }

        public void Pause() => Pauses++;

        public void Seek(TimeSpan at)
        {
        }

        public void Say(string id, CastState state, double at = 0, IdleReason why = IdleReason.None)
        {
            Status = new(1, state, why, id, TimeSpan.FromSeconds(at), TimeSpan.FromSeconds(200), 1, false, DateTimeOffset.UnixEpoch);
            StatusChanged?.Invoke();
        }
    }

    private sealed class FakeQueue : IYouTubeQueue
    {
        public IReadOnlyList<string> Ids { get; private set; } = [];

        public TimeSpan At { get; private set; }

        public IReadOnlyList<string> Removed { get; private set; } = [];

        public IReadOnlyList<string> Added { get; private set; } = [];

        public Task SetAsync(YouTubeScreen screen, IReadOnlyList<string> ids, TimeSpan at, CancellationToken cancellation)
        {
            (Ids, At) = (ids, at);
            return Task.CompletedTask;
        }

        public Task ChangeAsync(YouTubeScreen screen, IReadOnlyList<string> removed, IReadOnlyList<string> added, CancellationToken cancellation)
        {
            (Removed, Added) = (removed, added);
            return Task.CompletedTask;
        }
    }
}
