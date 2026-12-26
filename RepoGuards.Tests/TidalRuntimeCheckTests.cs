using System.Diagnostics;
using System.IO.Compression;
using System.Text.RegularExpressions;

namespace RepoGuards.Tests;

/// <summary>
/// Score shipped TIDAL's player for months without the libraries it runs on. An .aar doesn't carry its dependencies or
/// say what they are, so the build, the signing and every test passed, and the player died on the phone at the first
/// missing class; each fix (Dagger, then Gson) only uncovered the next. <c>.github/scripts/check-tidal-runtime.py</c>
/// follows the player through the committed Jars and fails if the built APK lacks anything it calls. That APK exists
/// only where Score is built, so these tests hold that both builds run it, and that it can fail.
///
/// <para>Score streams from Apple Music now (Dec 2026) and TIDAL's player isn't in its APK. The check reads Score's own
/// <c>StreamFrom</c> line, so it comes back with TIDAL and nobody has to remember it.</para>
/// </summary>
public class TidalRuntimeCheckTests
{
    private const string Script = ".github/scripts/check-tidal-runtime.py";
    private const string Jars = "FocusPhone/Codex.Tidal.Binding/Jars";

    [Fact]
    public void AnApkWithoutThePlayersLibrariesFailsAndNamesThem()
    {
        var apk = Path.Combine(Directory.CreateTempSubdirectory("tidal-check-").FullName, "empty.apk");
        using (ZipFile.Open(apk, ZipArchiveMode.Create))
        {
        }

        var (exitCode, output) = Run(apk);

        Assert.Equal(1, exitCode);
        Assert.Contains("no class com/tidal/sdk/player/Player ", output, StringComparison.Ordinal);
        Assert.Contains("no class retrofit2/Retrofit ", output, StringComparison.Ordinal);
        Assert.Contains("no class androidx/media3/exoplayer/dash/DashMediaSource ", output, StringComparison.Ordinal);
    }

    [Fact]
    public void ThePublishingBuildChecksScoreBeforeItsApkLeaves()
    {
        var text = Workflow("build-flyleaf.yml");
        var check = text.IndexOf("python3 " + Script, StringComparison.Ordinal);

        Assert.True(check > text.IndexOf("dotnet publish", StringComparison.Ordinal), "The check has to run after the build.");
        Assert.True(check < text.IndexOf("actions/upload-artifact@", StringComparison.Ordinal), "The check has to run before the APK leaves.");
    }

    [Fact]
    public void APullRequestThatBuildsScoreChecksItToo()
    {
        var text = Workflow("pr-build-check.yml");

        Assert.True(text.IndexOf("python3 " + Script, StringComparison.Ordinal) > text.IndexOf("dotnet build", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("build-flyleaf.yml")]
    [InlineData("pr-build-check.yml")]
    public void TheCheckComesBackWithTidal(string workflow)
    {
        var project = File.ReadAllText(Path.Combine(GuardScan.RepoRoot(), "FocusPhone", "Score.Android", "Score.Android.csproj"));

        Assert.Contains("grep -q '>Tidal</StreamFrom>' FocusPhone/Score.Android/Score.Android.csproj", Workflow(workflow), StringComparison.Ordinal);
        Assert.Matches(@"<StreamFrom Condition=""'\$\(StreamFrom\)' == ''"">(AppleMusic|Tidal)</StreamFrom>", project);
    }

    // The tidal binding's Jars and the check itself decide what is in Score's APK, so a change to either builds it.
    [Theory]
    [InlineData("'FocusPhone/Codex.Tidal.Binding/**'")]
    [InlineData("'.github/scripts/check-tidal-runtime.py'")]
    public void AChangeToWhatIsPackagedBuildsScore(string path) =>
        Assert.Contains("- " + path, Workflow("build-flyleaf.yml"), StringComparison.Ordinal);

    // 1.6 dropped a constructor the player calls and 1.9 changed the DRM callback it implements, so a bump here breaks
    // TIDAL on the phone with a clean build. Raise it only with a TIDAL player compiled against the new one.
    [Fact]
    public void EveryMedia3PieceInScoreIsTheOneTidalWasBuiltFor()
    {
        var root = GuardScan.RepoRoot();
        var versions = new[]
        {
            Path.Combine(root, "FocusPhone", "Score.Android", "Score.Android.csproj"),
            Path.Combine(root, "FocusPhone", "Codex.Tidal.Binding", "Codex.Tidal.Binding.csproj"),
        }.SelectMany(path => Regex.Matches(File.ReadAllText(path), @"Include=""Xamarin\.AndroidX\.Media3[^""]*"" VersionOverride=""(?<v>[^""]+)"""))
        .Concat(Regex.Matches(
            File.ReadAllText(Path.Combine(root, "Directory.Packages.props")),
            @"Include=""Xamarin\.AndroidX\.Media3\.ExoPlayer\.(Dash|Hls)"" Version=""(?<v>[^""]+)"""))
        .Select(match => match.Groups["v"].Value)
        .ToList();

        Assert.Equal(5, versions.Count);
        Assert.All(versions, version => Assert.Equal("1.5.1.1", version));
        Assert.True(File.Exists(Path.Combine(root, Jars, "media3-datasource-okhttp-1.5.1.aar")));
    }

    private static string Workflow(string name) =>
        File.ReadAllText(Path.Combine(GuardScan.RepoRoot(), ".github", "workflows", name));

    private static (int ExitCode, string Output) Run(string apk)
    {
        var start = new ProcessStartInfo("python3") { RedirectStandardOutput = true, WorkingDirectory = GuardScan.RepoRoot() };
        start.ArgumentList.Add(Script);
        start.ArgumentList.Add(apk);
        start.ArgumentList.Add(Jars);
        using var process = Process.Start(start)!;
        var output = process.StandardOutput.ReadToEnd();
        process.WaitForExit();
        return (process.ExitCode, output);
    }
}
