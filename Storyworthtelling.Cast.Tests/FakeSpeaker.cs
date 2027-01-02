using System.Net;
using System.Net.Sockets;
using System.Text.Json.Nodes;
using System.Threading.Channels;

namespace Storyworthtelling.Cast.Tests;

/// <summary>A made-up speaker on this machine. It answers as Google's player does, and plays nothing.</summary>
internal sealed class FakeSpeaker : IDisposable
{
    public const string Receiver = "urn:x-cast:com.google.cast.receiver";
    public const string Media = "urn:x-cast:com.google.cast.media";

    private readonly TcpListener listener = new(IPAddress.Loopback, 0);
    private readonly Channel<JsonObject> heard = Channel.CreateUnbounded<JsonObject>();
    private TcpClient? caller;
    private int launched;
    private int nextItem;

    public FakeSpeaker()
    {
        listener.Start();
        _ = Task.Run(AcceptAsync);
    }

    public const string YouTube = "urn:x-cast:com.google.youtube.mdx";

    public bool Refuses { get; set; }

    /// <summary>An app it hasn't got.</summary>
    public string? Lacks { get; set; }

    public bool Deaf { get; set; }

    public List<(int Id, string Address)> Queue { get; } = [];

    public int Current { get; set; }

    public double Level { get; set; } = 0.4;

    public string? App { get; private set; }

    public int Lines { get; private set; }

    public List<string> Greeted { get; } = [];

    public Task<CastSession> ConnectAsync() => CastSession.ConnectAsync(OpenAsync, TimeProvider.System, CancellationToken.None);

    public async Task<CastConnection> OpenAsync(CancellationToken cancellation)
    {
        var client = new TcpClient();
        await client.ConnectAsync((IPEndPoint)listener.LocalEndpoint, cancellation);
        return new(client.GetStream(), client, IPAddress.Loopback);
    }

    /// <summary>The next thing of this kind asked of it.</summary>
    public async Task<JsonObject> AskedAsync(string type)
    {
        using var wait = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        await foreach (var words in heard.Reader.ReadAllAsync(wait.Token))
        {
            if ((string?)words["type"] == type)
            {
                return words;
            }
        }

        throw new InvalidOperationException();
    }

    public void HangUp() => caller?.Dispose();

    public void StopListening()
    {
        listener.Stop();
        HangUp();
    }

    /// <summary>Somebody else puts their own app on.</summary>
    public Task TakeAsync()
    {
        App = "someone-else";
        launched++;
        return SayAsync("receiver-0", Receiver, ReceiverStatus(0));
    }

    public Task SayStatusAsync(string state, double at = 0, string? idle = null, int? loading = null, double rate = 1) =>
        SayAsync(Transport, Media, MediaStatus(0, state, at, idle, loading, rate));

    private string Transport => $"app-{launched}";

    private async Task AcceptAsync()
    {
        try
        {
            while (true)
            {
                caller = await listener.AcceptTcpClientAsync();
                Lines++;
                _ = Task.Run(() => ServeAsync(caller));
            }
        }
        catch (Exception e) when (e is SocketException or ObjectDisposedException)
        {
        }
    }

    private async Task ServeAsync(TcpClient from)
    {
        try
        {
            while (await CastEnvelope.ReadAsync(from.GetStream(), CancellationToken.None) is { } message)
            {
                await AnswerAsync(message, (JsonObject)JsonNode.Parse(message.Json)!);
            }
        }
        catch (Exception e) when (e is IOException or ObjectDisposedException)
        {
        }
    }

