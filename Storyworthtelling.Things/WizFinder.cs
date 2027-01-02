using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Storyworthtelling.Things;

/// <summary>Calls out on the Wi-Fi and tells of every WiZ light that answers, then asks each what it is.</summary>
public static class WizFinder
{
    // "register: false" asks nothing of a light but its answer: the address and number here are not used for anything.
    private static readonly byte[] Call = Encoding.UTF8.GetBytes(
        """{"method":"registration","params":{"phoneMac":"AAAAAAAAAAAA","register":false,"phoneIp":"1.2.3.4","id":"1"}}""");

    private static readonly byte[] WhatAreYou = Encoding.UTF8.GetBytes("""{"method":"getSystemConfig","params":{}}""");

    public static Task FindAsync(Action<FoundThing> found, TimeSpan time, CancellationToken cancel) =>
        FindAsync(found, time, new IPEndPoint(IPAddress.Broadcast, WizLight.Port), cancel);

    internal static async Task FindAsync(Action<FoundThing> found, TimeSpan time, IPEndPoint everyone, CancellationToken cancel)
    {
        using var socket = new UdpClient(new IPEndPoint(IPAddress.Any, 0)) { EnableBroadcast = true };
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(cancel);
        limit.CancelAfter(time);
        var calling = CallAsync(socket, everyone, limit.Token);
        var told = new HashSet<string>();
        try
        {
            while (true)
            {
                var heard = await socket.ReceiveAsync(limit.Token);
                if (Model(heard.Buffer) is { } light)
                {
                    if (told.Add(light.Mac))
                    {
                        found(new FoundThing(light.Mac, ThingRoad.Wiz, Kind(light.Model), heard.RemoteEndPoint.Address.ToString(), light.Model));
                    }
                }
                else if (Answered(heard.Buffer))
                {
                    await socket.SendAsync(WhatAreYou, heard.RemoteEndPoint, limit.Token);
                }
            }
        }
        catch (OperationCanceledException) when (!cancel.IsCancellationRequested)
        {
            // the time is up
        }
        finally
        {
            await limit.CancelAsync();
            await calling;
        }
    }

    /// <summary>WiZ's own names for its modules: a socket is a plug, a fan is neither, and everything else is a light.</summary>
    internal static ThingKind Kind(string model) =>
        model.Contains("SOCKET", StringComparison.Ordinal) ? ThingKind.Plug
        : model.Contains("FAN", StringComparison.Ordinal) ? ThingKind.Other
        : ThingKind.Light;

    private static async Task CallAsync(UdpClient socket, IPEndPoint everyone, CancellationToken cancel)
    {
        try
        {
            while (true)
            {
                await socket.SendAsync(Call, everyone, cancel);
                await Task.Delay(TimeSpan.FromSeconds(1), cancel);
            }
        }
        catch (Exception over) when (over is OperationCanceledException or SocketException or ObjectDisposedException)
        {
            // the time is up, or there is no Wi-Fi to call on
        }
    }

    private static bool Answered(byte[] bytes) => Result(bytes, "registration")?["mac"] is not null;

    private static (string Mac, string Model)? Model(byte[] bytes) =>
        Result(bytes, "getSystemConfig") is { } result && (string?)result["mac"] is { Length: > 0 } mac
            ? (mac, (string?)result["moduleName"] ?? string.Empty)
            : null;

    private static JsonObject? Result(byte[] bytes, string method)
    {
        try
        {
            return JsonNode.Parse(Encoding.UTF8.GetString(bytes)) is JsonObject root && (string?)root["method"] == method
                ? root["result"] as JsonObject
                : null;
        }
        catch (Exception broken) when (broken is JsonException or InvalidOperationException)
        {
            return null;
        }
    }
}
