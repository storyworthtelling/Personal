namespace Codex.Domain.Music;

/// <summary>Why a streaming service played a clip of a song rather than the song.</summary>
public enum StreamPreview
{
    /// <summary>The service gave no reason, or one Score doesn't know.</summary>
    Unsaid,

    /// <summary>The account's plan doesn't cover the whole song.</summary>
    Plan,

    /// <summary>The song has to be bought.</summary>
    Purchase,

    /// <summary>The service wants the app or account to have a higher level of access.</summary>
    AccessTier,
}

/// <summary>
/// A streaming service can answer a play with a preview: a clip of about half a minute, usually cut from the middle of
/// the song, played as an ordinary start with no error. Each service's engine says when it does.
/// </summary>
public static class StreamPreviews
{
    public static string Slug(StreamPreview preview) => preview switch
    {
        StreamPreview.Plan => "plan", // not copy: a log word
        StreamPreview.Purchase => "purchase", // not copy: a log word
        StreamPreview.AccessTier => "access-tier", // not copy: a log word
        _ => "no reason given", // not copy: a log word
    };

    /// <summary>The dog-ear's heading and sentence; <paramref name="service"/> is the service's own name.</summary>
    public static (string Title, string Body) Notice(StreamPreview preview, string service)
    {
        const string Clip = "You’re hearing a short clip from inside the song.";
        return ($"{service} is only playing previews.", preview switch
        {
            StreamPreview.Plan => $"{Clip} {service} says the account’s plan doesn’t cover the whole song.",
            StreamPreview.Purchase => $"{Clip} {service} says the whole song has to be bought.",
            StreamPreview.AccessTier => $"{Clip} {service} says whole songs need a higher level of access than Score has.",
            _ => $"{Clip} {service} didn’t say why.",
        });
    }
}
