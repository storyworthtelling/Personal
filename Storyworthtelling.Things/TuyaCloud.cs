using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Storyworthtelling.Things;

/// <summary>A Smart Life thing as its account knows it, with the key that lets this house ask it directly.</summary>
public sealed record TuyaKey(string Id, string Key, string Name, ThingKind Kind)
{
    /// <summary>The kind alone: a key or a name must never reach a log.</summary>
    public override string ToString() => $"{Kind} over Tuya";
}

public enum TuyaKeysOutcome
{
    Got,

    /// <summary>The Access ID or Secret isn't right.</summary>
    WrongCodes,

    /// <summary>The project has no Smart Life app linked to it, or the app has nothing in it.</summary>
    NoAppLinked,

    /// <summary>The project hasn't been given Tuya's IoT Core service.</summary>
    NotAllowed,

    /// <summary>Tuya's trial of that service has run out. The keys already here still work.</summary>
    TrialOver,

    Unreachable,
    Failed,
}

/// <param name="Center">The data center that answered, asked first the next time.</param>
/// <param name="LeftOut">Things that came without a way to ask them directly: sensors, and what hangs off a hub.</param>
/// <param name="Code">Tuya's own number for a refusal.</param>
public sealed record TuyaKeysAnswer(TuyaKeysOutcome Outcome, string Center, IReadOnlyList<TuyaKey> Keys, int LeftOut = 0, int Code = 0);

/// <summary>
/// Asks Tuya, the company behind Smart Life, for the keys of one account's things, through the household's own developer project.
/// It is asked only for keys, and only when somebody asks; everything after that stays in the house.
/// </summary>
public sealed class TuyaCloud(HttpClient http, string accessId, string accessSecret, TimeProvider? clock = null)
{
    /// <summary>A project lives in one of these, and its owner seldom knows which.</summary>
    public static readonly IReadOnlyList<string> Centers =
    [
        "openapi.tuyaus.com", "openapi-ueaz.tuyaus.com", "openapi.tuyaeu.com", "openapi-weaz.tuyaeu.com",
    ];

    private const int MostPages = 20;
    private static readonly string NoBody = Convert.ToHexStringLower(SHA256.HashData([]));
    private readonly TimeProvider clock = clock ?? TimeProvider.System;

    /// <summary>Asks the center that answered last, then the others. A refusal is the one that says most about what to mend.</summary>
    public async Task<TuyaKeysAnswer> AskAsync(string center, CancellationToken cancel)
    {
        TuyaKeysAnswer? best = null;
        foreach (var one in Centers.OrderBy(known => known == center ? 0 : 1))
        {
            var answer = await AskCenterAsync(one, cancel);
            if (answer.Outcome == TuyaKeysOutcome.Got)
            {
                return answer;
            }

            best = best is null || Telling(answer.Outcome) > Telling(best.Outcome) ? answer : best;
        }

        return best!;
    }

    // A project answers "wrong codes" from every center but its own, so that says least.
    private static int Telling(TuyaKeysOutcome outcome) => outcome switch
    {
        TuyaKeysOutcome.TrialOver => 5,
        TuyaKeysOutcome.NotAllowed => 4,
        TuyaKeysOutcome.NoAppLinked => 3,
        TuyaKeysOutcome.Failed => 2,
        TuyaKeysOutcome.WrongCodes => 1,
        _ => 0,
    };

    private async Task<TuyaKeysAnswer> AskCenterAsync(string center, CancellationToken cancel)
    {
        try
        {
            var token = await GetAsync(center, "/v1.0/token?grant_type=1", string.Empty, cancel);
            if (token["result"]?["access_token"]?.GetValue<string>() is not { Length: > 0 } pass)
            {
                return Refused(center, token);
            }

            var keys = new List<TuyaKey>();
            var all = 0;
            var after = string.Empty;
            for (var page = 0; page < MostPages; page++)
            {
                var from = after.Length > 0 ? $"last_row_key={after}&" : string.Empty;
                var said = await GetAsync(center, $"/v1.0/iot-01/associated-users/devices?{from}size=50", pass, cancel);
                if (said["result"] is not JsonObject result)
                {
                    return Refused(center, said);
                }

                foreach (var device in result["devices"] as JsonArray ?? [])
                {
                    all++;
                    if (Read(device) is { } key)
                    {
                        keys.Add(key);
                    }
                }

                after = Word(result["last_row_key"]);
                if (result["has_more"]?.GetValue<bool>() is not true || after.Length == 0)
                {
                    break;
                }
            }

            return new TuyaKeysAnswer(all == 0 ? TuyaKeysOutcome.NoAppLinked : TuyaKeysOutcome.Got, center, keys, all - keys.Count);
        }
        catch (Exception lost) when (!cancel.IsCancellationRequested && lost is HttpRequestException or IOException or OperationCanceledException)
        {
            cancel.ThrowIfCancellationRequested();
            return new TuyaKeysAnswer(TuyaKeysOutcome.Unreachable, center, []);
        }
        catch (Exception odd) when (odd is JsonException or InvalidOperationException or FormatException)
        {
            return new TuyaKeysAnswer(TuyaKeysOutcome.Failed, center, []);
        }
    }

