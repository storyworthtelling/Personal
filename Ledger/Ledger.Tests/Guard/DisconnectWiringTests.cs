using Index.Tests.Design;
using Xunit;

namespace Index.Tests.Guard;

/// <summary>
/// Source-level half of Guard R-G11 (the behavioural half is <c>AccountServiceDisconnectTests</c>): the
/// Android head cannot be loaded here, so the wiring that makes the behaviour reachable is read from the
/// files. Before the fix the head built its undo from the bank's Plaid credentials alone, and called
/// Plaid with whatever token the row held — blank for a hand-entered bank.
/// </summary>
public class DisconnectWiringTests
{
    [Fact]
    public void TheAccountsPageDisconnectsAndUndoesThroughTheSnapshot()
    {
        var main = Source("Ledger.Android/Pages/MainPage.xaml.cs");

        Assert.Contains("accounts.DisconnectInstitutionAsync(", main, StringComparison.Ordinal);
        Assert.Contains("accounts.UndoDisconnectAsync(", main, StringComparison.Ordinal);
        Assert.Contains("accounts.CommitDisconnectAsync(", main, StringComparison.Ordinal);
        Assert.DoesNotContain("RestoreInstitutionsAsync", main, StringComparison.Ordinal);
        Assert.DoesNotContain("RemoveInstitutionAsync", main, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("Ledger.Android/Pages/MainPage.xaml.cs")]
    [InlineData("Ledger.Android/Pages/SetupPage.xaml.cs")]
    public void NoPageCallsItemRemoveDirectly_SoABlankTokenCanNeverReachPlaid(string ledgerRelativePath)
    {
        var text = Source(ledgerRelativePath);

        Assert.DoesNotContain(".RemoveItemAsync(", text, StringComparison.Ordinal);
    }

    [Fact]
    public void SettingsReleasesThroughTheOutbox()
    {
        // Through AccountService, which asks the shared helper and keeps the token in the outbox when Plaid
        // cannot say yes (error-handling §9).
        Assert.Contains("accounts.ReleaseOrQueueAsync(", Source("Ledger.Android/Pages/SetupPage.xaml.cs"), StringComparison.Ordinal);
        Assert.Contains("PlaidItemRelease.ReleaseAsync(", Source("Ledger.Infrastructure/Services/AccountService.cs"), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("Ledger.Android/Pages/MainPage.xaml.cs")]
    [InlineData("Ledger.Android/Pages/SetupPage.xaml.cs")]
    public void EveryRemovalTellsTheVaultWhichBankWent(string ledgerRelativePath)
    {
        // The vault keeps a bank this phone doesn't hold unless it is told the owner removed it, so a removal that
        // says nothing would bring the bank back at the next launch.
        Assert.Contains("vaultSync.RemovedAsync(", Source(ledgerRelativePath), StringComparison.Ordinal);
    }

    private static string Source(string ledgerRelativePath)
    {
        var path = Path.Combine(DesignTestHelpers.LedgerRoot(), ledgerRelativePath);
        Assert.True(File.Exists(path), $"Expected file not found: {ledgerRelativePath}");
        return File.ReadAllText(path);
    }
}
