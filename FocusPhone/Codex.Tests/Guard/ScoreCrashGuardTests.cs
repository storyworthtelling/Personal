using Xunit;

namespace Codex.Tests.Guard;

/// <summary>
/// Two Score crashes that only show on a phone: an offline podcast refresh faulting as an
/// unobserved task, and TIDAL's Player failing to construct for want of the Dagger runtime.
/// Neither can be exercised here, so these read the source as the other guards do.
/// </summary>
public class ScoreCrashGuardTests
{
    [Fact]
    public void PodcastAreaExistsBeforeItsResumeMethodIsBound()
    {
        var source = File.ReadAllText(Path.Combine(RepoRoot(), "FocusPhone", "Score.Android", "ScoreActivity.cs"));
        var creation = source.IndexOf("var podcasts = new PodcastsArea(", StringComparison.Ordinal);
        var binding = source.IndexOf("podcasts.ResumeQueue", StringComparison.Ordinal);

        Assert.True(creation >= 0, "The podcast area must be constructed before binding its resume method.");
        Assert.True(binding > creation, "The resume method must be bound after the podcast area is constructed.");
    }

    [Fact]
    public void FeedFetchFoldsAndroidDnsFailuresIntoAFailedHost()
    {
        var source = File.ReadAllText(Path.Combine(RepoRoot(), "FocusPhone", "Score.Android", "PodcastsArea.cs"));
        var start = source.IndexOf("FetchFeedAsync(RssFeedClient", StringComparison.Ordinal);

        Assert.True(start >= 0);
        var body = source[start..];
        Assert.Contains("System.Net.WebException", body);
        Assert.Contains("System.IO.IOException", body);
    }

    [Fact]
    public void ScorePackagesTheDaggerRuntimeThePlayerComponentCallsInto()
    {
        var csproj = File.ReadAllText(Path.Combine(
            RepoRoot(), "FocusPhone", "Score.Android", "Score.Android.csproj"));

        Assert.Contains("Xamarin.Google.Dagger", csproj);
    }

    // The player builds its JSON reader with com.google.gson.GsonBuilder, and the .aar carries none of it, so
    // without a package for Gson the Player constructor threw ClassNotFound, the player stayed null and Play did
    // nothing. The package has to be named in Score's own project (its version is central, held by OneBuildSettingTests).
    [Fact]
    public void ScorePackagesTheGsonRuntimeThePlayerBuildsItsJsonWith()
    {
        var csproj = File.ReadAllText(Path.Combine(
            RepoRoot(), "FocusPhone", "Score.Android", "Score.Android.csproj"));

        Assert.Contains("<PackageReference Include=\"GoogleGson\" />", csproj);
    }

    // Dagger in the binding project makes the generator emit MembersInjector classes that do not
    // compile (CS0535, the Flyleaf build on main). It belongs to the app that runs the player.
    [Fact]
    public void TidalBindingDoesNotPackageDaggerItself()
    {
        var csproj = File.ReadAllText(Path.Combine(
            RepoRoot(), "FocusPhone", "Codex.Tidal.Binding", "Codex.Tidal.Binding.csproj"));

        Assert.DoesNotContain("Xamarin.Google.Dagger", csproj);
    }

    private static string RepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !Directory.Exists(Path.Combine(dir.FullName, ".github")))
        {
            dir = dir.Parent;
        }

        return dir?.FullName ?? throw new DirectoryNotFoundException(".github not found above " + AppContext.BaseDirectory);
    }
}
