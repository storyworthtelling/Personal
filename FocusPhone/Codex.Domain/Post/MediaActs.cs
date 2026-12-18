using Codex.Domain.Timeline;

namespace Codex.Domain.Post;

/// <summary>What can be done with a picture or clip seen full size in Post.</summary>
public enum MediaAct
{
    /// <summary>Hand it to whatever the phone offers.</summary>
    Share,

    /// <summary>Choose where to keep it: Google Photos, Plate, Drive or this phone.</summary>
    Save,

    /// <summary>Hand it to Google Photos by name.</summary>
    SaveToPhotos,

    /// <summary>Hand it to Plate by name, to wait in the darkroom.</summary>
    SendToPlate,

    /// <summary>Hand it to Drive by name.</summary>
    SaveToDrive,

    /// <summary>Write it into the phone's own pictures or movies, in Post's folder.</summary>
    SaveToPhone,

    /// <summary>Send it on to someone chosen in the Rolodex, by the road a reply takes.</summary>
    Forward,
}

/// <summary>
/// The viewer's bar (Phase 2, release 1): Share, Save and Forward, Forward last (the one that stays inside Post). Save
/// opens a card of the places a picture or clip can be kept (owner's request, Dec 2026): Google Photos, Plate (its
/// darkroom keeps pictures and videos), Drive, each only where it is installed, and this phone, always.
/// </summary>
public static class MediaActs
{
    /// <summary>Which of the apps a picture can be handed to are on the phone.</summary>
    public sealed record Installed(bool Drive, bool Plate, bool Photos);

    public static IReadOnlyList<MediaAct> For(AttachmentRef attachment, Installed installed) =>
        AttachmentPlan.For(attachment) == AttachmentAction.Refuse
            ? []
            : [MediaAct.Share, MediaAct.Save, MediaAct.Forward];

    /// <summary>Where Save can keep it, in the card's order.</summary>
    public static IReadOnlyList<MediaAct> Places(AttachmentRef attachment, Installed installed)
    {
        if (AttachmentPlan.For(attachment) == AttachmentAction.Refuse)
        {
            return [];
        }
        var places = new List<MediaAct>();
        if (installed.Photos)
        {
            places.Add(MediaAct.SaveToPhotos);
        }
        if (installed.Plate)
        {
            places.Add(MediaAct.SendToPlate);
        }
        if (installed.Drive)
        {
            places.Add(MediaAct.SaveToDrive);
        }
        places.Add(MediaAct.SaveToPhone);
        return places;
    }

    /// <summary>The quiet line under a place on the Save card; only Plate needs one, since it alone doesn't keep it at once.</summary>
    public static string? Detail(MediaAct act) =>
        act == MediaAct.SendToPlate ? "Waits in the Darkroom until you send it" : null;

    public static string Label(MediaAct act) => act switch
    {
        MediaAct.Share => "Share",
        MediaAct.Save => "Save",
        MediaAct.SaveToPhotos => "Google Photos",
        MediaAct.SendToPlate => "Plate",
        MediaAct.SaveToDrive => "Drive",
        MediaAct.SaveToPhone => "This phone",
        MediaAct.Forward => "Forward",
        _ => throw new ArgumentOutOfRangeException(nameof(act), act, "An act with no words would be a blank button."),
    };

    /// <summary>The Save card's heading.</summary>
    public static string SaveTitle(AttachmentRef attachment) => IsVideo(attachment) ? "Save the video" : "Save the picture";

    /// <summary>Where a picture or clip saved to this phone lands: Post's folder among its pictures or its movies.</summary>
    public static string PhoneFolder(AttachmentRef attachment) => IsVideo(attachment) ? "Movies/Post" : "Pictures/Post"; // not copy: MediaStore relative paths

    /// <summary>A saved file's name: when it was saved and what it is, never the name its sender chose.</summary>
    public static string PhoneName(AttachmentRef attachment, DateTime savedLocal) =>
        $"post_{savedLocal:yyyyMMdd_HHmmss}.{Extension(attachment)}"; // not copy: a file name

    private static string Extension(AttachmentRef attachment) => attachment.MimeType.ToLowerInvariant() switch
    {
        "image/png" => "png",
        "image/gif" => "gif",
        "image/webp" => "webp",
        "image/heic" or "image/heif" => "heic",
        "video/3gpp" => "3gp",
        "video/webm" => "webm",
        "video/quicktime" => "mov",
        _ => IsVideo(attachment) ? "mp4" : "jpg",
    };

    /// <summary>The name a picture or clip leaves under: what it is, never the name its sender chose.</summary>
    public static string OutboundName(AttachmentRef attachment) => IsVideo(attachment) ? "video" : "photo";

    /// <summary>The viewer's heading.</summary>
    public static string Title(AttachmentRef attachment) => IsVideo(attachment) ? "A video" : "A picture";

    public static bool IsVideo(AttachmentRef attachment) =>
        attachment.MimeType.StartsWith("video/", StringComparison.OrdinalIgnoreCase);
}
