using Codex.Domain.Policy;

namespace Codex.Domain.Plate;

/// <summary>What the darkroom does with a picture sent to it.</summary>
public enum IntakeKind
{
    /// <summary>A JPEG: kept byte for byte.</summary>
    Keep,

    /// <summary>Another picture: decoded and kept as a JPEG, which is what the darkroom and its editor read.</summary>
    Reencode,

    /// <summary>Not a picture: refused.</summary>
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

    public const int Version = 1;

    public static bool Reads(int version) => version <= Version;

    public static IntakeKind Plan(string? mime) => (mime ?? string.Empty).ToLowerInvariant() switch
    {
        "image/jpeg" or "image/jpg" => IntakeKind.Keep,
        var other when other.StartsWith("image/", StringComparison.Ordinal) => IntakeKind.Reencode,
        _ => IntakeKind.Refuse,
    };

    /// <summary>A .jpg name dated like a capture's, so <see cref="DarkroomSweep"/> finds it if its listing is lost.</summary>
    public static string FileName(DateTime arrived) => $"{arrived:yyyyMMdd_HHmmss_fff}_post.jpg";
}
