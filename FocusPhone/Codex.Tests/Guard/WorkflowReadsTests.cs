using System.Text.RegularExpressions;
using Xunit;

namespace Codex.Tests.Guard;

/// <summary>
/// The fix round of P14 release B (finding 9): a FocusPhone test that reads a file by content outside FocusPhone/ runs
/// only if a change to that file wakes its workflow. Codex.Tests reads Dash's capability on the watch, Pulp's and
/// Constitution's frozen ids, the fonts, IconStudio's tokens, the workflows and every project file; a change to any of
/// them alone ran none of the guards that read it. <c>test-focusphone.yml</c>, which runs the suite on every branch push,
/// must wake on all of them but the three repository-wide sweeps, and <c>build-post.yml</c>, which runs it inside Post's
/// build on main, on the watch's: Post's other half, on the wrist. (Waking Post's build, which publishes, on Pulp's,
/// Constitution's or every workflow's change is left to the owner; see Watch/P14-PROGRESS.md.)
/// </summary>
public class WorkflowReadsTests
{
    [Fact]
    public void TheScanSeesWhatTheTestsRead()
    {
        var read = Read();

        Assert.Contains("Watch/Dash.Wear/Resources/values/wear.xml", read);
        Assert.Contains("Pulp/Pulp.Domain/PulpIdentity.cs", read);
        Assert.Contains("Fonts", read);
        Assert.Contains("**/*.csproj", read);
        Assert.DoesNotContain(read, path => path.StartsWith("FocusPhone/", StringComparison.Ordinal));
    }

    [Fact]
    public void TheFocusPhoneTestsWakeOnEverythingTheyRead() =>
        AssertWakes("test-focusphone.yml", Read().Where(path => !path.StartsWith("**/", StringComparison.Ordinal)).ToList());

    [Fact]
    public void TheRepositoryWideSweepsAreTheKnownOnes()
    {
        // Three guards read every file of a kind across the repository (the frozen ids, the home screen, the settings
        // glyphs). Waking the suite on every C# change anywhere would run it on nearly every push, so these are the one
        // standing exception, listed so a new sweep is a decision.
        Assert.Equal(["**/*.cs", "**/*.csproj", "**/area_settings.xml"], Read().Where(path => path.StartsWith("**/", StringComparison.Ordinal)));
    }

    [Fact]
    public void PostsBuildWakesOnTheWatchFilesItsTestsRead() =>
        AssertWakes("build-post.yml", Read().Where(path => path.StartsWith("Watch/", StringComparison.Ordinal)).ToList());

    private static void AssertWakes(string workflow, IReadOnlyList<string> read)
    {
        var yaml = File.ReadAllText(Path.Combine(LogLoopSource.RepoRoot(), ".github", "workflows", workflow));
        var filters = Regex.Matches(yaml, @"(?m)^\s+- '([^'!][^']*)'\s*$").Select(match => match.Groups[1].Value).ToList();

        var missed = read.Where(path => !filters.Any(filter => Covers(filter, path))).ToList();

        Assert.NotEmpty(read);
        Assert.True(missed.Count == 0, $"{workflow} doesn’t run when these change, though Codex.Tests reads them:\n" + string.Join("\n", missed));
    }

    // A filter covers a file it names, a folder's file or folder under it, or the same pattern across the repository.
    private static bool Covers(string filter, string path) =>
        filter == path
        || (filter.EndsWith("/**", StringComparison.Ordinal) && (path + "/").StartsWith(filter[..^2], StringComparison.Ordinal));

    // Every path outside FocusPhone/ a Codex.Tests source reads from the repository's root, in the three ways the tests
    // name one: RepoRoot() then its parts, a repository-relative literal, or every file of one kind (EnumerateRepoFiles).
    // A folder read stands for everything under it.
    private static IReadOnlyList<string> Read()
    {
        var root = LogLoopSource.RepoRoot();
        var tops = Directory.EnumerateDirectories(root).Select(Path.GetFileName).OfType<string>().ToHashSet(StringComparer.Ordinal);
        var read = new SortedSet<string>(StringComparer.Ordinal);
        foreach (var (source, text) in LogLoopSource.Sources("FocusPhone/Codex.Tests"))
        {
            if (source.EndsWith("/WorkflowReadsTests.cs", StringComparison.Ordinal))
            {
                // This guard names what it looks for; it reads none of it.
                continue;
            }
            foreach (Match match in Regex.Matches(text, @"RepoRoot\(\)\s*,\s*(""[^""]+""(?:\s*,\s*""[^""]+"")*)"))
            {
                read.Add(string.Join('/', Regex.Matches(match.Groups[1].Value, @"""([^""]+)""").Select(part => part.Groups[1].Value)));
            }
            foreach (Match match in Regex.Matches(text, @"\$?@?""((?:\.github|[A-Z][\w.]*)/[^""{}\s]*)"""))
            {
                var path = match.Groups[1].Value.TrimEnd('/');
                if (tops.Contains(path.Split('/')[0]))
                {
                    read.Add(path);
                }
            }
            foreach (Match match in Regex.Matches(text, @"EnumerateRepoFiles\(""([^""]+)""\)"))
            {
                read.Add("**/" + match.Groups[1].Value);
            }
        }
        return read.Where(path => path != "FocusPhone" && !path.StartsWith("FocusPhone/", StringComparison.Ordinal)).ToList();
    }
}
