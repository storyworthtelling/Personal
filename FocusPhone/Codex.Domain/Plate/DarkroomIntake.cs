using Codex.Domain.Policy;

namespace Codex.Domain.Plate;

/// <summary>What the darkroom does with a picture sent to it.</summary>
public enum IntakeKind
{
    /// <summary>A JPEG: kept byte for byte.</summary>
    Keep,

    /// <summary>Another picture: decoded and kept as a JPEG, which is what the darkroom and its editor read.</summary>
    Reencode,

    /// <summary>A video: kept byte for byte under its own kind's extension (owner's approval, Dec 2026).</summary>
    KeepVideo,

    /// <summary>Neither a picture nor a video: refused.</summary>
    Refuse,
}

/// <summary>
/// Post sends a picture to Plate (Phase 2, release 1): it waits in the darkroom like a capture, to be edited, sent or
/// deleted there. The contract is an explicit component behind a signature permission, like the card read
/// (<see cref="ReadRequest"/>): Post names <see cref="Activity"/> with a <c>SEND</c> carrying the picture as a
/// readable stream and <see cref="VersionExtra"/>, and Plate answers OK once the picture is in the room.
/// </summary>
public static class DarkroomIntake
{
    public const string Activity = PolicyContext.PlatePackage + ".DarkroomIntakeActivity";

    public const string Permission = PolicyContext.PlatePackage + ".SEND_TO_DARKROOM";

    public const string VersionExtra = "v";

    /// <summary>Who sent it, as Post names them; optional.</summary>
    public const string FromExtra = "from";

    /// <summary>Version 2 carries videos and who sent it. A Plate that reads only 1 refuses the send whole.</summary>
    public const int Version = 2;

    /// <summary>The video kinds the darkroom names by their own extension; anything else is kept as an .mp4.</summary>
    public static readonly IReadOnlyList<string> VideoExtensions = ["mp4", "3gp", "webm", "mov", "mkv"];

    public static bool Reads(int version) => version <= Version;

    public static IntakeKind Plan(string? mime) => (mime ?? string.Empty).ToLowerInvariant() switch
    {
        "image/jpeg" or "image/jpg" => IntakeKind.Keep,
        var other when other.StartsWith("image/", StringComparison.Ordinal) => IntakeKind.Reencode,
        var other when other.StartsWith("video/", StringComparison.Ordinal) => IntakeKind.KeepVideo,
        _ => IntakeKind.Refuse,
    };

    /// <summary>A .jpg name dated like a capture's, so <see cref="DarkroomSweep"/> finds it if its listing is lost.</summary>
    public static string FileName(DateTime arrived) => FileName(arrived, "image/jpeg");

    /// <summary>
    /// The name an arrival is kept under: a picture as a .jpg (it is kept or re-encoded as one), a video under its own
    /// kind's extension, so <see cref="DarkroomSweep"/> finds either if its listing is lost.
    /// </summary>
    public static string FileName(DateTime arrived, string? mime) =>
        $"{arrived:yyyyMMdd_HHmmss_fff}_post.{(Plan(mime) == IntakeKind.KeepVideo ? VideoExtension(mime) : "jpg")}";

    /// <summary>A video's extension from its MIME type; .mp4 for a kind the darkroom doesn't name.</summary>
    public static string VideoExtension(string? mime) => (mime ?? string.Empty).ToLowerInvariant() switch
    {
        "video/3gpp" or "video/3gpp2" => "3gp",
        "video/webm" => "webm",
        "video/quicktime" => "mov",
        "video/x-matroska" => "mkv",
        _ => "mp4",
    };

    /// <summary>A video's MIME type from its extension, for the camera roll and the player.</summary>
    public static string VideoMime(string extension) => extension.ToLowerInvariant() switch
    {
        "3gp" => "video/3gpp",
        "webm" => "video/webm",
        "mov" => "video/quicktime",
        "mkv" => "video/x-matroska",
        _ => "video/mp4",
    };
}
