using System.Text.Json;

namespace Codex.Domain.Music;

/// <summary>Something the player's page told Score.</summary>
public abstract record AppleMusicEvent
{
    /// <summary>MusicKit loaded and took the developer token.</summary>
    public sealed record Ready : AppleMusicEvent;

    /// <summary>What the player is doing, where it is and how long the song is, in seconds. <paramref name="Load"/> is the load it is about.</summary>
    public sealed record Moved(int Load, StreamEngineState State, double Position, double? Length, string Word) : AppleMusicEvent;

    /// <summary>The song played to its end.</summary>
    public sealed record Ended(int Load) : AppleMusicEvent;

    /// <summary>Apple is playing a clip rather than the song.</summary>
    public sealed record Preview(int Load) : AppleMusicEvent;

    public sealed record Failed(int Load, StreamFailure Failure, string Code) : AppleMusicEvent;

    /// <summary>The person signed in; the token is theirs, and never printed.</summary>
    public sealed record SignedIn(string UserToken) : AppleMusicEvent
    {
        public override string ToString() => nameof(SignedIn);
    }

    public sealed record SignInFailed(string Code) : AppleMusicEvent;
}

/// <summary>
/// The words Score and its Apple Music page say to each other, as JSON over one message port. Each song is loaded under a
/// number, and the page repeats it on everything it says, so word of a song already skipped past is told apart. A message
/// that doesn't read is null and passed over: the page runs Apple's script, and nothing it says may bring Score down.
/// </summary>
public static class AppleMusicWire
{
    // MusicKit's PlaybackStates.
    private const int Playing = 2;
    private const int Paused = 3;

    public static string Configure(string developerToken, string? userToken) =>
        Say(new { say = "configure", developerToken, userToken = userToken ?? string.Empty });

    public static string UserToken(string userToken) => Say(new { say = "token", userToken });

    public static string Load(int load, string songId) => Say(new { say = "load", load, song = songId });

    public static string Play() => Say(new { say = "play" });

    public static string Pause() => Say(new { say = "pause" });

    public static string Seek(double seconds) => Say(new { say = "seek", seconds });

    public static string SignIn() => Say(new { say = "sign-in" });

    public static AppleMusicEvent? Read(string? message)
    {
        if (string.IsNullOrEmpty(message))
        {
            return null;
        }

        try
        {
            using var document = JsonDocument.Parse(message);
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
            {
                return null;
            }

            var load = root.TryGetProperty("load", out var number) && number.TryGetInt32(out var parsed) ? parsed : 0;
            return Text(root, "say") switch
            {
                "ready" => new AppleMusicEvent.Ready(),
                "moved" => Moved(root, load),
                "ended" => new AppleMusicEvent.Ended(load),
                "preview" => new AppleMusicEvent.Preview(load),
                "failed" => new AppleMusicEvent.Failed(load, Failure(Text(root, "code")), Code(Text(root, "code"))),
                "signed-in" when Text(root, "token") is { Length: > 0 } token => new AppleMusicEvent.SignedIn(token),
                "sign-in-failed" => new AppleMusicEvent.SignInFailed(Code(Text(root, "code"))),
                _ => null,
            };
        }
        catch (Exception e) when (e is JsonException or InvalidOperationException)
        {
            return null;
        }
    }

    /// <summary>
    /// The token in what Apple's sign-in window posts to the page that opened it (a JSON-RPC call, <c>authorize</c>, whose
    /// first parameter it is), for a web view that lost the link between the two; null for anything else it posts.
    /// </summary>
    public static string? AuthorizedToken(string? posted)
    {
        if (string.IsNullOrEmpty(posted))
        {
            return null;
        }

        try
        {
            using var document = JsonDocument.Parse(posted);
            var root = document.RootElement;
            return root.ValueKind == JsonValueKind.Object
                && Text(root, "method") == "authorize" // not copy: Apple's method name
                && root.TryGetProperty("params", out var given) && given.ValueKind == JsonValueKind.Array && given.GetArrayLength() > 0
                && given[0].ValueKind == JsonValueKind.String && given[0].GetString() is { Length: > 0 } token
                    ? token
                    : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    /// <summary>The failure for a MusicKit error's name; one Score doesn't know is Unexpected.</summary>
    public static StreamFailure Failure(string? code) => code switch
    {
        // not copy: MusicKit's error names, down to the last
        "AUTHORIZATION_ERROR" or "TOKEN_EXPIRED" => StreamFailure.NotSignedIn, // not copy: as above
        "UNAUTHORIZED_ERROR" or "CONFIGURATION_ERROR" => StreamFailure.KeyRefused, // not copy: as above
        "SUBSCRIPTION_ERROR" or "STREAM_UPSELL" or "ACCESS_DENIED" => StreamFailure.NotInPlan, // not copy: as above
        "CONTENT_UNAVAILABLE" or "CONTENT_EQUIVALENT" or "CONTENT_RESTRICTED" or "GEO_BLOCK" or "NOT_FOUND"
            => StreamFailure.NotInRegion, // not copy: as above
        "DEVICE_LIMIT" => StreamFailure.AnotherDevice, // not copy: as above
        "NETWORK_ERROR" or "TIMED_OUT" or "SCRIPT_UNREACHABLE" => StreamFailure.Network, // not copy: as above
        "SERVER_ERROR" or "SERVICE_UNAVAILABLE" or "QUOTA_EXCEEDED" or "BUFFER_STALLED_ERROR" or "REQUEST_ERROR"
            => StreamFailure.Retryable, // not copy: as above
        "MEDIA_KEY" or "MEDIA_LICENSE" or "MEDIA_CERTIFICATE" or "OUTPUT_RESTRICTED" or "WIDEVINE_CDM_EXPIRED" or "UNSUPPORTED_ERROR"
            => StreamFailure.NotAllowed, // not copy: as above
        _ => StreamFailure.Unexpected,
    };

    private static AppleMusicEvent.Moved Moved(JsonElement root, int load)
    {
        var state = root.TryGetProperty("state", out var value) && value.TryGetInt32(out var number) ? number : 0;
        var length = Number(root, "length");
        return new(
            load,
            state switch
            {
                Playing => StreamEngineState.Playing,
                Paused => StreamEngineState.Paused,
                _ => StreamEngineState.Loading,
            },
            Math.Max(0, Number(root, "position") ?? 0),
            length > 0 ? length : null,
            state.ToString(System.Globalization.CultureInfo.InvariantCulture));
    }

    // A code reaches the log, so only MusicKit's own shape of name does: an error's free words could name a song.
    private static string Code(string? code) =>
        code is { Length: > 0 and <= 40 } && code.All(c => char.IsAsciiLetterUpper(c) || char.IsAsciiDigit(c) || c == '_')
            ? code
            : "UNNAMED"; // not copy: a log word

    private static string? Text(JsonElement root, string name) =>
        root.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;

    private static double? Number(JsonElement root, string name) =>
        root.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.Number && value.TryGetDouble(out var number)
            && double.IsFinite(number) ? number : null;

    private static string Say(object message) => JsonSerializer.Serialize(message);
}
