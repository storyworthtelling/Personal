using System.Collections.Concurrent;
using System.Globalization;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;

namespace Storyworthtelling.Cast;

/// <summary>A song's sound from one place in the file on.</summary>
/// <param name="Total">How long the whole file is, or null when its source won't say.</param>
public sealed record SongBytes(Stream Sound, long? Total) : IAsyncDisposable
{
    public ValueTask DisposeAsync() => Sound.DisposeAsync();
}

/// <summary>
/// Hands songs to speakers over the home network. A speaker can't sign in to the owner's Drive, so whatever runs this (the
/// phone for now, a home server later) fetches each song and passes it along. An address is a long random word, good only
/// while this runs, and there is no list of them to ask for.
/// </summary>
public sealed class SongServer : IAsyncDisposable
{
    private const int LongestHead = 16 * 1024;
    private const int Chunk = 64 * 1024;

    private static readonly TimeSpan HeadWait = TimeSpan.FromSeconds(10);

    private readonly TcpListener listener;
    private readonly IPAddress here;
    private readonly Action<Exception> failed;
    private readonly CancellationTokenSource closing = new();
    private readonly ConcurrentDictionary<string, Offer> offers = new();

    private sealed record Offer(Func<long, CancellationToken, Task<SongBytes>> Open, string? Type);

    /// <param name="here">This device's address on the home network, as a speaker sees it.</param>
    /// <param name="failed">Told of a song that couldn't be passed along.</param>
    public SongServer(IPAddress here, Action<Exception> failed)
    {
        this.here = here.IsIPv4MappedToIPv6 ? here.MapToIPv4() : here;
        this.failed = failed;
        listener = new TcpListener(this.here, 0);
        listener.Start();
        _ = Task.Run(AcceptAsync);
    }

    private int Port => ((IPEndPoint)listener.LocalEndpoint).Port;

