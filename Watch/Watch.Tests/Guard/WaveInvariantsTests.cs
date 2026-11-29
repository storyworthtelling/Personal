using System.Text.RegularExpressions;
using Watch.Domain;

namespace Watch.Tests.Guard;

/// <summary>
/// Plan §4 for Wave (P14 release C, chunk C1): its Data Layer paths, Score's half (the capabilities, the listener's registered
/// name) and Wave's first piece on the watch, the sign-in check (A83). As in <see cref="WatchInvariantsTests"/>, the values
/// are typed out as literals: the guard exists to notice one moving.
/// </summary>
public class WaveInvariantsTests
{
    private static readonly string[] ExpectedWavePaths =
        ["/wave/queue", "/wave/position", "/wave/remote", "/wave/signals", "/wave/settings", "/wave/library", "/wave/art"];

    private static string Wave(params string[] parts) => Path.Combine([WatchFiles.RepoRoot(), "Watch", "Wave.Wear", .. parts]);

    private static string Text(string path)
    {
        Assert.True(File.Exists(path), $"{Path.GetRelativePath(WatchFiles.RepoRoot(), path)} isn’t there.");
        return File.ReadAllText(path);
    }

    private static string Code(string path) => Regex.Replace(Text(path), @"///.*|//.*", string.Empty);

    private static IEnumerable<string> WaveSources() =>
        Directory.Exists(Wave())
            ? Directory.EnumerateFiles(Wave(), "*.cs", SearchOption.AllDirectories).Where(path => !WatchFiles.IsBuildOutput(path))
            : [];

    private static string WaveCode()
    {
        var sources = WaveSources().ToList();
        Assert.True(sources.Count > 0, "Watch/Wave.Wear has no sources.");
        return string.Join("\n", sources.Select(Code));
    }

    // ---- the paths (plan §2.5) ----

    [Fact]
    public void WavePathsAreFrozen()
    {
        // Score's listener and Wave will each hear only the paths they name (P14 C1).
        Assert.Equal("/wave/queue", WatchIdentity.WaveQueuePath);
        Assert.Equal("/wave/position", WatchIdentity.WavePositionPath);
        Assert.Equal("/wave/remote", WatchIdentity.WaveRemotePath);
        Assert.Equal("/wave/signals", WatchIdentity.WaveSignalsPath);
        Assert.Equal("/wave/settings", WatchIdentity.WaveSettingsPath);
        Assert.Equal("/wave/library", WatchIdentity.WaveLibraryPath);
        Assert.Equal("/wave/art", WatchIdentity.WaveArtPath);
        Assert.Equal(ExpectedWavePaths, WatchIdentity.WavePaths);
    }

    [Fact]
    public void EveryWavePathIsItsOwn()
    {
        Assert.Equal(WatchIdentity.WavePaths.Count, WatchIdentity.WavePaths.Distinct(StringComparer.Ordinal).Count());
        Assert.All(WatchIdentity.WavePaths, path => Assert.StartsWith("/wave/", path, StringComparison.Ordinal));
        string[] others = [.. WatchIdentity.DashPaths, WatchIdentity.GoogleKeysPath, WatchIdentity.UpdateApkPath, WatchIdentity.UpdateInstalledPath];
        Assert.DoesNotContain(WatchIdentity.WavePaths, path => others.Contains(path));
    }

    [Fact]
    public void TheSourcePathIsFrozenAndApart()
    {
        // P14 C2: the one path where an owned track or an episode is to be fetched from crosses, apart from the screens'.
        Assert.Equal("/wave/source", WatchIdentity.WaveSourcePath);
        Assert.DoesNotContain(WatchIdentity.WaveSourcePath, WatchIdentity.WavePaths);
        string[] others = [.. WatchIdentity.DashPaths, WatchIdentity.GoogleKeysPath, WatchIdentity.UpdateApkPath, WatchIdentity.UpdateInstalledPath];
        Assert.DoesNotContain(WatchIdentity.WaveSourcePath, others);
    }

    [Fact]
    public void ScoresHalfIsFrozen()
    {
        // Play services delivers to Score's listener by its registered name, and each end finds the other by its capability.
        Assert.Equal("com.storyworthtelling.focusphone.audio.WaveListener", WatchIdentity.WaveListenerName);
        Assert.StartsWith(WatchIdentity.WavePackage + ".", WatchIdentity.WaveListenerName, StringComparison.Ordinal);
        Assert.Equal("score-player", WatchIdentity.ScoreCapability);
        Assert.Equal("wave-wrist", WatchIdentity.WaveCapability);
        string[] capabilities = [WatchIdentity.InstallerCapability, WatchIdentity.PostCapability, WatchIdentity.DashCapability, WatchIdentity.ScoreCapability, WatchIdentity.WaveCapability];
        Assert.Equal(capabilities.Length, capabilities.Distinct(StringComparer.Ordinal).Count());
    }

    [Fact]
    public void TheSignInChecksNameIsFrozen()
    {
        Assert.Equal("com.storyworthtelling.focusphone.audio.wave.SignInCheckActivity", WatchIdentity.WaveSignInCheckName);
        Assert.StartsWith(WatchIdentity.WavePackage + ".wave.", WatchIdentity.WaveSignInCheckName, StringComparison.Ordinal);
    }

    // ---- Wave on the watch (C1: the sign-in check alone) ----

