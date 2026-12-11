using System.Text.RegularExpressions;
using System.Xml.Linq;
using Watch.Domain;

namespace Watch.Tests.Guard;

/// <summary>
/// Plan §4 for Beat (P14 release D, chunk D1): its Data Layer paths, and the Health Services binding pinned at the exact
/// alpha the owner accepted (A64, W-7.1.1, risk R4: a binding drift fails here, not on a wrist). As in
/// <see cref="WatchInvariantsTests"/>, the values are typed out as literals: the guard exists to notice one moving.
/// </summary>
public class BeatInvariantsTests
{
    // The one version of androidx.health:health-services-client's binding that Beat builds against (A64). Microsoft's binding
    // has published only this alpha; moving it is a decision, made here and in Directory.Packages.props together.
    private const string HealthServicesPackage = "Xamarin.AndroidX.Health.ServicesClient";

    private const string HealthServicesVersion = "1.1.0-alpha03";

    [Fact]
    public void BeatPathsAreFrozen()
    {
        // Constitution's listener and Beat will each hear only the paths they name (P14 D1).
        Assert.Equal("/beat/today", WatchIdentity.BeatTodayPath);
        Assert.Equal("/beat/session", WatchIdentity.BeatSessionPath);

        // Release E fix round: the dinner hour has its own ask and answer, so today stays release D's shape.
        Assert.Equal("/beat/dinner", WatchIdentity.BeatDinnerPath);
        Assert.Equal(["/beat/today", "/beat/session", "/beat/dinner"], WatchIdentity.BeatPaths);
    }

    [Fact]
    public void EveryBeatPathIsItsOwn()
    {
        Assert.Equal(WatchIdentity.BeatPaths.Count, WatchIdentity.BeatPaths.Distinct(StringComparer.Ordinal).Count());
        Assert.All(WatchIdentity.BeatPaths, path => Assert.StartsWith("/beat/", path, StringComparison.Ordinal));
        string[] others =
        [
            .. WatchIdentity.DashPaths, .. WatchIdentity.WavePaths, WatchIdentity.WaveSourcePath, WatchIdentity.WaveLogPath,
            WatchIdentity.GoogleKeysPath, WatchIdentity.UpdateApkPath, WatchIdentity.UpdateInstalledPath,
        ];
        Assert.DoesNotContain(WatchIdentity.BeatPaths, path => others.Contains(path));
    }

    [Fact]
    public void ConstitutionsHalfIsFrozen()
    {
        // P14 D2: Play services delivers to Constitution's listener by its registered name, and Beat finds the phone by the
        // capability Constitution advertises.
        Assert.Equal("com.storyworthtelling.constitution.BeatListener", WatchIdentity.BeatListenerName);
        Assert.StartsWith(WatchIdentity.BeatPackage + ".", WatchIdentity.BeatListenerName, StringComparison.Ordinal);
        Assert.Equal("constitution-beat", WatchIdentity.ConstitutionCapability);
        string[] capabilities =
        [
            WatchIdentity.InstallerCapability, WatchIdentity.PostCapability, WatchIdentity.DashCapability, WatchIdentity.ScoreCapability,
            WatchIdentity.WaveCapability, WatchIdentity.ConstitutionCapability,
        ];
        Assert.Equal(capabilities.Length, capabilities.Distinct(StringComparer.Ordinal).Count());
    }

    [Fact]
    public void TheHealthServicesBindingIsPinned()
    {
        var props = XDocument.Load(Path.Combine(WatchFiles.RepoRoot(), "Directory.Packages.props"));
        var pins = props.Descendants("PackageVersion").Where(item => (string?)item.Attribute("Include") == HealthServicesPackage).ToList();

        var pin = Assert.Single(pins);
        Assert.Equal(HealthServicesVersion, (string?)pin.Attribute("Version"));
    }

    [Fact]
    public void NoProjectNamesItsOwnHealthServicesVersion()
    {
        // The pin is the one version: a watch project that asks for the binding names it and nothing else, so it cannot drift
        // (RepoGuards' OneBuildSettingTests holds every other project to the same rule for every package).
        var projects = Directory.EnumerateFiles(Path.Combine(WatchFiles.RepoRoot(), "Watch"), "*.csproj", SearchOption.AllDirectories)
            .Where(path => !WatchFiles.IsBuildOutput(path));

        var drifting = projects
            .SelectMany(path => Regex.Matches(File.ReadAllText(path), @"<PackageReference\b[^>]*Include=""" + Regex.Escape(HealthServicesPackage) + @"""[^>]*>")
                .Where(reference => reference.Value.Contains("Version", StringComparison.Ordinal))
                .Select(match => Path.GetRelativePath(WatchFiles.RepoRoot(), path)))
            .ToList();

        Assert.True(drifting.Count == 0, "Only Directory.Packages.props says the Health Services binding's version:\n" + string.Join("\n", drifting));
    }
}
