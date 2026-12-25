using Hardcover.Domain.Policy;

namespace Hardcover.Tests.Policy;

/// <summary>
/// H36: a children's device may use Hardcover one day, so the policy reads a named profile's table rather than
/// rules about one person. Only the owner's profile exists, and no rule outside the table may ask which it is.
/// </summary>
public class ProfileTests
{
    [Fact]
    public void OnlyTheOwnersProfileExists()
    {
        Assert.Equal([PolicyProfile.Owner], Enum.GetValues<PolicyProfile>());
        Assert.Equal(PolicyProfile.Owner, PolicyContexts.Ordinary().Profile);
    }

    [Fact]
    public void TheOwnersTableIsTheOneThePlanReads()
    {
        var table = PolicyProfiles.For(PolicyProfile.Owner);
        var plan = PolicyPlanBuilder.Build(PolicyContexts.Ordinary());

        Assert.Equal(PolicyContext.AllowlistedPackages, table.AllowlistedPackages);
        Assert.Subset(plan.RunnablePackages.ToHashSet(), table.AllowlistedPackages.ToHashSet());
        Assert.Equal(PermissionGrantTable.For(PolicyProfile.Owner), plan.PermissionGrants);
    }

    // A comparison, a pattern or a case on a profile; PolicyContext's default value is not a branch.
    private static readonly System.Text.RegularExpressions.Regex Branching =
        new(@"(==|!=|\bis|\bcase)\s*(not\s+)?PolicyProfile\.|PolicyProfile\.\w+\s*=>|\.Profile\s*(==|!=|is|switch)");

    [Fact]
    public void NoRuleBranchesOnAProfileOutsideTheTable()
    {
        var offenders = Directory.EnumerateFiles(RepoPaths.HardcoverDomain, "*.cs", SearchOption.AllDirectories)
            .Where(file => !file.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}"))
            .Where(file => Path.GetFileName(file) is not ("PolicyProfile.cs" or "PermissionGrantTable.cs"))
            .Where(file => Branching.IsMatch(File.ReadAllText(file)))
            .Select(Path.GetFileName)
            .ToList();

        Assert.Empty(offenders);
    }
}