    /// <summary>An address for a song, or a cover when <paramref name="type"/> says what it is.</summary>
    /// <param name="open">Opens it from a place in the file.</param>
    public string Serve(Func<long, CancellationToken, Task<SongBytes>> open, string? type = null)
    {
        var word = Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(16));
        offers[word] = new(open, type);
        return $"http://{new IPEndPoint(here, Port)}/{word}";
    }

    /// <summary>Takes back an address.</summary>
    public void Withdraw(string address) => offers.TryRemove(address[(address.LastIndexOf('/') + 1)..], out _);

    public async ValueTask DisposeAsync()
    {
        await closing.CancelAsync();
        listener.Stop();
        offers.Clear();
    }

    private async Task AcceptAsync()
    {
        while (!closing.IsCancellationRequested)
        {
            TcpClient caller;
            try
            {
                caller = await listener.AcceptTcpClientAsync(closing.Token);
            }
            catch (Exception e) when (e is OperationCanceledException or ObjectDisposedException or SocketException)
            {
                if (e is SocketException && !closing.IsCancellationRequested)
                {
                    await Task.Delay(100);
                    continue;
                }

                return;
            }

            _ = Task.Run(() => AnswerAsync(caller));
        }
    }

    private async Task AnswerAsync(TcpClient caller)
    {
        using var _ = caller;
        caller.NoDelay = true;
        try
        {
            await using var stream = caller.GetStream();
            if (await HeadAsync(stream) is { } head)
            {
                await SendAsync(stream, head);
            }
        }
        catch (Exception e) when (e is OperationCanceledException or SocketException or ObjectDisposedException || e is IOException { InnerException: SocketException })
        {
            // the speaker hung up, which it does whenever it has heard enough
        }
        catch (Exception e)
        {
            failed(e);
        }
    }

    private async Task<string[]?> HeadAsync(NetworkStream stream)
    {
        using var wait = CancellationTokenSource.CreateLinkedTokenSource(closing.Token);
        wait.CancelAfter(HeadWait);
        var held = new byte[LongestHead];
        var length = 0;
        while (length < held.Length)
        {
            var read = await stream.ReadAsync(held.AsMemory(length), wait.Token);
            if (read == 0)
            {
                return null;
            }

            length += read;
            if (held.AsSpan(0, length).IndexOf("\r\n\r\n"u8) is var end and >= 0)
            {
                return Encoding.ASCII.GetString(held, 0, end).Split("\r\n");
            }
        }

        return null;
    }

    private async Task SendAsync(NetworkStream stream, string[] head)
    {
        var asked = head[0].Split(' ');
        if (asked.Length < 2 || asked[0] is not ("GET" or "HEAD" or "OPTIONS"))
        {
            await SayAsync(stream, "405 Method Not Allowed");
            return;
        }

        if (!offers.TryGetValue(asked[1].TrimStart('/'), out var offer))
        {
            await SayAsync(stream, "404 Not Found");
            return;
        }

        if (asked[0] == "OPTIONS")
        {
            await SayAsync(stream, "204 No Content", "Access-Control-Allow-Headers: Range");
            return;
        }

        var range = head.Skip(1).FirstOrDefault(line => line.StartsWith("Range:", StringComparison.OrdinalIgnoreCase));
        var (from, to) = Range(range);
        SongBytes song;
        try
        {
            song = await offer.Open(from, closing.Token);
        }
        catch (ArgumentOutOfRangeException)
        {
            await SayAsync(stream, "416 Range Not Satisfiable");
            return;
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            failed(e);
            await SayAsync(stream, "502 Bad Gateway");
            return;
        }

        await using (song)
        {
            var buffer = new byte[Chunk];
            var first = await song.Sound.ReadAtLeastAsync(buffer, 16, throwOnEndOfStream: false, closing.Token);
            var last = song.Total is { } total ? Math.Min(to ?? long.MaxValue, total - 1) : (long?)null;
            var left = last - from + 1;
            // What a part of the file is can't be told from its bytes, and the speaker asked for the start first.
            List<string> says = ["Accept-Ranges: bytes", $"Content-Type: {offer.Type ?? (from == 0 ? TypeOf(buffer.AsSpan(0, first)) : "application/octet-stream")}"];
            if (left is { } length)
            {
                says.Add(FormattableString.Invariant($"Content-Length: {length}"));
            }

            var partial = range is not null && last is not null;
            if (partial)
            {
                says.Add(FormattableString.Invariant($"Content-Range: bytes {from}-{last}/{song.Total}"));
            }

            await SayAsync(stream, partial ? "206 Partial Content" : "200 OK", [.. says]);
            if (asked[0] == "HEAD")
            {
                return;
            }

            for (var read = first; read > 0 && left is not <= 0; read = await song.Sound.ReadAsync(buffer, closing.Token))
            {
                var now = (int)Math.Min(read, left ?? read);
                await stream.WriteAsync(buffer.AsMemory(0, now), closing.Token);
                left -= now;
            }
        }
    }

    private async Task SayAsync(NetworkStream stream, string answer, params string[] says)
    {
        List<string> lines = [$"HTTP/1.1 {answer}", "Connection: close", "Access-Control-Allow-Origin: *", "Cache-Control: no-store", .. says];
        if (says.Length == 0)
        {
            lines.Add("Content-Length: 0");
        }

        await stream.WriteAsync(Encoding.ASCII.GetBytes(string.Join("\r\n", lines) + "\r\n\r\n"), closing.Token);
    }

    // Only "bytes=from-" and "bytes=from-to", which is all a player asks; anything else is sent from the start.
    internal static (long From, long? To) Range(string? header)
    {
        if (header?.Split('=') is not [_, var bytes] || bytes.Trim().Split('-') is not [var first, var second]
            || !long.TryParse(first, NumberStyles.None, CultureInfo.InvariantCulture, out var from))
        {
            return (0, null);
        }

        return (from, long.TryParse(second, NumberStyles.None, CultureInfo.InvariantCulture, out var to) && to >= from ? to : null);
    }

    /// <summary>What kind of sound a file is, from how it begins.</summary>
    internal static string TypeOf(ReadOnlySpan<byte> start) =>
        start.StartsWith("fLaC"u8) ? "audio/flac"
        : start.StartsWith("OggS"u8) ? "audio/ogg"
        : start.StartsWith("RIFF"u8) ? "audio/wav"
        : start.Length > 8 && start[4..].StartsWith("ftyp"u8) ? "audio/mp4"
        : start.Length > 1 && start[0] == 0xFF && (start[1] & 0xF6) == 0xF0 ? "audio/aac"
        : "audio/mpeg";
}