    private async Task AnswerAsync(CastEnvelope message, JsonObject words)
    {
        var type = (string?)words["type"];
        var request = (int?)words["requestId"] ?? 0;
        if (type == "PING")
        {
            if (!Deaf)
            {
                await SayAsync("receiver-0", message.About, new JsonObject { ["type"] = "PONG" });
            }

            return;
        }

        if (type == "CONNECT")
        {
            Greeted.Add(message.To);
            return;
        }

        heard.Writer.TryWrite(words);
        switch (type)
        {
            case "LAUNCH" when (string?)words["appId"] == Lacks:
                await SayAsync("receiver-0", Receiver, new JsonObject { ["type"] = "LAUNCH_ERROR", ["reason"] = "NOT_FOUND", ["requestId"] = request });
                break;
            case "getMdxSessionStatus":
                await SayAsync(Transport, YouTube, new JsonObject
                {
                    ["type"] = "mdxSessionStatus", ["data"] = new JsonObject { ["screenId"] = $"screen-{launched}" },
                });
                break;
            case "LAUNCH":
                App = (string?)words["appId"];
                launched++;
                await SayAsync("receiver-0", Receiver, ReceiverStatus(request));
                break;
            case "STOP" when message.About == Receiver:
                App = null;
                await SayAsync("receiver-0", Receiver, ReceiverStatus(request));
                break;
            case "GET_STATUS" when message.About == Receiver:
                await SayAsync("receiver-0", Receiver, ReceiverStatus(request));
                break;
            case "GET_STATUS" when message.About.EndsWith("multizone", StringComparison.Ordinal):
                await SayAsync("receiver-0", message.About, (JsonObject)JsonNode.Parse(
                    $$"""{"type":"MULTIZONE_STATUS","requestId":{{request}},"status":{"devices":[{"deviceId":"AB-12","name":"Kitchen","volume":{"level":0.5} },{"deviceId":"cd34","name":"Office","volume":{"level":0.25} }] } }""")!);
                break;
            case "SET_VOLUME":
                Level = (double)words["volume"]!["level"]!;
                await SayAsync("receiver-0", Receiver, ReceiverStatus(request));
                break;
            case "QUEUE_LOAD" when Refuses:
                await SayAsync(Transport, Media, new JsonObject { ["type"] = "LOAD_FAILED", ["requestId"] = request });
                break;
            case "QUEUE_LOAD":
                Queue.Clear();
                Take(words);
                Current = 0;
                await SayAsync(Transport, Media, MediaStatus(request, "PLAYING", (double)words["items"]![0]!["startTime"]!, null, null, 1));
                break;
            case "QUEUE_INSERT":
                Take(words);
                await SayAsync(Transport, Media, MediaStatus(request, "PLAYING", 5, null, null, 1));
                break;
            case "QUEUE_REMOVE":
                var gone = words["itemIds"]!.AsArray().Select(id => (int)id!).ToHashSet();
                var playing = Queue[Current].Id;
                Queue.RemoveAll(item => gone.Contains(item.Id));
                Current = Queue.FindIndex(item => item.Id == playing);
                await SayAsync(Transport, Media, MediaStatus(request, "PLAYING", 5, null, null, 1));
                break;
            case "QUEUE_GET_ITEM_IDS":
                await SayAsync(Transport, Media, new JsonObject
                {
                    ["type"] = "QUEUE_ITEM_IDS", ["requestId"] = request, ["itemIds"] = new JsonArray([.. Queue.Select(item => JsonValue.Create(item.Id))]),
                });
                break;
            case "GET_STATUS":
                await SayAsync(Transport, Media, MediaStatus(request, "PLAYING", 5, null, null, 1));
                break;
        }
    }

    private void Take(JsonObject words) =>
        Queue.AddRange(words["items"]!.AsArray().Select(item => (++nextItem, (string)item!["media"]!["contentId"]!)));

    private JsonObject ReceiverStatus(int request) => new()
    {
        ["type"] = "RECEIVER_STATUS",
        ["requestId"] = request,
        ["status"] = new JsonObject
        {
            ["volume"] = new JsonObject { ["level"] = Level, ["muted"] = false },
            ["applications"] = App is null
                ? new JsonArray()
                : new JsonArray(new JsonObject { ["appId"] = App, ["sessionId"] = $"session-{launched}", ["transportId"] = Transport }),
        },
    };

    private JsonObject MediaStatus(int request, string state, double at, string? idle, int? loading, double rate)
    {
        var status = new JsonObject { ["mediaSessionId"] = launched, ["playerState"] = state, ["currentTime"] = at, ["playbackRate"] = rate };
        if (Current < Queue.Count)
        {
            status["currentItemId"] = Queue[Current].Id;
            status["media"] = new JsonObject { ["contentId"] = Queue[Current].Address, ["duration"] = 200.0 };
        }

        if (idle is not null)
        {
            status["idleReason"] = idle;
        }

        if (loading is not null)
        {
            status["loadingItemId"] = loading;
        }

        return new() { ["type"] = "MEDIA_STATUS", ["requestId"] = request, ["status"] = new JsonArray(status) };
    }

    private async Task SayAsync(string from, string about, JsonObject words)
    {
        var bytes = new CastEnvelope(from, "*", about, words.ToJsonString()).Write();
        await caller!.GetStream().WriteAsync(bytes);
    }

    public void Dispose() => StopListening();
}
