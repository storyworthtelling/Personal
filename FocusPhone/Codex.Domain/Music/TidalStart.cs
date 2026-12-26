namespace Codex.Domain.Music;

/// <summary>What a TIDAL start can end in short of playing (Phase 2, release 1: TIDAL signed in and played nothing).</summary>
public enum TidalFailure
{
    /// <summary>TIDAL refused the stream to this client.</summary>
    NotAllowed,

    /// <summary>The account's plan does not carry the track.</summary>
    NotInPlan,

    /// <summary>The track is not carried where the phone is.</summary>
    NotInRegion,

    /// <summary>The account's monthly streaming allowance is spent.</summary>
    QuotaUsed,

    /// <summary>TIDAL could not be reached.</summary>
    Network,

    /// <summary>TIDAL's own player failed in a way it says may pass.</summary>
    Retryable,

    /// <summary>TIDAL's own player failed in a way it did not name.</summary>
    Unexpected,

    /// <summary>Another device took the account's one stream.</summary>
    AnotherDevice,

    /// <summary>Nothing failed and nothing played: the watch's patience ran out.</summary>
    NeverStarted,
}

/// <summary>What a watched TIDAL start has come to so far.</summary>
public enum TidalStartVerdict
{
    Waiting,
    Playing,
    NeverStarted,
}

/// <summary>
/// Watches one TIDAL start. It has played once the engine says PLAYING and the position has moved, since the engine
/// can say PLAYING over a stream that never arrives; it never started once <see cref="Patience"/> has passed without
/// that. Pure: the caller polls the engine and hands in the time.
/// </summary>
public sealed class TidalStartWatch(DateTimeOffset startedAt)
{
    /// <summary>How long a start may take before it is said to have never started. Not evidenced on a device.</summary>
    public static readonly TimeSpan Patience = TimeSpan.FromSeconds(15);

    // A position past this is sound, not a rounding of zero.
    private const double MovedSeconds = 0.5;

    public DateTimeOffset StartedAt { get; } = startedAt;

    public TidalStartVerdict Observe(string? engineState, double positionSeconds, DateTimeOffset now)
    {
        if (engineState == TidalEngine.Playing && positionSeconds >= MovedSeconds)
        {
            return TidalStartVerdict.Playing;
        }

        return now - StartedAt >= Patience ? TidalStartVerdict.NeverStarted : TidalStartVerdict.Waiting;
    }
}

/// <summary>TIDAL's engine states, by their enum names.</summary>
public static class TidalEngine
{
    public const string Playing = "PLAYING"; // not copy: TIDAL's enum name

    /// <summary>
    /// Whether the engine is still fetching: IDLE (nothing loaded yet) or STALLED (waiting on the stream), or no state
    /// at all. The media session reports buffering then, rather than a ready bar that never moves.
    /// </summary>
    public static bool IsLoading(string? state) => state is null or "IDLE" or "STALLED"; // not copy: TIDAL's enum names
}

/// <summary>Each failure's word across the media session, its dog-ear sentence and its log name.</summary>
public static class TidalFailures
{
    private const string WordPrefix = "tidal-failure:"; // not copy: a PlaybackException message read back by Score

    /// <summary>The failure for a TIDAL <c>Event.Error</c> subclass's simple name; one it does not know is Unexpected.</summary>
    public static TidalFailure FromErrorName(string? name) => name switch
    {
        "NotAllowed" => TidalFailure.NotAllowed, // not copy: TIDAL's class names
        "ContentNotAvailableForSubscription" => TidalFailure.NotInPlan, // not copy: TIDAL's class name
        "ContentNotAvailableInLocation" => TidalFailure.NotInRegion, // not copy: TIDAL's class name
        "MonthlyStreamQuotaExceeded" => TidalFailure.QuotaUsed, // not copy: TIDAL's class name
        "Network" => TidalFailure.Network, // not copy: TIDAL's class name
        "Retryable" => TidalFailure.Retryable, // not copy: TIDAL's class name
        _ => TidalFailure.Unexpected,
    };

    /// <summary>The short name a log line carries.</summary>
    public static string Slug(TidalFailure failure) => failure switch
    {
        TidalFailure.NotAllowed => "not-allowed", // not copy: a log word
        TidalFailure.NotInPlan => "not-in-plan", // not copy: a log word
        TidalFailure.NotInRegion => "not-in-region", // not copy: a log word
        TidalFailure.QuotaUsed => "quota-used", // not copy: a log word
        TidalFailure.Network => "network", // not copy: a log word
        TidalFailure.Retryable => "retryable", // not copy: a log word
        TidalFailure.AnotherDevice => "another-device", // not copy: a log word
        TidalFailure.NeverStarted => "never-started", // not copy: a log word
        _ => "unexpected", // not copy: a log word
    };

    /// <summary>The message the session's PlaybackException carries, so Score's screen can name the failure.</summary>
    public static string Word(TidalFailure failure) => WordPrefix + Slug(failure);

    public static TidalFailure? FromWord(string? word) =>
        word is not null && word.StartsWith(WordPrefix, StringComparison.Ordinal)
            ? Enum.GetValues<TidalFailure>().Cast<TidalFailure?>().FirstOrDefault(failure => Word(failure!.Value) == word)
            : null;

    /// <summary>The dog-ear's heading and sentence.</summary>
    public static (string Title, string Body) Notice(TidalFailure failure) => failure switch
    {
        TidalFailure.NotAllowed => ("TIDAL won’t play this in Score.",
            "TIDAL refused to stream to Score. The account, or Score’s access to TIDAL, may not allow playback outside TIDAL’s own app."),
        TidalFailure.NotInPlan => ("This track isn’t in the TIDAL plan.", "TIDAL says the account’s plan doesn’t include it."),
        TidalFailure.NotInRegion => ("TIDAL doesn’t carry this here.", "TIDAL says this track isn’t available where you are."),
        TidalFailure.QuotaUsed => ("TIDAL’s monthly limit is used up.", "TIDAL won’t stream any more this month on this account."),
        TidalFailure.Network => ("TIDAL couldn’t be reached.", "Check you’re online, then try the track again."),
        TidalFailure.Retryable => ("TIDAL stumbled.", "Try the track again."),
        TidalFailure.AnotherDevice => ("TIDAL is playing somewhere else.",
            "The account streams to one device at a time, and another one took it."),
        TidalFailure.NeverStarted => ("TIDAL didn’t start that track.",
            "Score waited and nothing played. The weekly log has what TIDAL’s player was doing."),
        _ => ("TIDAL couldn’t play that.", "Something went wrong inside TIDAL’s player. The weekly log has the details."),
    };
}

/// <summary>One log line per TIDAL start: how it ended, TIDAL's error code when it gave one, never the product id.</summary>
public static class TidalStartLine
{
    public static string Played(TimeSpan took, double at, double? length, TidalPreview? preview) =>
        $"TIDAL START played after {(int)took.TotalSeconds} s, at {(int)at} s of "
        + (length is { } whole ? $"{(int)whole} s" : "an unknown length")
        + (preview is { } why ? $", a preview only ({TidalPreviews.Slug(why)})" : string.Empty);

    public static string NeverStarted(string? engineState) => $"TIDAL START never started (engine {engineState ?? "none"})";

    public static string Failed(TidalFailure failure, string? errorCode) =>
        string.IsNullOrWhiteSpace(errorCode)
            ? $"TIDAL START failed: {TidalFailures.Slug(failure)}"
            : $"TIDAL START failed: {TidalFailures.Slug(failure)} (code {errorCode})";
}
