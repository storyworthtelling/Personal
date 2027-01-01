using System.Text.RegularExpressions;
using Codex.Domain.Car;
using Codex.Domain.Policy;
using Xunit;

namespace Codex.Tests.Guard;

/// <summary>
/// Score's half of the car (Android Auto). A car finds the app by three declarations, and a missing one shows nothing and
/// says nothing, so each is held here. Read by content, so it runs with no Android workload.
/// </summary>
public class CarGuardTests
{
    private const string Score = "FocusPhone/Score.Android";

    private static string Code(string relative) =>
        Regex.Replace(LogLoopSource.File($"{Score}/{relative}"), @"///.*|//.*", string.Empty);

    [Fact]
    public void TheCarFindsScoreByItsServiceAndItsDeclaration()
    {
        var service = Code("Car/CarService.cs");
        Assert.Contains("PolicyContext.AudioPackage + \".CarService\"", service, StringComparison.Ordinal);
        Assert.Contains("Exported = true", service, StringComparison.Ordinal);
        Assert.Contains("[IntentFilter([\"android.media.browse.MediaBrowserService\"])]", service, StringComparison.Ordinal);

        Assert.Contains("\"com.google.android.gms.car.application\", Resource = \"@xml/automotive_app_desc\"", LogLoopSource.File($"{Score}/AudioApplication.cs"), StringComparison.Ordinal);
        Assert.Contains("<uses name=\"media\" />", LogLoopSource.File($"{Score}/Resources/xml/automotive_app_desc.xml"), StringComparison.Ordinal);
        Assert.Contains("MediaStore.IntentActionMediaPlayFromSearch", Code("Car/PlayFromSearchActivity.cs"), StringComparison.Ordinal);
    }

    // Two services answering it would put Score in the car twice, and PlaybackService can't list a page.
    [Fact]
    public void OnlyOneServiceAnswersTheCar() => Assert.Single(
        LogLoopSource.Sources(Score), source => source.Text.Contains("IntentFilter([\"android.media.browse", StringComparison.Ordinal));

    [Fact]
    public void AStrangerIsTurnedAwayBeforeAnythingIsRead() =>
        Assert.Matches(@"OnGetRoot\([^)]*\)\s*\{\s*if \(!CarGuests\.Welcome\(clientPackageName, PackageName!\)\)\s*\{\s*return null;", Code("Car/CarService.cs"));

    [Fact]
    public void ThePicturesAreOpenOnlyToTheGuests()
    {
        var provider = Code("Car/CarArtProvider.cs");
        Assert.Contains("Exported = false", provider, StringComparison.Ordinal);
        Assert.Contains("GrantUriPermissions = true", provider, StringComparison.Ordinal);
        Assert.Contains("foreach (var guest in CarGuests.Everyone)", provider, StringComparison.Ordinal);
        Assert.Equal(CarGuests.Everyone.Count, CarGuests.Everyone.Count(guest => CarGuests.Welcome(guest, PolicyContext.AudioPackage)));
    }

    // A log line is CarLog's words, or a failure's shape; never a title, a name or an exception's message.
    [Fact]
    public void NothingPlayedIsWrittenDown()
    {
        var calls = LogLoopSource.Sources($"{Score}/Car")
            .SelectMany(source => Regex.Matches(source.Text, @"HeadLog\.(\w+)\(([^;]*);").Select(match => (Kind: match.Groups[1].Value, Words: match.Groups[2].Value)))
            .ToList();

        Assert.NotEmpty(calls);
        Assert.All(calls, call => Assert.True(
            call.Kind == "Quiet" ? !call.Words.Contains('$') : call.Words.Contains("CarLog.", StringComparison.Ordinal), call.Words));
    }
}
