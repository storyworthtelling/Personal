using Codex.Domain.Timeline;

namespace Codex.Domain.Post;

/// <summary>What Post should do with one attachment.</summary>
public enum AttachmentAction
{
    /// <summary>Show it here. Only for things Post can honestly render.</summary>
    ShowInline,

    /// <summary>
    /// See it full size inside Post: a picture or a clip, with Plate, Drive, forward and share offered from there
    /// (Phase 2, release 1).
    /// </summary>
    ViewInPost,

    /// <summary>Hand it to whatever on the phone can open it.</summary>
    HandOff,

    /// <summary>Do not open it, and say why.</summary>
    Refuse,
}

/// <summary>What a tap on a message does about what it carries.</summary>
public enum TapOutcome
{
    /// <summary>Nothing is attached.</summary>
    None,

    /// <summary>One thing is attached: open it.</summary>
    Open,

    /// <summary>Several things are attached: list them to choose from.</summary>
    List,
}

/// <summary>The decision a tap makes, with the one attachment to open when there is exactly one.</summary>
public sealed record TapDecision(TapOutcome Outcome, AttachmentRef? Attachment);

/// <summary>A picture or clip a thread draws in place, and whether it is a clip.</summary>
public sealed record InlineMedia(AttachmentRef Attachment, bool IsVideo);

/// <summary>
/// What to do with an attachment, decided here rather than on the device.
///
/// Post is <b>not a file manager</b> — the owner's rule — so an attachment is viewed, or
/// handed to the app whose job it is, and never accumulated. A picture or clip is seen in
/// Post itself, because leaving Post to look at what someone sent is exactly the seam this
/// phone exists to remove; Plate is one of the places it can be sent from there.
///
/// The refusals matter more than the openings. A stranger chose the file's name, its
/// extension and its declared type, so a disagreement between them is resolved toward the
/// more dangerous reading rather than the more convenient one, and an installer is never
/// something a phone with sideloading switched off should offer to open.
/// </summary>
public static class AttachmentPlan
{
    /// <summary>Past this, an attachment is handed off rather than opened in Post.</summary>
    public const long InlineLimitBytes = 10L * 1024 * 1024;

    /// <summary>A clip's own limit: the size a thread already draws one up to.</summary>
    public const long ClipLimitBytes = 25L * 1024 * 1024;

    private static readonly string[] RefusedTypes =
    [
        "application/vnd.android.package-archive",
        "application/x-msdownload",
        "application/x-msdos-program",
        "application/x-sh",
        "application/octet-stream",
    ];

    private static readonly string[] RefusedExtensions =
        [".apk", ".exe", ".bat", ".cmd", ".sh", ".scr", ".msi", ".jar"];

    public static AttachmentAction For(AttachmentRef attachment)
    {
        var mime = attachment.MimeType ?? string.Empty;
        var name = attachment.FileName ?? string.Empty;

        // The name and the type were both chosen by whoever sent it, so a file called
        // .apk is refused however innocently it declares itself — and vice versa.
        if (RefusedTypes.Contains(mime, StringComparer.OrdinalIgnoreCase)
            || RefusedExtensions.Any(extension => name.EndsWith(extension, StringComparison.OrdinalIgnoreCase)))
        {
            return AttachmentAction.Refuse;
        }

        if (mime.StartsWith("video/", StringComparison.OrdinalIgnoreCase))
        {
            return attachment.SizeBytes > ClipLimitBytes ? AttachmentAction.HandOff : AttachmentAction.ViewInPost;
        }

        if (attachment.SizeBytes > InlineLimitBytes)
        {
            return AttachmentAction.HandOff;
        }

        if (mime.StartsWith("image/", StringComparison.OrdinalIgnoreCase))
        {
            return AttachmentAction.ViewInPost;
        }

        if (mime.StartsWith("text/", StringComparison.OrdinalIgnoreCase))
        {
            return AttachmentAction.ShowInline;
        }

        return AttachmentAction.HandOff;
    }

    /// <summary>
    /// A tap on a message that carries attachments. One opens straight away; several are listed. Without this a
    /// received picture or video sat behind a long-press and a second card, and read as missing.
    /// </summary>
    public static TapDecision OnTap(IReadOnlyList<AttachmentRef> attachments) => attachments.Count switch
    {
        0 => new TapDecision(TapOutcome.None, null),
        1 => new TapDecision(TapOutcome.Open, attachments[0]),
        _ => new TapDecision(TapOutcome.List, null),
    };

    /// <summary>Most pictures and clips one message draws in a thread.</summary>
    public const int MaxInlineMedia = 4;

    /// <summary>
    /// The pictures and clips a thread shows in place under a message, in the order they came. Anything the plan
    /// refuses is left out whatever it calls itself, and so is everything that is not an image or a video.
    /// </summary>
    public static IReadOnlyList<InlineMedia> InlineMedia(IReadOnlyList<AttachmentRef> attachments) => attachments
        .Where(attachment => For(attachment) != AttachmentAction.Refuse)
        .Select(attachment => new InlineMedia(attachment, IsType(attachment, "video/")))
        .Where(media => media.IsVideo || IsType(media.Attachment, "image/"))
        .Take(MaxInlineMedia)
        .ToList();

    private static bool IsType(AttachmentRef attachment, string prefix) =>
        (attachment.MimeType ?? string.Empty).StartsWith(prefix, StringComparison.OrdinalIgnoreCase);

    /// <summary>A count in words, because a MIME type is not something to put on a button.</summary>
    public static string Label(IReadOnlyList<AttachmentRef> attachments) =>
        attachments.Count == 1 ? "1 attachment" : $"{attachments.Count} attachments";
}
