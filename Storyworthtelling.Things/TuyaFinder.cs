using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Storyworthtelling.Things;

/// <summary>
/// Listens for Tuya devices, which announce themselves every few seconds: the oldest in plain words, the rest under a key every
/// one of them shares. What one is isn't said, so it is an <see cref="ThingKind.Other"/> until it is asked or its account says.
/// </summary>
public static class TuyaFinder
{
    internal static readonly byte[] Everyones = MD5.HashData("yGAdlopoPVldABfn"u8);

    public static Task FindAsync(Action<FoundThing> found, TimeSpan time, CancellationToken cancel) =>
        FindAsync(found, time, [6666, 6667, 7000], cancel);

    internal static async Task FindAsync(Action<FoundThing> found, TimeSpan time, IReadOnlyList<int> ports, CancellationToken cancel)
    {
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(cancel);
        limit.CancelAfter(time);
        var told = new HashSet<string>();
        await Task.WhenAll(ports.Select(port => ListenAsync(port, thing =>
        {
            lock (told)
            {
                if (!told.Add(thing.Id))
                {
                    return;
                }
            }

            found(thing);
        }, limit.Token)));
        cancel.ThrowIfCancellationRequested();
    }

    internal static FoundThing? Read(byte[] bytes)
    {
        try
        {
            if (Words(bytes) is not { } words
                || JsonNode.Parse(Encoding.UTF8.GetString(words).TrimEnd('\0')) is not JsonObject said
                || (string?)said["gwId"] is not { Length: > 0 } id
                || (string?)said["ip"] is not { Length: > 0 } host)
            {
                return null;
            }

            return new FoundThing(id, ThingRoad.Tuya, ThingKind.Other, host, (string?)said["productKey"] ?? string.Empty, (string?)said["version"] ?? string.Empty);
        }
        catch (Exception broken) when (broken is JsonException or InvalidOperationException or InvalidDataException or CryptographicException)
        {
            return null;
        }
    }

    private static byte[]? Words(byte[] bytes)
    {
        if (TuyaWire.Length(bytes) is not { } length || bytes.Length < length)
        {
            return null;
        }

        return TuyaWire.Open("3.3", Everyones, bytes.AsSpan(0, length))?.Payload;
    }

    private static async Task ListenAsync(int port, Action<FoundThing> found, CancellationToken cancel)
    {
        using var socket = new UdpClient(AddressFamily.InterNetwork);
        socket.Client.SetSocketOption(SocketOptionLevel.Socket, SocketOptionName.ReuseAddress, true);
        try
        {
            socket.Client.Bind(new IPEndPoint(IPAddress.Any, port));
            while (true)
            {
                var heard = await socket.ReceiveAsync(cancel);
                if (Read(heard.Buffer) is { } thing)
                {
                    found(thing);
                }
            }
        }
        catch (Exception over) when (over is OperationCanceledException or SocketException)
        {
            // the time is up, or another app is listening on this one
        }
    }
}
