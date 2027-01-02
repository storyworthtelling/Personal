using System.Collections.Concurrent;
using System.Net;
using System.Net.Security;
using System.Net.Sockets;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading.Channels;

namespace Storyworthtelling.Cast;

/// <summary>A speaker answered, and it was a no.</summary>
public sealed class CastRefusedException(string word) : Exception($"The speaker said {word}.")
{
    /// <summary>The speaker's own word for it, as LAUNCH_ERROR.</summary>
    public string Word { get; } = word;
}

/// <summary>
/// An open line to one speaker. It is TLS with a certificate the speaker made itself, which can't be checked against
/// anything, so nothing secret is ever said on it.
/// </summary>
public sealed class CastConnection : IAsyncDisposable
{
    internal const string Me = "sender-0";
    internal const string Platform = "receiver-0";
    private const string ConnectionWords = "urn:x-cast:com.google.cast.tp.connection";
    private const string HeartbeatWords = "urn:x-cast:com.google.cast.tp.heartbeat";

    private static readonly TimeSpan OpenWait = TimeSpan.FromSeconds(5);
    private static readonly TimeSpan AnswerWait = TimeSpan.FromSeconds(12);
    private static readonly TimeSpan BeatEvery = TimeSpan.FromSeconds(5);
    private static readonly TimeSpan SilentFor = TimeSpan.FromSeconds(16);

    private readonly Stream stream;
    private readonly IDisposable? socket;
    private readonly CancellationTokenSource closing = new();
    private readonly Channel<byte[]> outgoing = Channel.CreateUnbounded<byte[]>(new() { SingleReader = true });
    private readonly ConcurrentDictionary<int, TaskCompletionSource<JsonObject>> waiting = new();
    private readonly ConcurrentDictionary<string, bool> greeted = new();
    private long heardAt = Environment.TickCount64;
    private int lastRequest;
    private int closed;

    internal CastConnection(Stream stream, IDisposable? socket, IPAddress? here)
    {
        this.stream = stream;
        this.socket = socket;
        Here = here;
    }

    /// <summary>This device's own address as the speaker sees it, which is where songs are fetched from.</summary>
    public IPAddress? Here { get; }

    /// <summary>Anything the speaker said, whether asked or not: who from, what about, and the words. On any thread.</summary>
    internal event Action<string, string, JsonObject>? Heard;

    /// <summary>The line went, with nobody here closing it. Once, on any thread.</summary>
    public event Action? Lost;

    public static async Task<CastConnection> OpenAsync(string host, int port, CancellationToken cancellation)
    {
        using var wait = CancellationTokenSource.CreateLinkedTokenSource(cancellation);
        wait.CancelAfter(OpenWait);
        var client = new TcpClient { NoDelay = true };
        try
        {
            await client.ConnectAsync(host, port, wait.Token);
            var secure = new SslStream(client.GetStream());
            await secure.AuthenticateAsClientAsync(new SslClientAuthenticationOptions
            {
                TargetHost = host,
                RemoteCertificateValidationCallback = (_, _, _, _) => true, // its own; see above
            }, wait.Token);
            return new(secure, client, (client.Client.LocalEndPoint as IPEndPoint)?.Address);
        }
        catch
        {
            client.Dispose();
            throw;
        }
    }

    internal void Start()
    {
        _ = Task.Run(SendAsync);
        _ = Task.Run(ListenAsync);
        _ = Task.Run(BeatAsync);
    }

    /// <summary>Says something and waits for no answer.</summary>
    internal void Say(string to, string about, JsonObject words)
    {
        // A speaker, and each app running on it, listens only once it has been greeted.
        if (about != ConnectionWords && about != HeartbeatWords && greeted.TryAdd(to, true))
        {
            Say(to, ConnectionWords, new JsonObject { ["type"] = "CONNECT" });
        }

        outgoing.Writer.TryWrite(new CastEnvelope(Me, to, about, words.ToJsonString()).Write());
    }

    /// <summary>Asks for something whose answer, good or bad, shows in what the speaker says next.</summary>
    internal void Tell(string to, string about, JsonObject words)
    {
        words["requestId"] = Interlocked.Increment(ref lastRequest);
        Say(to, about, words);
    }

