using Codex.Domain.Timeline;

namespace Codex.Domain.Post;

/// <summary>What can be done with a picture or clip seen full size in Post.</summary>
public enum MediaAct
{
    /// <summary>Hand it to whatever the phone offers.</summary>
    Share,

    /// <summary>Hand it to Drive by name.</summary>
    SaveToDrive,

    /// <summary>Hand it to Plate by name, to wait in the darkroom.</summary>
    SendToPlate,

    /// <summary>Send it on to someone chosen in the Rolodex, by the road a reply takes.</summary>
    Forward,
}

/// <summary>
/// The viewer's bar (Phase 2, release 1): what a picture or clip seen full size in Post offers, in bar order with
/// Forward last (the one that stays inside Post), each only where it can work.
/// </summary>
public static class MediaActs
{
    /// <summary>Which of the apps a picture can be handed to are on the phone.</summary>
    public sealed record Installed(bool Drive, bool Plate);

    public static IReadOnlyList<MediaAct> For(AttachmentRef attachment, Installed installed)
    {
        if (AttachmentPlan.For(attachment) == AttachmentAction.Refuse)
        {
            return [];
        }

        var acts = new List<MediaAct> { MediaAct.Share };
        if (installed.Drive)
        {
            acts.Add(MediaAct.SaveToDrive);
        }
        // Plate's darkroom keeps pictures; a clip has nowhere to wait there.
        if (installed.Plate && !IsVideo(attachment))
        {
            acts.Add(MediaAct.SendToPlate);
        }
        acts.Add(MediaAct.Forward);
        return acts;
    }

    public static string Label(MediaAct act) => act switch
    {
        MediaAct.Share => "Share",
        MediaAct.SaveToDrive => "Save to Drive",
        MediaAct.SendToPlate => "Send to Plate",
        MediaAct.Forward => "Forward",
        _ => throw new ArgumentOutOfRangeException(nameof(act), act, "An act with no words would be a blank button."),
    };

    /// <summary>The name a picture or clip leaves under: what it is, never the name its sender chose.</summary>
    public static string OutboundName(AttachmentRef attachment) => IsVideo(attachment) ? "video" : "photo";

    /// <summary>The viewer's heading.</summary>
    public static string Title(AttachmentRef attachment) => IsVideo(attachment) ? "A video" : "A picture";

    public static bool IsVideo(AttachmentRef attachment) =>
        attachment.MimeType.StartsWith("video/", StringComparison.OrdinalIgnoreCase);
}
