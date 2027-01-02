using System.Diagnostics;
using System.Text.Json;

namespace RepoGuards.Tests;

/// <summary>
/// A pull request used to check tests and nothing else: a head was compiled only on main, so a missing <c>using</c> in
/// Flyleaf passed every PR check and failed after the merge. <c>pr-build-check.yml</c> compiles each head a pull request
/// reaches, and <c>.github/scripts/pr-heads.py</c> decides which. It reads each head workflow's own <c>paths:</c> filter, so
/// there is no second list to drift, and adds the root files that sit in no filter (the package versions, the SDK pin)
/// which reach every head.
/// </summary>
public class PullRequestBuildCheckTests
{
    private const string Script = ".github/scripts/pr-heads.py";
    private const string Workflow = ".github/workflows/pr-build-check.yml";

    [Fact]
    public void ADomainChangeInOneAppCompilesThatAppAlone()
    {
        Assert.Equal(["pulp"], Heads("Pulp/Pulp.Domain/Anything.cs"));
    }

    [Fact]
    public void ASharedFocusPhoneChangeCompilesEveryHeadBuiltFromIt()
    {
        var heads = Heads("FocusPhone/Codex.Domain/Apps/Anything.cs");

        Assert.Equal(["binding", "constitution", "flyleaf", "hardcover", "plate", "post", "pulp"], heads.Order().ToArray());
    }

    [Theory]
    [InlineData("Directory.Packages.props")]
    [InlineData("global.json")]
    [InlineData(".github/actions/dotnet/action.yml")]
    [InlineData(".github/workflows/pr-build-check.yml")]
    public void AChangeToWhatEveryBuildSharesCompilesEveryHead(string changed)
    {
        // Directory.Packages.props sits in no workflow's path filter, and a transitive pin once shipped four apps that died
        // on open without a build failing anywhere.
        Assert.Equal(15, AllProjects(changed).Count);
    }

    [Fact]
    public void ADocumentChangeCompilesNothing()
    {
        Assert.Empty(Heads("CLAUDE.md", "docs/index.html"));
    }

    [Fact]
    public void EveryAndroidHeadInTheRepositoryIsCompiledWhenEverythingChanges()
    {
        var root = GuardScan.RepoRoot();
        var heads = Directory.EnumerateFiles(root, "*.csproj", SearchOption.AllDirectories)
            .Where(path => !path.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.Ordinal))
            .Where(path => File.ReadAllText(path).Contains("<OutputType>Exe</OutputType>", StringComparison.Ordinal)
                && File.ReadAllText(path).Contains("net10.0-android", StringComparison.Ordinal))
            .Select(path => Path.GetRelativePath(root, path).Replace('\\', '/'))
            .Order(StringComparer.Ordinal)
            .ToList();

        var compiled = AllProjects("Directory.Packages.props").Order(StringComparer.Ordinal).ToList();

        Assert.Equal(heads, compiled);
    }

    [Fact]
    public void TheWorkflowRunsOnPullRequestsCompilesWithoutSecretsAndAnswersWithOneName()
    {
        var text = File.ReadAllText(Path.Combine(GuardScan.RepoRoot(), Workflow));

        Assert.Contains("pull_request:", text, StringComparison.Ordinal);
        Assert.Contains("dotnet build", text, StringComparison.Ordinal);
        Assert.Contains("python3 .github/scripts/pr-heads.py", text, StringComparison.Ordinal);
        Assert.Contains("python3 .github/scripts/check-dependency-graph.py", text, StringComparison.Ordinal);
        Assert.DoesNotContain("secrets.", text, StringComparison.Ordinal);
        Assert.DoesNotContain("publish-rolling-release", text, StringComparison.Ordinal);

        // One job a branch rule can require whichever heads a pull request reaches, and one that fails when a head did.
        Assert.Contains("name: PR build check", text, StringComparison.Ordinal);
        Assert.Contains("if: always()", text, StringComparison.Ordinal);
        Assert.Contains("needs.compile.result", text, StringComparison.Ordinal);
    }

    private static string[] Heads(params string[] changed) =>
        Run(changed).GetProperty("include").EnumerateArray().Select(entry => entry.GetProperty("head").GetString()!).ToArray();

    private static List<string> AllProjects(string changed) =>
        Run([changed]).GetProperty("include").EnumerateArray()
            .SelectMany(entry => entry.GetProperty("projects").GetString()!.Split(' ', StringSplitOptions.RemoveEmptyEntries))
            .ToList();

    private static JsonElement Run(string[] changed)
    {
        var list = Path.GetTempFileName();
        File.WriteAllLines(list, changed);
        try
        {
            var start = new ProcessStartInfo("python3") { RedirectStandardOutput = true, RedirectStandardError = true, WorkingDirectory = GuardScan.RepoRoot() };
            start.ArgumentList.Add(Script);
            start.ArgumentList.Add("--changed");
            start.ArgumentList.Add(list);
            using var process = Process.Start(start)!;
            var output = process.StandardOutput.ReadToEnd();
            var error = process.StandardError.ReadToEnd();
            process.WaitForExit();
            Assert.True(process.ExitCode == 0, error);
            return JsonDocument.Parse(output).RootElement.Clone();
        }
        finally
        {
            File.Delete(list);
        }
    }
}
