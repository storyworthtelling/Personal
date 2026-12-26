namespace Codex.Domain.Music;

/// <summary>
/// What TIDAL's own player says, read into the words every streaming service shares (<see cref="StreamEngineState"/>,
/// <see cref="StreamFailure"/>, <see cref="StreamPreview"/>). Score streams from Apple Music now; this is kept with the
/// rest of the TIDAL path (Score.Android.csproj's <c>StreamFrom</c>).
/// </summary>
public static class TidalEngine
{
    /// <summary>The engine's state by its enum name. IDLE is nothing loaded yet and STALLED is waiting on the stream.</summary>
    public static StreamEngineState Read(string? state) => state switch
    {
        "PLAYING" => StreamEngineState.Playing, // not copy: TIDAL's enum name
        null or "IDLE" or "STALLED" => StreamEngineState.Loading, // not copy: TIDAL's enum names
        _ => StreamEngineState.Paused,
    };

    /// <summary>The failure for a TIDAL <c>Event.Error</c> subclass's simple name; one it does not know is Unexpected.</summary>
    public static StreamFailure Failure(string? name) => name switch
    {
        "NotAllowed" => StreamFailure.NotAllowed, // not copy: TIDAL's class names
        "ContentNotAvailableForSubscription" => StreamFailure.NotInPlan, // not copy: TIDAL's class name
        "ContentNotAvailableInLocation" => StreamFailure.NotInRegion, // not copy: TIDAL's class name
        "MonthlyStreamQuotaExceeded" => StreamFailure.QuotaUsed, // not copy: TIDAL's class name
        "Network" => StreamFailure.Network, // not copy: TIDAL's class name
        "Retryable" => StreamFailure.Retryable, // not copy: TIDAL's class name
        _ => StreamFailure.Unexpected,
    };

    /// <summary>The reason a track is a preview, or null when it is the whole song (or TIDAL hasn't said).</summary>
    public static StreamPreview? Preview(string? presentation, string? reason) =>
        presentation != "PREVIEW" // not copy: TIDAL's enum name
            ? null
            : reason switch
            {
                "SUBSCRIPTION" => StreamPreview.Plan, // not copy: TIDAL's enum name
                "PURCHASE" => StreamPreview.Purchase, // not copy: TIDAL's enum name
                "HIGHER_ACCESS_TIER" => StreamPreview.AccessTier, // not copy: TIDAL's enum name
                _ => StreamPreview.Unsaid,
            };
}
