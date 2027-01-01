using Codex.Domain.Apps;
using Codex.Domain.Policy;
using Xunit;

namespace Codex.Tests.Policy;

/// <summary>SeatGeek is kept out of every filter by name (owner's ruling, Jan 2027), but not out of the owner's own block.</summary>
public class SeatGeekAllowlistTests
{
    private const string SeatGeek = "com.seatgeek.android";

    private static PolicyContext Context(
        bool admin = false, string[]? browsers = null, string[]? neverVisible = null, string[]? unapproved = null, string[]? blocked = null) =>
        new(
            OwnPackages: PolicyContext.FocusPhonePackages,
            BrowserPackages: (browsers ?? []).ToHashSet(),
            OtherHomePackages: new HashSet<string>(),
            DebuggingLockedDown: false,
            NeverVisiblePackages: (neverVisible ?? []).ToHashSet(),
            AdminModeActive: admin,
            BlockedPackages: (blocked ?? []).ToHashSet(),
            UnapprovedPackages: (unapproved ?? []).ToHashSet());

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void NoFilterSuspendsIt(bool admin)
    {
        var plan = PolicyPlanBuilder.Build(Context(admin, browsers: [SeatGeek], neverVisible: [SeatGeek], unapproved: [SeatGeek]));

        Assert.Contains(SeatGeek, plan.RunnablePackages);
        Assert.DoesNotContain(SeatGeek, plan.SuspendedPackages);
    }

    [Fact]
    public void TheOwnersOwnBlockStillHolds()
    {
        var plan = PolicyPlanBuilder.Build(Context(blocked: [SeatGeek]));

        Assert.Contains(SeatGeek, plan.SuspendedPackages);
        Assert.DoesNotContain(SeatGeek, plan.RunnablePackages);
    }

    [Fact]
    public void ItNeedsNoApproval() => Assert.True(PlayRating.IsExempt(SeatGeek));

    [Fact]
    public void TheShelfKeepsAnAllowlistedAppItsFiltersWouldDrop()
    {
        var builder = File.ReadAllText(Path.Combine(RepoRoot(), "FocusPhone", "Flyleaf.Android", "ShelfSceneBuilder.cs"));

        // The owner's unshelving is asked first; the allowlist answers before the browser and game filters.
        var unshelved = builder.IndexOf("if (blocked.Contains(package))", StringComparison.Ordinal);
        var allowed = builder.IndexOf("PolicyContext.AllowlistedPackages.Contains(package)", StringComparison.Ordinal);
        var filters = builder.IndexOf("browsers.Contains(package)", StringComparison.Ordinal);
        Assert.True(unshelved >= 0 && unshelved < allowed && allowed < filters);
    }

    private static string RepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "CLAUDE.md")))
        {
            dir = dir.Parent;
        }

        return dir?.FullName ?? throw new InvalidOperationException("Could not find the repository root (no CLAUDE.md above the test binaries).");
    }
}
