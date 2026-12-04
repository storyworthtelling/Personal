using Constitution.Infrastructure.Vault;
using Storyworthtelling.Voice.Health;

namespace Constitution.Tests.Vault;

/// <summary>
/// The reMarkable pairing is the household's, kept in the shared vault (D85), and Foreword is where it is made. Constitution's workers run without
/// the app being opened, and the vault was only read at launch, so a pairing made or mended in Foreword did not reach a delivery until the next
/// launch. A delivery now asks the vault first whenever the pairing here is missing or was refused.
/// </summary>
public class PairingRefreshTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 1, 7, 0, 0, TimeSpan.Zero);

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void NoPairingHereAsksTheVault(string? local) =>
        Assert.True(PairingRefresh.Needed(local, CredentialHealth.Unknown));

    [Fact]
    public void APairingTheTabletRefusedAsksTheVault() =>
        Assert.True(PairingRefresh.Needed("a-token", CredentialHealth.Failing("401 Unauthorized", Now)));

    [Fact]
    public void AWorkingOrUntriedPairingIsLeftAlone()
    {
        Assert.False(PairingRefresh.Needed("a-token", CredentialHealth.Ok(Now)));
        Assert.False(PairingRefresh.Needed("a-token", CredentialHealth.Unknown));
    }

    [Fact]
    public void EveryDeliveryDoorAsksBeforeItDelivers()
    {
        foreach (var door in new[]
        {
            "Constitution.Android/WorkoutWeek/WorkoutWeekServices.cs",
            "Constitution.Android/MealWeek/MealWeekServices.cs",
            "Constitution.Android/SaturdayDigest/DigestServices.cs",
        })
        {
            var text = File.ReadAllText(Path.Combine(ConstitutionSource.Root(), door));
            Assert.True(text.Contains("RemarkablePairing.RefreshAsync(", StringComparison.Ordinal), door + " delivers without refreshing the pairing from the vault first.");
        }
    }
}
