using Codex.Domain.Apps;
using Xunit;

namespace Codex.Tests.Apps;

public class HomeFeatureSetTests
{
    [Fact]
    public void Default_IsTheSixApprovedHomeApps_InOrder()
    {
        Assert.Equal(HomeFeatureSet.Slots, HomeFeatureSet.Default.Packages.Count);
        Assert.Equal(
            new[]
            {
                HomeFeatureSet.CommunicationPackage,
                HomeFeatureSet.CameraPackage,
                HomeFeatureSet.AudioPackage,
                HomeFeatureSet.DrivePackage,
                HomeFeatureSet.BindingPackage,
                HomeFeatureSet.MapsPackage,
            },
            HomeFeatureSet.Default.Packages);
    }

    [Fact]
    public void Replace_SwapsInPlace_KeepingSlotPositionAndCount()
    {
        var featured = HomeFeatureSet.Default.Replace(HomeFeatureSet.MapsPackage, "com.some.promoted");

        Assert.Equal(HomeFeatureSet.Slots, featured.Packages.Count);
        // Maps was the sixth slot; the promoted app takes exactly that slot.
        Assert.Equal("com.some.promoted", featured.Packages[5]);
        Assert.False(featured.Contains(HomeFeatureSet.MapsPackage));
        Assert.True(featured.Contains("com.some.promoted"));
    }

    [Fact]
    public void Replace_OnAnAppNotFeatured_Throws()
    {
        Assert.Throws<ArgumentException>(() =>
            HomeFeatureSet.Default.Replace("com.not.featured", "com.some.promoted"));
    }

    [Fact]
    public void Replace_WithAnAlreadyFeaturedApp_IsANoOp_NoDuplicateSlot()
    {
        // Featuring Audio (already on the shelf) over Maps would duplicate it — refuse silently.
        var featured = HomeFeatureSet.Default.Replace(HomeFeatureSet.MapsPackage, HomeFeatureSet.AudioPackage);

        Assert.Equal(HomeFeatureSet.Default.Packages, featured.Packages);
    }

    [Fact]
    public void AHiddenAppIsNotSwappedOntoTheHomeShelf()
    {
        var set = HomeFeatureSet.Default;
        var hidden = HiddenApps.Of(["com.example.streamer"]);

        Assert.Same(set, set.Replace(HomeFeatureSet.MapsPackage, "com.example.streamer", hidden));
    }

    [Fact]
    public void AnAppThatIsNotHiddenStillSwapsWhenHiddenAppsAreGiven()
    {
        var swapped = HomeFeatureSet.Default.Replace(
            HomeFeatureSet.MapsPackage, "com.example.other", HiddenApps.Of(["com.example.streamer"]));

        Assert.Contains("com.example.other", swapped.Packages);
    }

    private static readonly HomeFeatureSet BeforeBinding = new(
    [
        HomeFeatureSet.CommunicationPackage, HomeFeatureSet.CameraPackage, HomeFeatureSet.AudioPackage,
        HomeFeatureSet.DrivePackage, HomeFeatureSet.GoogleHomePackage, HomeFeatureSet.MapsPackage,
    ]);

    [Fact]
    public void BindingTakesGoogleHomesPlaceOnceItIsOnThePhone()
    {
        var (home, seated) = BeforeBinding.SeatBinding(installed: true, seated: false);

        Assert.Equal(HomeFeatureSet.Default.Packages, home.Packages);
        Assert.True(seated);
    }

    [Fact]
    public void GoogleHomeKeepsItsPlaceUntilBindingIsOnThePhone()
    {
        Assert.Equal(BeforeBinding.Packages, BeforeBinding.SeatBinding(installed: false, seated: false).Home.Packages);
        var (home, seated) = HomeFeatureSet.Default.SeatBinding(installed: false, seated: false);
        Assert.Equal(BeforeBinding.Packages, home.Packages);
        Assert.False(seated);
    }

    [Fact]
    public void AnOwnerWhoPutGoogleHomeBackKeepsIt() =>
        Assert.Same(BeforeBinding, BeforeBinding.SeatBinding(installed: true, seated: true).Home);
}
