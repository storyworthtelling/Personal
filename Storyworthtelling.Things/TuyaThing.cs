using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Storyworthtelling.Things;

/// <summary>
/// One Smart Life or other Tuya device, asked over the Wi-Fi with its own key. The key comes from Tuya once, when the account is
/// connected; after that nothing leaves the house. A device takes one caller at a time, so each ask is a short call of its own.
/// </summary>
public sealed class TuyaThing(IPEndPoint address, string id, string key, string version, ThingKind kind, TimeProvider? clock = null) : IThing
{
    public const int Port = 6668;

    private const int Tries = 3;
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(2);

    private readonly byte[] key = Encoding.Latin1.GetBytes(key);
    private readonly TimeProvider clock = clock ?? TimeProvider.System;

    /// <summary>The ways of talking this knows. An older one is listed on the phone as a thing that can't be reached.</summary>
    public static bool Speaks(string version) => version is "3.3" or "3.4" or "3.5";

    public Task<ThingAnswer> ReadAsync(CancellationToken cancel) => AskAsync(null, cancel);

    public Task<ThingAnswer> SetAsync(ThingChange change, CancellationToken cancel) => AskAsync(change, cancel);

    private bool Session => version is "3.4" or "3.5";

    private async Task<ThingAnswer> AskAsync(ThingChange? change, CancellationToken cancel)
    {
        var started = clock.GetTimestamp();
        if (key.Length != 16)
        {
            return new ThingAnswer(ThingOutcome.Refused, TimeSpan.Zero);
        }

        for (var attempt = 0; attempt < Tries; attempt++)
        {
            using var limit = new CancellationTokenSource(Patience, clock);
            using var either = CancellationTokenSource.CreateLinkedTokenSource(cancel, limit.Token);
            try
            {
                var (outcome, state) = await CallAsync(change, either.Token);
                return new ThingAnswer(outcome, clock.GetElapsedTime(started), state);
            }
            catch (Exception lost) when (!cancel.IsCancellationRequested
                && lost is SocketException or IOException or OperationCanceledException or InvalidDataException)
            {
                // Busy with another caller, or the Wi-Fi dropped it: worth asking again.
            }
        }

        return new ThingAnswer(ThingOutcome.Silent, clock.GetElapsedTime(started));
    }

    private async Task<(ThingOutcome Outcome, ThingState? State)> CallAsync(ThingChange? change, CancellationToken cancel)
    {
        using var caller = new TcpClient(address.AddressFamily) { NoDelay = true };
        await caller.ConnectAsync(address, cancel);
        var line = new Line(caller.GetStream(), version, key);
        if (Session && !await line.AgreeAsync(cancel))
        {
            return (ThingOutcome.Refused, null);
        }

        if (change is null)
        {
            return await ReadAsync(line, cancel);
        }

        // Older lights number their points differently, so a light is looked at once before it is told anything.
        var older = false;
        if (kind == ThingKind.Light)
        {
            var (looked, points) = await PointsAsync(line, cancel);
            if (looked != ThingOutcome.Answered)
            {
                return (looked, null);
            }

            older = !points!.ContainsKey("20");
        }

        var told = TuyaPoints.Change(change, kind, older);
        await line.SendAsync(Session ? TuyaCommand.ControlNew : TuyaCommand.Control, Control(told), cancel);
        while (true)
        {
            // A change is answered by an empty nod, by the points as they now are, or by both.
            if (await line.HearAsync(cancel) is not { } heard)
            {
                return (ThingOutcome.Refused, null);
            }

            if (heard.Command is TuyaCommand.Control or TuyaCommand.ControlNew or TuyaCommand.Status)
            {
                return (heard.Code == 0 ? ThingOutcome.Answered : ThingOutcome.Refused, null);
            }
        }
    }

    private async Task<(ThingOutcome Outcome, ThingState? State)> ReadAsync(Line line, CancellationToken cancel)
    {
        var (outcome, points) = await PointsAsync(line, cancel);
        return (outcome, points is null ? null : TuyaPoints.State(points));
    }

