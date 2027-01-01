using Storyworthtelling.Updates;

namespace Storyworthtelling.Updates.Tests;

/// <summary>
/// Release 3 (Hardcover/HARDCOVER-PLAN.md §6.1): Flyleaf hands device ownership to Hardcover only once Hardcover can
/// hold it, on the first policy pass where every condition holds (owner's ruling: automatic).
/// </summary>
public class OwnershipTransferTests
{
    private static TransferFacts Ready() => new(
        FlyleafIsOwner: true,
        HardcoverRelease: OwnershipTransfer.FirstRelease,
        VaultKept: true,
        FileRead: true,
        AdminSessionOpen: false,
        LockedSessionOpen: false);

    [Fact]
    public void EverythingHoldsSoItTransfers()
    {
        Assert.Equal(TransferVerdict.Transfer, OwnershipTransfer.Decide(Ready()));
    }

    [Fact]
    public void AFlyleafThatIsNotTheOwnerHasNothingToHandOver()
    {
        Assert.Equal(TransferVerdict.NotOwner, OwnershipTransfer.Decide(Ready() with { FlyleafIsOwner = false }));
    }

    [Fact]
    public void NoHardcoverOrOneTooOldWaits()
    {
        // Release 2's Hardcover answers no release at all; it can't run the lockdown yet.
        Assert.Equal(TransferVerdict.NoHardcover, OwnershipTransfer.Decide(Ready() with { HardcoverRelease = null }));
        Assert.Equal(TransferVerdict.HardcoverTooOld, OwnershipTransfer.Decide(Ready() with { HardcoverRelease = 2 }));
        Assert.Equal(TransferVerdict.Transfer, OwnershipTransfer.Decide(Ready() with { HardcoverRelease = 4 }));
    }

    [Fact]
    public void HardcoverMustHoldThePassphraseAndHaveReadTheFile()
    {
        Assert.Equal(TransferVerdict.NoPassphrase, OwnershipTransfer.Decide(Ready() with { VaultKept = false }));
        Assert.Equal(TransferVerdict.FileUnread, OwnershipTransfer.Decide(Ready() with { FileRead = false }));
    }

    [Fact]
    public void NeverInTheMiddleOfASession()
    {
        Assert.Equal(TransferVerdict.AdminOpen, OwnershipTransfer.Decide(Ready() with { AdminSessionOpen = true }));
        Assert.Equal(TransferVerdict.LockedOpen, OwnershipTransfer.Decide(Ready() with { LockedSessionOpen = true }));
    }

    [Fact]
    public void EachRefusalIsOneLowerCaseWordForTheLog()
    {
        foreach (var verdict in Enum.GetValues<TransferVerdict>().Where(v => v != TransferVerdict.Transfer))
        {
            var line = OwnershipTransfer.Line(verdict);
            Assert.StartsWith("TRANSFER refused: ", line, StringComparison.Ordinal);
            var word = line["TRANSFER refused: ".Length..];
            Assert.Matches("^[a-z-]+$", word);
        }
        Assert.Equal("TRANSFER done", OwnershipTransfer.Line(TransferVerdict.Transfer));
    }

    [Fact]
    public void TheBundleHoldsOnlyTheVersionAndTheTime()
    {
        var bundle = OwnershipTransfer.Bundle(new DateTimeOffset(2027, 1, 8, 9, 0, 0, TimeSpan.Zero));
        Assert.Equal(["at", "v"], bundle.Keys.Order(StringComparer.Ordinal));
        Assert.Equal(HardcoverContract.Version, bundle["v"]);
    }
}
