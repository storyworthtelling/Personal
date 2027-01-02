using System.Net;
using System.Net.Http.Headers;

namespace Storyworthtelling.Cast.Tests;

/// <summary>Songs fetched over the network as a speaker fetches them.</summary>
public sealed class SongServerTests : IAsyncLifetime
{
    private static readonly byte[] Song = [.. "fLaC"u8, .. Enumerable.Range(0, 200_000).Select(n => (byte)(n * 7))];

    private readonly List<Exception> failures = [];
    private readonly HttpClient speaker = new();
    private readonly SongServer server;

    public SongServerTests() => server = new(IPAddress.Loopback, failures.Add);

    public Task InitializeAsync() => Task.CompletedTask;

    public async Task DisposeAsync()
    {
        speaker.Dispose();
        await server.DisposeAsync();
    }

    private static Task<SongBytes> Open(long from, CancellationToken cancellation) =>
        from >= Song.Length ? throw new ArgumentOutOfRangeException(nameof(from))
        : Task.FromResult(new SongBytes(new MemoryStream(Song[(int)from..]), Song.Length));

    [Fact]
    public async Task ASongIsSentWholeWithWhatItIs()
    {
        using var answer = await speaker.GetAsync(server.Serve(Open));

        Assert.Equal(HttpStatusCode.OK, answer.StatusCode);
        Assert.Equal("audio/flac", answer.Content.Headers.ContentType!.MediaType);
        Assert.Equal(Song, await answer.Content.ReadAsByteArrayAsync());
    }

    [Theory]
    [InlineData(0L, 99L)]
    [InlineData(70_000L, null)]
    [InlineData(199_000L, 999_999L)]
    public async Task PartOfASongIsThatPart(long from, long? to)
    {
        using var ask = new HttpRequestMessage(HttpMethod.Get, server.Serve(Open)) { Headers = { Range = new RangeHeaderValue(from, to) } };
        using var answer = await speaker.SendAsync(ask);

        var last = Math.Min(to ?? long.MaxValue, Song.Length - 1);
        Assert.Equal(HttpStatusCode.PartialContent, answer.StatusCode);
        Assert.Equal(new ContentRangeHeaderValue(from, last, Song.Length), answer.Content.Headers.ContentRange);
        Assert.Equal(Song[(int)from..(int)(last + 1)], await answer.Content.ReadAsByteArrayAsync());
    }

    [Fact]
    public async Task PastTheEndIsSaidToBe()
    {
        using var ask = new HttpRequestMessage(HttpMethod.Get, server.Serve(Open)) { Headers = { Range = new RangeHeaderValue(Song.Length, null) } };
        using var answer = await speaker.SendAsync(ask);

        Assert.Equal(HttpStatusCode.RequestedRangeNotSatisfiable, answer.StatusCode);
    }

    [Fact]
    public async Task OnlyAnAddressItGaveOutOpensAnything()
    {
        var address = server.Serve(Open);
        using var guess = await speaker.GetAsync(address[..^4] + "0000");
        using var root = await speaker.GetAsync(new Uri(new Uri(address), "/"));
        server.Withdraw(address);
        using var late = await speaker.GetAsync(address);

        Assert.All([guess, root, late], answer => Assert.Equal(HttpStatusCode.NotFound, answer.StatusCode));
        Assert.Equal(33, new Uri(address).AbsolutePath.Length);
    }

    [Fact]
    public async Task ASongThatWontOpenIsToldAndRefused()
    {
        using var answer = await speaker.GetAsync(server.Serve((_, _) => throw new InvalidOperationException("no")));

        Assert.Equal(HttpStatusCode.BadGateway, answer.StatusCode);
        Assert.IsType<InvalidOperationException>(Assert.Single(failures));
    }

    [Fact]
    public async Task ACoverSaysItsOwnKind()
    {
        using var answer = await speaker.GetAsync(server.Serve(Open, "image/jpeg"));

        Assert.Equal("image/jpeg", answer.Content.Headers.ContentType!.MediaType);
    }

    [Theory]
    [InlineData("49443304", "audio/mpeg")]
    [InlineData("FFFB9064", "audio/mpeg")]
    [InlineData("FFF15080", "audio/aac")]
    [InlineData("0000001C667479704D344120", "audio/mp4")]
    [InlineData("4F676753", "audio/ogg")]
    [InlineData("52494646", "audio/wav")]
    public void ASoundIsKnownByHowItBegins(string start, string type) => Assert.Equal(type, SongServer.TypeOf(Convert.FromHexString(start)));
}