    private async Task<(ThingOutcome Outcome, JsonObject? Points)> PointsAsync(Line line, CancellationToken cancel)
    {
        await line.SendAsync(Session ? TuyaCommand.QueryNew : TuyaCommand.Query, Query(), cancel);
        while (true)
        {
            if (await line.HearAsync(cancel) is not { } heard)
            {
                return (ThingOutcome.Refused, null);
            }

            if (heard.Command is not (TuyaCommand.Query or TuyaCommand.QueryNew or TuyaCommand.Status))
            {
                continue;
            }

            return Points(heard.Payload) is { } points ? (ThingOutcome.Answered, points) : (ThingOutcome.Refused, null);
        }
    }

    private static JsonObject? Points(byte[] words)
    {
        try
        {
            return JsonNode.Parse(Encoding.UTF8.GetString(words)) is JsonObject said
                ? said["dps"] as JsonObject ?? said["data"]?["dps"] as JsonObject
                : null;
        }
        catch (Exception broken) when (broken is JsonException or InvalidOperationException)
        {
            return null;
        }
    }

    private string Query() => Session
        ? "{}"
        : new JsonObject { ["gwId"] = id, ["devId"] = id, ["uid"] = id, ["t"] = Seconds().ToString(System.Globalization.CultureInfo.InvariantCulture) }.ToJsonString();

    private string Control(JsonObject points) => Session
        ? new JsonObject { ["protocol"] = 5, ["t"] = Seconds(), ["data"] = new JsonObject { ["dps"] = points } }.ToJsonString()
        : new JsonObject { ["devId"] = id, ["uid"] = id, ["t"] = Seconds().ToString(System.Globalization.CultureInfo.InvariantCulture), ["dps"] = points }.ToJsonString();

    private long Seconds() => clock.GetUtcNow().ToUnixTimeSeconds();

    /// <summary>One open call to a device.</summary>
    private sealed class Line(Stream stream, string version, byte[] key)
    {
        private readonly byte[] room = new byte[4096];
        private byte[] key = key;
        private byte[] waiting = [];
        private uint sequence;

        /// <summary>Each side sends half a secret and proves it holds the key. False when the device holds a different one.</summary>
        public async Task<bool> AgreeAsync(CancellationToken cancel)
        {
            var mine = RandomNumberGenerator.GetBytes(16);
            await stream.WriteAsync(TuyaWire.Pack(version, key, ++sequence, TuyaCommand.StartSession, mine), cancel);
            if (await HearAsync(cancel) is not { Command: TuyaCommand.SessionAnswer, Payload.Length: >= 48 } answer
                || !CryptographicOperations.FixedTimeEquals(HMACSHA256.HashData(key, mine), answer.Payload.AsSpan(16, 32)))
            {
                return false;
            }

            var theirs = answer.Payload.AsSpan(0, 16).ToArray();
            await stream.WriteAsync(
                TuyaWire.Pack(version, key, ++sequence, TuyaCommand.FinishSession, HMACSHA256.HashData(key, theirs)), cancel);
            key = TuyaWire.SessionKey(version, key, mine, theirs);
            return true;
        }

        public async Task SendAsync(uint command, string words, CancellationToken cancel) =>
            await stream.WriteAsync(TuyaWire.Pack(version, key, ++sequence, command, Encoding.UTF8.GetBytes(words)), cancel);

        /// <summary>The next whole message, or null when the key doesn't open it.</summary>
        public async Task<TuyaFrame?> HearAsync(CancellationToken cancel)
        {
            while (true)
            {
                if (TuyaWire.Length(waiting) is { } length && waiting.Length >= length)
                {
                    var whole = waiting[..length];
                    waiting = waiting[length..];
                    return TuyaWire.Open(version, key, whole);
                }

                var read = await stream.ReadAsync(room, cancel);
                if (read == 0)
                {
                    throw new IOException("The device hung up.");
                }

                waiting = [.. waiting, .. room.AsSpan(0, read)];
            }
        }
    }
}
