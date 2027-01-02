using System.Text.Json.Nodes;

namespace Storyworthtelling.Cast;

public enum CastState
{
    Idle,
    Buffering,
    Playing,
    Paused,
}

public enum IdleReason
{
    None,
    Finished,
    Cancelled,
    Interrupted,
    Error,
}

/// <summary>What a speaker says it is playing. It speaks up when something changes, so the place is worked on from <see cref="At"/>.</summary>
/// <param name="MoreComing">The queue has gone on, and the next song is being fetched.</param>
public sealed record CastStatus(
    int Session, CastState State, IdleReason Why, string? Address, TimeSpan Position, TimeSpan? Duration, double Rate, bool MoreComing, DateTimeOffset At)
{
    public static readonly CastStatus Nothing = new(0, CastState.Idle, IdleReason.None, null, TimeSpan.Zero, null, 1, false, default);

    public TimeSpan PositionAt(DateTimeOffset now) =>
        State != CastState.Playing ? Position
        : Position + (now - At) * Rate is var moved && Duration is { } end && moved > end ? end
        : moved;

    /// <summary>
    /// Reads a MEDIA_STATUS. A speaker leaves out what hasn't changed, so the last one fills the gaps, unless it is about
    /// another session. Null when it says nothing is loaded at all.
    /// </summary>
    internal static CastStatus? Read(JsonObject message, CastStatus last, DateTimeOffset now)
    {
        if ((message["status"] as JsonArray)?.FirstOrDefault() is not JsonObject status)
        {
            return null;
        }

        var session = (int)(Number(status["mediaSessionId"]) ?? last.Session);
        var held = session == last.Session ? last : Nothing;
        var media = status["media"] as JsonObject ?? (status["extendedStatus"] as JsonObject)?["media"] as JsonObject;
        var address = Word(media?["contentId"]) ?? held.Address;
        return new(
            session,
            Word(status["playerState"]) switch
            {
                "PLAYING" => CastState.Playing,
                "PAUSED" => CastState.Paused,
                "BUFFERING" or "LOADING" => CastState.Buffering,
                "IDLE" => CastState.Idle,
                _ => held.State,
            },
            Word(status["idleReason"]) switch
            {
                "FINISHED" => IdleReason.Finished,
                "CANCELLED" => IdleReason.Cancelled,
                "INTERRUPTED" => IdleReason.Interrupted,
                "ERROR" => IdleReason.Error,
                _ => IdleReason.None,
            },
            address,
            TimeSpan.FromSeconds(Number(status["currentTime"]) ?? (address == held.Address ? held.PositionAt(now).TotalSeconds : 0)),
            Number(media?["duration"]) is { } length and > 0 ? TimeSpan.FromSeconds(length) : address == held.Address ? held.Duration : null,
            Number(status["playbackRate"]) is { } rate and > 0 ? rate : held.Rate,
            status["loadingItemId"] is not null,
            now);
    }

    internal static string? Word(JsonNode? node) => node is JsonValue value && value.TryGetValue<string>(out var word) ? word : null;

    internal static double? Number(JsonNode? node) =>
        node is JsonValue value && value.TryGetValue<double>(out var number) && double.IsFinite(number) ? number : null;
}