    [Fact]
    public void WaveIsScoresPackage()
    {
        // PC1: the Data Layer delivers only between apps of one package and one signature; and Score's OAuth client, keyed by
        // the same package and signature, is the one the watch's own account answers (A83).
        Assert.Contains($"<ApplicationId>{WatchIdentity.WavePackage}</ApplicationId>", Text(Wave("Wave.Wear.csproj")), StringComparison.Ordinal);
        Assert.Matches($"<manifest\\b[^>]*\\spackage=\"{Regex.Escape(WatchIdentity.WavePackage)}\"", Text(Wave("Properties", "AndroidManifest.xml")));
    }

    [Fact]
    public void WaveIsAWatchApp()
    {
        var manifest = Text(Wave("Properties", "AndroidManifest.xml"));

        Assert.Contains("<uses-feature android:name=\"android.hardware.type.watch\" />", manifest, StringComparison.Ordinal);
        // Standalone: its own music plays with the phone off (A15, A83).
        Assert.Contains("android:name=\"com.google.android.wearable.standalone\" android:value=\"true\"", manifest, StringComparison.Ordinal);
    }

    [Fact]
    public void WaveAsksForNoPermissionYet()
    {
        // The sign-in check reads only the accounts the watch lets Wave see; it asks for nothing else.
        Assert.DoesNotContain("<uses-permission", Regex.Replace(Text(Wave("Properties", "AndroidManifest.xml")), "<!--.*?-->", string.Empty, RegexOptions.Singleline),
            StringComparison.Ordinal);
    }

    [Fact]
    public void TheSignInCheckIsRegisteredByItsName()
    {
        var code = WaveCode();

        Assert.Contains("Activity(Name = WatchIdentity.WaveSignInCheckName", code, StringComparison.Ordinal);
        // adb starts it from outside the app, so it is exported; it has no filter, so nothing else finds it.
        Assert.Matches(@"Activity\(Name = WatchIdentity\.WaveSignInCheckName,[^)]*Exported = true", code);
    }

    [Fact]
    public void TheSignInCheckHasNoLauncherEntry()
    {
        var code = WaveCode();

        Assert.DoesNotContain("MainLauncher", code, StringComparison.Ordinal);
        Assert.DoesNotContain("CategoryLauncher", code, StringComparison.Ordinal);
        Assert.DoesNotContain("IntentFilter", code, StringComparison.Ordinal);
        Assert.DoesNotContain("android.intent.category.LAUNCHER", Text(Wave("Properties", "AndroidManifest.xml")), StringComparison.Ordinal);
    }

    [Fact]
    public void TheWristWritesNoTokenDown()
    {
        // A token is held in memory only (§2.4, A83): Wave writes nothing to a preference, a file or a database.
        var code = WaveCode();

        foreach (var writer in new[] { "GetSharedPreferences", "OpenFileOutput", "FileOutputStream", "File.Write", "StreamWriter", "SQLite", "PutString" })
        {
            Assert.DoesNotContain(writer, code, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void TheWristAsksForAReadOnlyDriveTokenOnly()
    {
        // Read whole: a scope's "//" is not a comment.
        var code = string.Join("\n", WaveSources().Select(File.ReadAllText));
        Assert.NotEmpty(code);

        Assert.Contains("\"oauth2:https://www.googleapis.com/auth/drive.readonly\"", code, StringComparison.Ordinal);
        var scopes = Regex.Matches(code, @"https://www\.googleapis\.com/auth/[\w.]+").Select(match => match.Value).Distinct().ToList();
        Assert.Equal(["https://www.googleapis.com/auth/drive.readonly"], scopes);
    }

    [Fact]
    public void TheWristNeverWritesATokenOrAnAccountToTheLog()
    {
        var code = WaveCode();

        Assert.DoesNotContain("BearerHeader(", code, StringComparison.Ordinal);
        Assert.DoesNotContain(".Name)", code, StringComparison.Ordinal);
        Assert.Contains("AccessToken.From(", code, StringComparison.Ordinal);
    }

    [Fact]
    public void TheCheckWaitsOffTheMainThread()
    {
        // AccountManager's GetResult and GoogleAuthUtil's GetToken block; each runs on the pool, bounded.
        var code = WaveCode();

        Assert.Contains("Task.Run(", code, StringComparison.Ordinal);
        Assert.Matches(@"GetResult\(\w+, Java\.Util\.Concurrent\.TimeUnit\.Milliseconds\)", code);
        Assert.Contains("WaitAsync(", code, StringComparison.Ordinal);
    }

    [Fact]
    public void TheIdsAreNotCopiedIntoWave()
    {
        var copied = WaveSources()
            .Where(path => Regex.IsMatch(File.ReadAllText(path), @"""(com\.storyworthtelling\.[\w.]+|/(wave|keys|dash|update)/[\w/-]*)"""))
            .Select(path => Path.GetRelativePath(WatchFiles.RepoRoot(), path))
            .ToList();

        Assert.True(copied.Count == 0, "Use WatchIdentity rather than a copy:\n" + string.Join("\n", copied));
    }

    [Fact]
    public void WaveCarriesPlexMono()
    {
        var project = Text(Wave("Wave.Wear.csproj"));
        foreach (var weight in new[] { "Regular", "Medium", "SemiBold" })
        {
            Assert.Matches($@"<AndroidAsset\s+Include=""\.\.\\Fonts\\IBMPlexMono-{weight}\.ttf""\s+Link=""Assets\\fonts\\IBMPlexMono-{weight}\.ttf""\s*/>", project);
        }
    }

    [Fact]
    public void TheWatchWorkflowBuildsWave()
    {
        var workflow = Text(Path.Combine(WatchFiles.RepoRoot(), ".github", "workflows", "build-watch.yml"));

        Assert.Matches($@"(?m)^\s+Watch/Wave\.Wear/Wave\.Wear\.csproj {Regex.Escape(WatchIdentity.WavePackage)}\s*$", workflow);
    }
}
