namespace Codex.Domain.Music;

/// <summary>What a stream's start can end in short of playing, whichever service Score streams from.</summary>
public enum StreamFailure
{
    /// <summary>The service refused the stream to Score.</summary>
    NotAllowed,

    /// <summary>The account's plan does not carry the track.</summary>
    NotInPlan,

    /// <summary>The track is not carried where the phone is.</summary>
    NotInRegion,

    /// <summary>The account's monthly streaming allowance is spent.</summary>
    QuotaUsed,

    /// <summary>The service could not be reached.</summary>
    Network,

    /// <summary>The service's player failed in a way it says may pass.</summary>
    Retryable,

    /// <summary>The service's player failed in a way it did not name.</summary>
    Unexpected,

    /// <summary>Another device took the account's one stream.</summary>
    AnotherDevice,

    /// <summary>The person's sign-in is missing or no longer good.</summary>
    NotSignedIn,

    /// <summary>The service turned Score's own developer key away.</summary>
    KeyRefused,

    /// <summary>Nothing failed and nothing played: the watch's patience ran out.</summary>
    NeverStarted,
}

/// <summary>What a streaming service's player is doing, in the three ways Score has to tell apart.</summary>
public enum StreamEngineState
{
    /// <summary>Nothing loaded yet, or waiting on the stream: the session reports buffering, never a ready bar that sits still.</summary>
    Loading,
    Playing,
    Paused,
}

/// <summary>What a watched start has come to so far.</summary>
public enum StreamStartVerdict
{
    Waiting,
    Playing,
    NeverStarted,
}

/// <summary>
/// Watches one start. It has played once the engine says PLAYING and the position has moved, since the engine
/// can say PLAYING over a stream that never arrives; it never started once <see cref="Patience"/> has passed without
/// that. Pure: the caller polls the engine and hands in the time.
/// </summary>
/// <param name="patience">For a player slower to its first sound than most; <see cref="Patience"/> otherwise.</param>
public sealed class StreamStartWatch(DateTimeOffset startedAt, TimeSpan? patience = null)
{
    /// <summary>How long a start may take before it is said to have never started. Not evidenced on a device.</summary>
    public static readonly TimeSpan Patience = TimeSpan.FromSeconds(15);

    // A position past this is sound, not a rounding of zero.
    private const double MovedSeconds = 0.5;

    public DateTimeOffset StartedAt { get; } = startedAt;

    public StreamStartVerdict Observe(StreamEngineState state, double positionSeconds, DateTimeOffset now)
    {
        if (state == StreamEngineState.Playing && positionSeconds >= MovedSeconds)
        {
            return StreamStartVerdict.Playing;
        }

        return now - StartedAt >= (patience ?? Patience) ? StreamStartVerdict.NeverStarted : StreamStartVerdict.Waiting;
    }
}

/// <summary>Each failure's word across the media session, its dog-ear sentence and its log name.</summary>
public static class StreamFailures
{
    private const string WordPrefix = "stream-failure:"; // not copy: a PlaybackException message read back by Score

    /// <summary>The short name a log line carries.</summary>
    public static string Slug(StreamFailure failure) => failure switch
    {
        StreamFailure.NotAllowed => "not-allowed", // not copy: a log word
        StreamFailure.NotInPlan => "not-in-plan", // not copy: a log word
        StreamFailure.NotInRegion => "not-in-region", // not copy: a log word
        StreamFailure.QuotaUsed => "quota-used", // not copy: a log word
        StreamFailure.Network => "network", // not copy: a log word
        StreamFailure.Retryable => "retryable", // not copy: a log word
        StreamFailure.AnotherDevice => "another-device", // not copy: a log word
        StreamFailure.NotSignedIn => "not-signed-in", // not copy: a log word
        StreamFailure.KeyRefused => "key-refused", // not copy: a log word
        StreamFailure.NeverStarted => "never-started", // not copy: a log word
        _ => "unexpected", // not copy: a log word
    };

    /// <summary>The message the session's PlaybackException carries, so Score's screen can name the failure.</summary>
    public static string Word(StreamFailure failure) => WordPrefix + Slug(failure);

    public static StreamFailure? FromWord(string? word) =>
        word is not null && word.StartsWith(WordPrefix, StringComparison.Ordinal)
            ? Enum.GetValues<StreamFailure>().Cast<StreamFailure?>().FirstOrDefault(failure => Word(failure!.Value) == word)
            : null;

    /// <summary>The dog-ear's heading and sentence; <paramref name="service"/> is the service's own name.</summary>
    public static (string Title, string Body) Notice(StreamFailure failure, string service) => failure switch
    {
        StreamFailure.NotAllowed => ($"{service} won’t play this in Score.",
            $"{service} refused to stream to Score. The account, or Score’s access to {service}, may not allow playback outside {service}’s own app."),
        StreamFailure.NotInPlan => ($"This song isn’t in the {service} plan.", $"{service} says the account’s plan doesn’t include it."),
        StreamFailure.NotInRegion => ($"{service} doesn’t carry this here.", $"{service} says this song isn’t available where you are."),
        StreamFailure.QuotaUsed => ($"{service}’s monthly limit is used up.", $"{service} won’t stream any more this month on this account."),
        StreamFailure.Network => ($"{service} couldn’t be reached.", "Check you’re online, then try the song again."),
        StreamFailure.Retryable => ($"{service} stumbled.", "Try the song again."),
        StreamFailure.AnotherDevice => ($"{service} is playing somewhere else.",
            "The account streams to a limited number of devices at a time, and another one took its place."),
        StreamFailure.NotSignedIn => ($"{service} needs you to sign in.", $"Sign in to {service} in Settings, then try the song again."),
        StreamFailure.KeyRefused => ($"{service} turned Score’s key away.",
            $"The developer key may have been revoked, or the membership behind it may have lapsed. Settings has the {service} setup."),
        StreamFailure.NeverStarted => ($"{service} didn’t start that song.",
            $"Score waited and nothing played. The weekly log has what {service}’s player was doing."),
        _ => ($"{service} couldn’t play that.", $"Something went wrong inside {service}’s player. The weekly log has the details."),
    };
}

/// <summary>One log line per start: how it ended, the service's error code when it gave one, never the song's id.</summary>
public static class StreamStartLine
{
    public static string Played(string service, TimeSpan took, double at, double? length, StreamPreview? preview) =>
        $"{service} START played after {(int)took.TotalSeconds} s, at {(int)at} s of "
        + (length is { } whole ? $"{(int)whole} s" : "an unknown length")
        + (preview is { } why ? $", a preview only ({StreamPreviews.Slug(why)})" : string.Empty);

    public static string NeverStarted(string service, string? engineState) => $"{service} START never started (engine {engineState ?? "none"})";

    public static string Failed(string service, StreamFailure failure, string? errorCode) =>
        string.IsNullOrWhiteSpace(errorCode)
            ? $"{service} START failed: {StreamFailures.Slug(failure)}"
            : $"{service} START failed: {StreamFailures.Slug(failure)} (code {errorCode})";
}
