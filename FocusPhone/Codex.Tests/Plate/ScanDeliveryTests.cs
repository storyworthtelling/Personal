using Codex.Domain.Plate;
using Codex.Domain.Policy;
using Xunit;

namespace Codex.Tests.Plate;

/// <summary>
/// Which way a finished scan leaves the phone. Post is handed the document as a share; Drive and the reMarkable are
/// uploads Plate makes itself and can confirm, and every scan also keeps a copy in Drive (Phase 2, release 1).
/// </summary>
public class ScanDeliveryTests
{
    [Fact]
    public void PostIsHandedTheDocumentAsAShare()
    {
        Assert.Equal(DeliveryRoute.ShareIntent, ScanDelivery.RouteFor(ScanDestination.Post));
    }

    [Fact]
    public void DriveIsAnUploadPlateMakesItselfNotAShareToTheDriveApp()
    {
        // A share to the Drive app could never say whether it arrived, and it couldn't carry the page text that makes
        // a scan searchable.
        Assert.Equal(DeliveryRoute.DriveUpload, ScanDelivery.RouteFor(ScanDestination.Drive));
        Assert.Null(ScanDelivery.TargetPackageFor(ScanDestination.Drive));
    }

    [Fact]
    public void TheRemarkableGoesThroughTheSharedLibraryToTheRoot()
    {
        Assert.Equal(DeliveryRoute.RemarkableRoot, ScanDelivery.RouteFor(ScanDestination.Remarkable));
    }

    [Fact]
    public void TheShareIsAimedAtPostRatherThanAChooser()
    {
        // A bare chooser on a locked phone lists whatever survived the lockdown, which is not the door the owner picked.
        Assert.Equal(PolicyContext.CommunicationPackage, ScanDelivery.TargetPackageFor(ScanDestination.Post));
        Assert.Null(ScanDelivery.TargetPackageFor(ScanDestination.Remarkable));
    }

    [Theory]
    [InlineData(ScanDestination.Drive, new[] { ScanLeg.Drive })]
    [InlineData(ScanDestination.Post, new[] { ScanLeg.Drive })]
    [InlineData(ScanDestination.Remarkable, new[] { ScanLeg.Remarkable, ScanLeg.Drive })]
    public void EveryScanAlsoGoesToDriveAndTheTabletGoesFirst(ScanDestination destination, ScanLeg[] legs)
    {
        Assert.Equal(legs, ScanDelivery.Legs(destination));
    }

    [Theory]
    [InlineData("Scan — 2026-12-13.pdf", "Scan — 2026-12-13")]
    [InlineData("Receipts.PDF", "Receipts")]
    [InlineData("Scan", "Scan")]
    public void TheTabletShowsTheTitleWithoutItsExtension(string fileName, string title)
    {
        // Every other document on the tablet is named without one.
        Assert.Equal(title, ScanDelivery.TabletTitle(fileName));
    }

    [Fact]
    public void EveryDoorHasARouteAndAtLeastOneLeg()
    {
        foreach (var destination in Enum.GetValues<ScanDestination>())
        {
            Assert.True(Enum.IsDefined(ScanDelivery.RouteFor(destination)));
            Assert.NotEmpty(ScanDelivery.Legs(destination));
        }
    }
}
