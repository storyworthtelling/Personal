using System.Text.RegularExpressions;
using Xunit;

namespace Codex.Tests.Guard;

/// <summary>
/// Score streams from Apple Music, or YouTube Music by a switch in Settings (the owner's rulings, Dec 2026), with TIDAL's
/// path kept whole and out of the build. These
/// hold the seam that makes one line enough to change service, and the rules Apple's side has to keep.
/// </summary>
public class StreamingServiceTests
{
    private const string Head = "FocusPhone/Score.Android";

    // A name typed anywhere else would still say TIDAL, or Apple, after the switch.
    [Fact]
    public void OnlyAServicesOwnFilesNameIt()
    {
        var naming = LogLoopSource.Sources(Head)
            .Where(source => !source.Path.Contains("/Tidal/") && !Path.GetFileName(source.Path).StartsWith("AppleMusic", StringComparison.Ordinal)
                && !Path.GetFileName(source.Path).StartsWith("YouTubeMusic", StringComparison.Ordinal))
            .Where(source => !source.Path.EndsWith("/StreamingService.cs", StringComparison.Ordinal))
            .Where(source => Regex.IsMatch(Code(source.Text), @"Tidal|TIDAL|tidal:|AppleMusic|Apple Music|apple:|YouTubeMusic|ytm:"))
            .Select(source => source.Path)
            .ToList();

        Assert.Empty(naming);
    }

    [Fact]
    public void TheTidalPathIsKeptAndLeftOut()
    {
        var project = LogLoopSource.File(Head + "/Score.Android.csproj");

        Assert.Contains("<Compile Remove=\"Tidal\\**\" />", project);
        foreach (var kept in new[] { "TidalStreaming", "TidalPlaybackBridge", "TidalPairingActivity", "TidalPlayerFactory" })
        {
            Assert.NotEmpty(LogLoopSource.File($"{Head}/Tidal/{kept}.cs"));
        }
    }

    // Apple's license: load MusicKit from Apple, never copy or serve it.
    [Fact]
    public void ApplesScriptIsLoadedFromAppleAndNeverKept()
    {
        var assets = Path.Combine(LogLoopSource.RepoRoot(), "FocusPhone", "Score.Android", "Assets");

        Assert.Contains("src=\"https://js-cdn.music.apple.com/musickit/v3/musickit.js\"", File.ReadAllText(Path.Combine(assets, "apple-music.html")));
        Assert.Empty(Directory.EnumerateFiles(assets, "*.js", SearchOption.AllDirectories));
    }

    // All music plays at 1x (the owner's ruling); speed is a podcast's alone.
    [Fact]
    public void ApplesPlayerIsNeverAskedForAnotherSpeed()
    {
        var text = LogLoopSource.File(Head + "/AppleMusicEngine.cs") + LogLoopSource.File(Head + "/Assets/apple-music.html")
            + LogLoopSource.File("FocusPhone/Codex.Domain/Music/AppleMusicWire.cs");

        Assert.DoesNotContain("playbackRate", text);
    }

    // Android's "display over other apps" is there so Score can open YouTube Music and come back. It draws over nothing.
    [Fact]
    public void ScoreDrawsNothingOverOtherApps() =>
        Assert.DoesNotContain(LogLoopSource.Sources(Head), source => source.Text.Contains("ApplicationOverlay", StringComparison.Ordinal));

    // Notification access is for the media controls alone.
    [Fact]
    public void ScoreReadsNoNotification() =>
        Assert.DoesNotContain("override", LogLoopSource.File(Head + "/ScoreSessionAccess.cs"));

    // The page is a web page running somebody else's script. It gets one port and no way into the app.
    [Fact]
    public void ThePageHasNoInterfaceIntoTheApp()
    {
        var sources = LogLoopSource.Sources(Head).Select(source => source.Text).ToList();

        Assert.DoesNotContain(sources, text => text.Contains("AddJavascriptInterface", StringComparison.Ordinal));
    }

    // The key signs tokens for the owner's developer team, so it is in the vault and nowhere on the phone.
    [Fact]
    public void ThePhoneNeverKeepsTheKeyItself()
    {
        var source = LogLoopSource.File(Head + "/AppleMusicAccount.cs");
        var store = source[..source.IndexOf("public sealed class AppleMusicAccess", StringComparison.Ordinal)];

        Assert.DoesNotContain("PrivateKey", store);
        Assert.DoesNotContain("GetSharedPreferences", source[store.Length..]);
    }

    private static string Code(string text) =>
        Regex.Replace(Regex.Replace(text, @"#if TIDAL.*?#endif", string.Empty, RegexOptions.Singleline), @"//.*", string.Empty);
}
