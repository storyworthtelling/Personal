using Hardcover.Domain.Apps;
using Hardcover.Domain.Policy;
using Xunit;

namespace Hardcover.Tests.Apps;

/// <summary>
/// The set of apps Pulp asks Flyleaf to keep out of its tray (D8, D92, D93): the codec the receiver
/// and the store share. The tray rule that honours it stays with Flyleaf's shelf. Invented package names throughout.
/// </summary>
public class HiddenAppsTests
{
    [Fact]
    public void AbsentPayloadIsEmpty()
    {
        Assert.True(HiddenAppsCodec.Decode(null).IsEmpty);
        Assert.True(HiddenAppsCodec.Decode("").IsEmpty);
        Assert.False(HiddenAppsCodec.TryDecode(null, out _));
    }

    [Theory]
    [InlineData("not json")]
    [InlineData("{\"a\":1}")]
    [InlineData("[1,2]")]
    [InlineData("[\"com.example.one\", 7]")]
    [InlineData("[\"com.example.one\"")]
    public void GarbledPayloadIsEmptyAndNotAccepted(string garbled)
    {
        Assert.True(HiddenAppsCodec.Decode(garbled).IsEmpty);
        Assert.False(HiddenAppsCodec.TryDecode(garbled, out _));
    }

    [Fact]
    public void AValidEmptyListIsAcceptedAndMeansUnhideEverything()
    {
        Assert.True(HiddenAppsCodec.TryDecode("[]", out var set));
        Assert.True(set.IsEmpty);
    }

    [Fact]
    public void RoundTripKeepsTheSetSortedAndDistinct()
    {
        var set = HiddenApps.Of(["com.example.zeta", "com.example.alpha", "com.example.alpha", " com.example.mid "]);
        var json = HiddenAppsCodec.Encode(set);

        Assert.True(HiddenAppsCodec.TryDecode(json, out var back));
        Assert.Equal(["com.example.alpha", "com.example.mid", "com.example.zeta"], back.Packages);
    }

    [Fact]
    public void TheOwnersOwnAppsAndNonPackagesCanNeverBeHidden()
    {
        var set = HiddenApps.Of(
        [
            PolicyContext.PulpPackage, PolicyContext.CommunicationPackage, PolicyContext.LauncherPackage,
            PolicyContext.IndexPackage, "", "  ", "no-dots", "com..bad", "com.example.good",
        ]);

        Assert.Equal(["com.example.good"], set.Packages);
    }

    [Fact]
    public void ContainsIsExactAndCaseSensitive()
    {
        var set = HiddenApps.Of(["com.example.stream"]);
        Assert.True(set.Contains("com.example.stream"));
        Assert.False(set.Contains("com.example.stream.kids"));
        Assert.False(set.Contains("COM.EXAMPLE.STREAM"));
    }
}
