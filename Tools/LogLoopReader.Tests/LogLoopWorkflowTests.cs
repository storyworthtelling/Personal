namespace LogLoopReader.Tests;

// The two workflows the loop depends on, read by content (plan §6.1, §6.3). What must not move: the guard
// runs on every claude/** push and on PRs to main under the job name branch protection requires; the
// auto-merge gate runs main's code only, never the PR's, and never merges by itself.
public class LogLoopWorkflowTests
{
    private static string Workflow(string name) =>
        File.ReadAllText(Path.Combine(Support.RepoRoot(), ".github", "workflows", name));

    [Fact]
    public void TheGuardRunsOnEveryClaudePushAndEveryPrToMain()
    {
        var guard = Workflow("log-loop-guard.yml");

        Assert.Contains("branches: ['claude/**']", guard);
        Assert.Contains("pull_request:\n    branches: [main]", guard);
        Assert.DoesNotContain("paths:", guard);
        Assert.Contains("name: log-loop-guard", guard);
        Assert.Contains("leakscan --ci", guard);
        Assert.Contains("dotnet test Tools/LogLoopReader.Tests/LogLoopReader.Tests.csproj", guard);
    }

    [Fact]
    public void TheGateRunsMainsCodeNeverThePrs()
    {
        var gate = Workflow("log-loop-automerge.yml");

        // workflow_run and issues also take their definition from the default branch, so the gate is still main's.
        // pull_request_target is gone: it started on every PR, could not be limited to log-fix branches, and began
        // failing at startup (no jobs) on every PR once the repository went public.
        Assert.DoesNotContain("pull_request_target:", gate);
        Assert.Contains("workflow_run:", gate);
        Assert.Contains("issues:", gate);
        Assert.DoesNotContain("\n  pull_request:", gate);
        Assert.Contains("ref: ${{ github.event.repository.default_branch }}", gate);
        Assert.DoesNotContain("github.event.pull_request.head.sha }}", gate);
        Assert.DoesNotContain("github.event.pull_request.head.ref }}", gate);
    }

    [Fact]
    public void TheGateOnlyEnablesOrDisablesAutoMergeAndNeverMergesItself()
    {
        var gate = Workflow("log-loop-automerge.yml");

        Assert.Contains("gh pr merge \"$n\" --repo \"$REPO\" --auto --merge", gate);
        Assert.Contains("--disable-auto", gate);
        Assert.Equal(2, gate.Split("gh pr merge").Length - 1);
        Assert.Contains("LogLoopReader --no-build -- gate --input", gate);
    }

    // Every workflow that runs on a log-fix branch or its PR must wake the gate when it finishes: the gate waits for
    // every check on the head commit, so the last one to finish has to be one that wakes it. On 2026-12-13 the last
    // checks were "PR build check" and "Test FocusPhone", neither listed (the old guard read only build-*.yml), and
    // four green log-fix PRs waited for the owner. Workflows the gate cannot see are named, with the reason.
    private static readonly HashSet<string> NotOnALogFixBranch = new(StringComparer.Ordinal)
    {
        "log-loop-automerge.yml", // the gate itself
        "cleanup-merged-branch.yml", // runs after a merge, never on an open PR
    };

    [Fact]
    public void TheGateWakesForEveryWorkflowThatRunsOnALogFixBranch()
    {
        var gate = Workflow("log-loop-automerge.yml");
        var folder = Path.Combine(Support.RepoRoot(), ".github", "workflows");

        foreach (var file in Directory.EnumerateFiles(folder, "*.yml"))
        {
            var text = File.ReadAllText(file);
            var runsOnBranchOrPr = text.Contains("'claude/**'", StringComparison.Ordinal)
                || text.Contains("\n  pull_request:", StringComparison.Ordinal);
            if (!runsOnBranchOrPr || NotOnALogFixBranch.Contains(Path.GetFileName(file)))
            {
                continue;
            }
            var name = text.Split('\n').First(l => l.StartsWith("name: ", StringComparison.Ordinal))["name: ".Length..].Trim();
            Assert.True(gate.Contains("      - " + name + "\n", StringComparison.Ordinal),
                $"{Path.GetFileName(file)} ({name}) finishing does not wake the gate, so a PR it checks would wait for another event.");
        }
        Assert.Contains("      - Log loop guard\n", gate);
        Assert.Contains("      - PR build check\n", gate);
    }

    [Fact]
    public void TheGateExcludesItsOwnRunFromTheChecksItWaitsFor()
    {
        Assert.Contains("select(.name != \"log-loop-gate\")", Workflow("log-loop-automerge.yml"));
    }
}
