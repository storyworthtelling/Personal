using Codex.Domain.Policy;

namespace Codex.Domain.Plate;

/// <summary>How a finished scan leaves the phone through the door the owner picked.</summary>
public enum DeliveryRoute
{
    /// <summary>Handed to Post, which already knows how to receive a PDF.</summary>
    ShareIntent,

    /// <summary>Uploaded to the root of the paired reMarkable through the shared library.</summary>
    RemarkableRoot,

    /// <summary>Uploaded to Plate's Scans folder in Drive by Plate itself.</summary>
    DriveUpload,
}

/// <summary>The places Plate itself owes a scan, and keeps trying until it lands (<see cref="ScanErrands"/>).</summary>
public enum ScanLeg
{
    /// <summary>The root of the paired reMarkable.</summary>
    Remarkable,

    /// <summary>Plate's Scans folder in Drive, with the page text attached so a search finds it.</summary>
    Drive,
}

/// <summary>
/// Where a scan goes, written down in one place.
///
/// <para>Post is an app on the phone that already accepts a PDF, so Plate shares to it. Drive used to be a share too,
/// to the Drive app, which could never say whether the scan arrived and couldn't carry the words read off its pages;
/// Plate now uploads it, under its own Google account's <c>drive</c> scope. Every scan keeps a copy in Drive whichever
/// door it came through, searchable by its words (Phase 2, release 1). The reMarkable goes through
/// <c>Storyworthtelling.Paper.IPaperDelivery</c> to the account <b>root</b>, the upload Foreword has exercised all
/// along.</para>
/// </summary>
public static class ScanDelivery
{
    public static DeliveryRoute RouteFor(ScanDestination destination) => destination switch
    {
        ScanDestination.Drive => DeliveryRoute.DriveUpload,
        ScanDestination.Post => DeliveryRoute.ShareIntent,
        ScanDestination.Remarkable => DeliveryRoute.RemarkableRoot,
        _ => throw new ArgumentOutOfRangeException(nameof(destination), destination,
            "A scan destination with no delivery route would silently deliver nowhere."),
    };

    /// <summary>
    /// The app a share is aimed at, or null where Plate uploads itself. A bare chooser on a locked phone offers
    /// whatever survived the lockdown rather than the door the owner picked, so the package is named.
    /// </summary>
    public static string? TargetPackageFor(ScanDestination destination) => destination switch
    {
        ScanDestination.Post => PolicyContext.CommunicationPackage,
        _ => null,
    };

    /// <summary>What Plate owes a scan from this door, the place the owner is waiting on first.</summary>
    public static IReadOnlyList<ScanLeg> Legs(ScanDestination destination) => destination switch
    {
        ScanDestination.Remarkable => [ScanLeg.Remarkable, ScanLeg.Drive],
        _ => [ScanLeg.Drive],
    };

    /// <summary>The scan's name on the tablet: its file name without the extension, as every other document there.</summary>
    public static string TabletTitle(string fileName) =>
        fileName.EndsWith(".pdf", StringComparison.OrdinalIgnoreCase) ? fileName[..^4] : fileName;
}
