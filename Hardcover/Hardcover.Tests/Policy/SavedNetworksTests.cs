using Hardcover.Domain.Policy;
using Xunit;

namespace Hardcover.Tests.Policy;

public class SavedNetworksTests
{
    [Fact]
    public void ASavedNameInTheScanIsSeen()
    {
        Assert.Equal(SavedNetworkSight.Seen,
            SavedNetworks.Sight(new[] { "\"Home\"", "\"Cafe\"" }, new[] { "Neighbor", "Home" }));
    }

    [Fact]
    public void SavedNamesComeQuotedAndAreMatchedWithoutTheQuotes()
    {
        Assert.Equal("Home", SavedNetworks.Unquote("\"Home\""));
        Assert.Equal("Home", SavedNetworks.Unquote("Home"));
    }

    [Fact]
    public void NoSavedNameInAScanThatFoundNetworksIsNone()
    {
        Assert.Equal(SavedNetworkSight.None,
            SavedNetworks.Sight(new[] { "\"Home\"" }, new[] { "Neighbor", "Cafe" }));
    }

    [Fact]
    public void AnEmptyScanIsUnknownBecauseARefusedScanLooksTheSame()
    {
        Assert.Equal(SavedNetworkSight.Unknown, SavedNetworks.Sight(new[] { "\"Home\"" }, Array.Empty<string>()));
    }

    [Fact]
    public void NothingSavedMeansNoSavedNetworkCanBeInRangeAsLongAsTheScanWorks()
    {
        Assert.Equal(SavedNetworkSight.None, SavedNetworks.Sight(Array.Empty<string>(), new[] { "Neighbor" }));
    }

    [Fact]
    public void MatchingIgnoresCaseNoMoreThanTheRadioDoes()
    {
        // SSIDs are case-sensitive: a differently-cased name is a different network.
        Assert.Equal(SavedNetworkSight.None, SavedNetworks.Sight(new[] { "\"Home\"" }, new[] { "home" }));
    }

    [Fact]
    public void BlankNamesAreIgnored()
    {
        Assert.Equal(SavedNetworkSight.None, SavedNetworks.Sight(new[] { "\"\"", "" }, new[] { "", "Neighbor" }));
    }
}
