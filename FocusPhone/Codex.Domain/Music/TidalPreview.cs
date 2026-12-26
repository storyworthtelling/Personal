namespace Codex.Domain.Music;

/// <summary>Why TIDAL played a clip of a song rather than the song.</summary>
public enum TidalPreview
{
    /// <summary>TIDAL gave no reason, or one Score doesn't know.</summary>
    Unsaid,

    /// <summary>The account's plan doesn't cover the whole song.</summary>
    Plan,

    /// <summary>The song has to be bought.</summary>
    Purchase,

    /// <summary>TIDAL wants the app or account to have a higher level of access.</summary>
    AccessTier,
}

/// <summary>
/// TIDAL can answer a play with a preview: a clip of about half a minute, usually cut from the middle of the song, played
/// as an ordinary start with no error. Its player marks each track FULL or PREVIEW, which this reads.
/// </summary>
public static class TidalPreviews
{
    /// <summary>The reason a track is a preview, or null when it is the whole song (or TIDAL hasn't said).</summary>
    public static TidalPreview? Read(string? presentation, string? reason) =>
        presentation != "PREVIEW" // not copy: TIDAL's enum name
            ? null
            : reason switch
            {
                "SUBSCRIPTION" => TidalPreview.Plan, // not copy: TIDAL's enum name
                "PURCHASE" => TidalPreview.Purchase, // not copy: TIDAL's enum name
                "HIGHER_ACCESS_TIER" => TidalPreview.AccessTier, // not copy: TIDAL's enum name
                _ => TidalPreview.Unsaid,
            };

    public static string Slug(TidalPreview preview) => preview switch
    {
        TidalPreview.Plan => "plan", // not copy: a log word
        TidalPreview.Purchase => "purchase", // not copy: a log word
        TidalPreview.AccessTier => "access-tier", // not copy: a log word
        _ => "no reason given", // not copy: a log word
    };

    /// <summary>The dog-ear's heading and sentence.</summary>
    public static (string Title, string Body) Notice(TidalPreview preview) => preview switch
    {
        TidalPreview.Plan => ("TIDAL is only playing previews.",
            "You’re hearing a short clip from inside the song. TIDAL says the account’s plan doesn’t cover the whole song."),
        TidalPreview.Purchase => ("TIDAL is only playing previews.",
            "You’re hearing a short clip from inside the song. TIDAL says the whole song has to be bought."),
        TidalPreview.AccessTier => ("TIDAL is only playing previews.",
            "You’re hearing a short clip from inside the song. TIDAL says whole songs need a higher level of access than Score has."),
        _ => ("TIDAL is only playing previews.",
            "You’re hearing a short clip from inside the song. TIDAL didn’t say why."),
    };
}
