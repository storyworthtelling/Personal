using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Storyworthtelling.Things;

/// <summary>
/// One WiZ light or plug, asked over the Wi-Fi. WiZ answers small JSON messages on a port of its own; a message can be lost on
/// the way, and asking for the same thing twice is harmless, so it is sent again at short, growing waits until it answers.
/// The newest lights take a change only when it is signed with a key the WiZ app hands out.
/// </summary>
public sealed class WizLight(IPEndPoint address, byte[]? key = null, TimeProvider? clock = null) : IThing
{
    public const int Port = 38899;

    /// <summary>The dimmest a WiZ light goes; it refuses less.</summary>
    public const int Dimmest = 10;

    private static readonly TimeSpan[] Waits =
        [.. new[] { 150, 250, 400, 600, 900, 1200 }.Select(wait => TimeSpan.FromMilliseconds(wait))];

    private readonly TimeProvider clock = clock ?? TimeProvider.System;

    public Task<ThingAnswer> ReadAsync(CancellationToken cancel) =>
        AskAsync("getPilot", null, cancel);

    public Task<ThingAnswer> SetAsync(ThingChange change, CancellationToken cancel) =>
        AskAsync("setPilot", Pilot(change), cancel);

    /// <summary>The change as WiZ spells it. A light set to a color or a white comes on, so a bare color still says so.</summary>
    internal static JsonObject Pilot(ThingChange change)
    {
        var pilot = new JsonObject();
        if (change.On is false)
        {
            pilot["state"] = false;
            return pilot;
        }

        if (change.On is true || change.Kelvin is not null || change.Color is not null || change.Brightness is not null)
        {
            pilot["state"] = true;
        }

        if (change.Color is { } color)
        {
            pilot["r"] = color.Red;
            pilot["g"] = color.Green;
            pilot["b"] = color.Blue;
        }
        else if (change.Kelvin is { } kelvin)
        {
            pilot["temp"] = kelvin;
        }

        if (change.Brightness is { } brightness)
        {
            pilot["dimming"] = Math.Clamp(brightness, Dimmest, 100);
        }

        return pilot;
    }

    /// <summary>The message, signed when there is a key: the signature covers the parameters with the time added.</summary>
    internal static string Message(string method, JsonObject? parameters, byte[]? key, long unixSeconds)
    {
        if (parameters is null)
        {
            return new JsonObject { ["method"] = method, ["params"] = new JsonObject() }.ToJsonString();
        }

        if (key is null)
        {
            return new JsonObject { ["method"] = method, ["params"] = parameters }.ToJsonString();
        }

        parameters["sigTs"] = unixSeconds;
        var signature = Convert.ToBase64String(HMACSHA256.HashData(key, Encoding.UTF8.GetBytes(parameters.ToJsonString())));

        // Written out by hand: the signature is base64, and the serializer would turn its plus signs into escapes.
        return $$"""{"method":"{{method}}","env":"pro","params":{{parameters.ToJsonString()}},"hmac":"{{signature}}"}""";
    }

    /// <summary>What a light's answer says, or null when it isn't an answer to this method.</summary>
    internal static (ThingOutcome Outcome, ThingState? State)? Read(ReadOnlySpan<byte> bytes, string method)
    {
        try
        {
            var root = JsonNode.Parse(Encoding.UTF8.GetString(bytes)) as JsonObject;
            if (root is null || (string?)root["method"] != method)
            {
                return null;
            }

            if (root["error"] is not null)
            {
                return (ThingOutcome.Refused, null);
            }

            if (root["result"] is not JsonObject result)
            {
                return null;
            }

            if (method != "getPilot")
            {
                return ((bool?)result["success"] is false ? ThingOutcome.Refused : ThingOutcome.Answered, null);
            }

            LightColor? color = result["r"] is { } red && result["g"] is { } green && result["b"] is { } blue
                ? new LightColor((byte)(int)red, (byte)(int)green, (byte)(int)blue)
                : null;
            return (ThingOutcome.Answered,
                new ThingState((bool?)result["state"] ?? false, (int?)result["dimming"], (int?)result["temp"], color));
        }
        catch (Exception broken) when (broken is JsonException or InvalidOperationException or FormatException or OverflowException)
        {
            return null;
        }
    }

    private async Task<ThingAnswer> AskAsync(string method, JsonObject? parameters, CancellationToken cancel)
    {
        var started = clock.GetTimestamp();
        using var socket = new UdpClient(address.AddressFamily);
        try
        {
            socket.Connect(address);
            var message = Encoding.UTF8.GetBytes(Message(method, parameters, key, clock.GetUtcNow().ToUnixTimeSeconds()));
            foreach (var wait in Waits)
            {
                await socket.SendAsync(message, cancel);
                if (await HearAsync(socket, method, wait, cancel) is { } heard)
                {
                    return new ThingAnswer(heard.Outcome, clock.GetElapsedTime(started), heard.State);
                }
            }
        }
        catch (SocketException)
        {
            // No route, or nothing listening at that address: the same to the person as no answer.
        }

        return new ThingAnswer(ThingOutcome.Silent, clock.GetElapsedTime(started));
    }

    private async Task<(ThingOutcome Outcome, ThingState? State)?> HearAsync(
        UdpClient socket, string method, TimeSpan wait, CancellationToken cancel)
    {
        using var limit = new CancellationTokenSource(wait, clock);
        using var either = CancellationTokenSource.CreateLinkedTokenSource(cancel, limit.Token);
        try
        {
            while (true)
            {
                var heard = await socket.ReceiveAsync(either.Token);
                if (Read(heard.Buffer, method) is { } answer)
                {
                    return answer;
                }
            }
        }
        catch (OperationCanceledException) when (!cancel.IsCancellationRequested)
        {
            return null;
        }
    }
}