    /// <summary>Asks and gives back the answer. A no is a <see cref="CastRefusedException"/>.</summary>
    internal async Task<JsonObject> AskAsync(string to, string about, JsonObject words, CancellationToken cancellation)
    {
        var request = Interlocked.Increment(ref lastRequest);
        var answer = new TaskCompletionSource<JsonObject>(TaskCreationOptions.RunContinuationsAsynchronously);
        waiting[request] = answer;
        try
        {
            if (Volatile.Read(ref closed) != 0)
            {
                throw new IOException("The line to the speaker is closed.");
            }

            words["requestId"] = request;
            Say(to, about, words);
            var said = await answer.Task.WaitAsync(AnswerWait, cancellation);
            return CastStatus.Word(said["type"]) is { } type
                && (type.EndsWith("_ERROR", StringComparison.Ordinal) || type is "LOAD_FAILED" or "LOAD_CANCELLED" or "INVALID_REQUEST" or "INVALID_PLAYER_STATE" or "ERROR")
                ? throw new CastRefusedException(type)
                : said;
        }
        finally
        {
            waiting.TryRemove(request, out _);
        }
    }

    /// <summary>Forgets an app that has closed, so the next of its name is greeted.</summary>
    internal void Forget(string app) => greeted.TryRemove(app, out _);

    public async ValueTask DisposeAsync()
    {
        if (Interlocked.Exchange(ref closed, 1) == 0)
        {
            await CloseAsync();
        }
    }

    private async Task SendAsync()
    {
        try
        {
            await foreach (var message in outgoing.Reader.ReadAllAsync(closing.Token))
            {
                await stream.WriteAsync(message, closing.Token);
                await stream.FlushAsync(closing.Token);
            }
        }
        catch (Exception e) when (IsClosing(e))
        {
            await LoseAsync();
        }
    }

    private async Task ListenAsync()
    {
        try
        {
            while (await CastEnvelope.ReadAsync(stream, closing.Token) is { } message)
            {
                Volatile.Write(ref heardAt, Environment.TickCount64);
                Hear(message);
            }
        }
        catch (Exception e) when (IsClosing(e) || e is InvalidDataException)
        {
        }

        await LoseAsync();
    }

    private void Hear(CastEnvelope message)
    {
        JsonObject? words;
        try
        {
            words = JsonNode.Parse(message.Json) as JsonObject;
        }
        catch (JsonException)
        {
            return; // an app's own chatter, which needn't be JSON
        }

        if (words is null)
        {
            return;
        }

        var type = CastStatus.Word(words["type"]);
        if (message.About == HeartbeatWords)
        {
            if (type == "PING")
            {
                Say(message.From, HeartbeatWords, new JsonObject { ["type"] = "PONG" });
            }

            return;
        }

        if (message.About == ConnectionWords)
        {
            if (type == "CLOSE")
            {
                Forget(message.From);
            }
        }

        // Told before the one who asked goes on, so it finds what the answer changed.
        Heard?.Invoke(message.From, message.About, words);
        if (CastStatus.Number(words["requestId"]) is { } request and > 0 && waiting.TryRemove((int)request, out var answer))
        {
            answer.TrySetResult(words);
        }
    }

    private async Task BeatAsync()
    {
        try
        {
            while (!closing.IsCancellationRequested)
            {
                Say(Platform, HeartbeatWords, new JsonObject { ["type"] = "PING" });
                await Task.Delay(BeatEvery, closing.Token);
                if (Environment.TickCount64 - Volatile.Read(ref heardAt) > SilentFor.TotalMilliseconds)
                {
                    await LoseAsync();
                }
            }
        }
        catch (OperationCanceledException)
        {
        }
    }

    private static bool IsClosing(Exception e) =>
        e is OperationCanceledException or IOException or ObjectDisposedException or SocketException;

    private async Task LoseAsync()
    {
        if (Interlocked.Exchange(ref closed, 1) == 0)
        {
            await CloseAsync();
            Lost?.Invoke();
        }
    }

    private async Task CloseAsync()
    {
        await closing.CancelAsync();
        outgoing.Writer.TryComplete();
        foreach (var answer in waiting.Values)
        {
            answer.TrySetException(new IOException("The line to the speaker closed."));
        }

        await stream.DisposeAsync();
        socket?.Dispose();
    }
}