    // Tuya checks the signature over the words as they are, in the order of the alphabet; only what is sent is escaped.
    private async Task<JsonObject> GetAsync(string center, string path, string pass, CancellationToken cancel)
    {
        var at = clock.GetUtcNow().ToUnixTimeMilliseconds().ToString(CultureInfo.InvariantCulture);
        var sign = HMACSHA256.HashData(
            Encoding.UTF8.GetBytes(accessSecret), Encoding.UTF8.GetBytes($"{accessId}{pass}{at}GET\n{NoBody}\n\n{path}"));
        using var ask = new HttpRequestMessage(HttpMethod.Get, $"https://{center}{Escaped(path)}");
        ask.Headers.TryAddWithoutValidation("client_id", accessId);
        ask.Headers.TryAddWithoutValidation("t", at);
        ask.Headers.TryAddWithoutValidation("sign_method", "HMAC-SHA256");
        ask.Headers.TryAddWithoutValidation("sign", Convert.ToHexString(sign));
        if (pass.Length > 0)
        {
            ask.Headers.TryAddWithoutValidation("access_token", pass);
        }

        using var answer = await http.SendAsync(ask, cancel);
        return JsonNode.Parse(await answer.Content.ReadAsStringAsync(cancel)) as JsonObject ?? throw new JsonException("It isn't an answer.");
    }

    private static string Escaped(string path)
    {
        var parts = path.Split('?', 2);
        return parts.Length == 1 ? path : $"{parts[0]}?{string.Join('&', parts[1].Split('&').Select(one =>
        {
            var at = one.IndexOf('=');
            return $"{one[..at]}={Uri.EscapeDataString(one[(at + 1)..])}";
        }))}";
    }

    private static TuyaKeysAnswer Refused(string center, JsonObject said)
    {
        var code = said["code"] is JsonValue value && value.TryGetValue(out int number) ? number : 0;
        return new TuyaKeysAnswer(code switch
        {
            1004 or 1005 => TuyaKeysOutcome.WrongCodes,
            1106 => TuyaKeysOutcome.NoAppLinked,
            28841002 => TuyaKeysOutcome.TrialOver,
            28841105 => TuyaKeysOutcome.NotAllowed,
            _ => TuyaKeysOutcome.Failed,
        }, center, [], Code: code);
    }

    private static TuyaKey? Read(JsonNode? device) =>
        device is JsonObject said && Word(said["id"]) is { Length: > 0 } id && Word(said["local_key"]) is { Length: 16 } key
            && said["sub"]?.GetValue<bool>() is not true && Kind(Word(said["category"])) is { } kind
            ? new TuyaKey(id, key, Word(said["name"]).Trim(), kind)
            : null;

    private static string Word(JsonNode? node) => node is JsonValue value && value.TryGetValue(out string? word) ? word : string.Empty;

    /// <summary>Tuya's letters for what a thing is. Null for what can't be switched on and off, which Binding has no use for yet. A dimmer
    /// switch is only switched, since it numbers its brightness differently from a light.</summary>
    private static ThingKind? Kind(string category) => category switch
    {
        "dj" or "dd" or "dc" or "fwd" or "xdd" or "gyd" or "tyndj" or "sxd" => ThingKind.Light,
        "cz" or "pc" => ThingKind.Plug,
        "kg" or "tdq" or "tgkg" or "tgq" => ThingKind.Switch,
        _ => null,
    };
}
