using System.Text.RegularExpressions;

namespace Hardcover.Tests.Guard;

/// <summary>Every device group the plan outlines has its section in the device test plan, so none is forgotten.</summary>
public class DeviceTestPlanTests
{
    [Fact]
    public void EveryGroupInThePlansOutlineHasASection()
    {
        var plan = File.ReadAllText(Path.Combine(RepoPaths.Root, "Hardcover", "HARDCOVER-PLAN.md"));
        var outline = plan[plan.IndexOf("## 10. The device test plan", StringComparison.Ordinal)..];
        outline = outline[..outline.IndexOf("\n## 11.", StringComparison.Ordinal)];
        var groups = Regex.Matches(outline, @"^- \*\*([A-Z])\*\*", RegexOptions.Multiline).Select(m => m.Groups[1].Value).ToList();

        var doc = File.ReadAllText(Path.Combine(RepoPaths.Root, "Hardcover", "HARDCOVER-DEVICE-TEST-PLAN.md"));

        Assert.True(groups.Count >= 7, "the plan's outline lost its groups");
        Assert.All(groups, group => Assert.Matches(new Regex($"^## {group} — ", RegexOptions.Multiline), doc));
    }

    [Fact]
    public void ReleaseTwoHasItsChecks()
    {
        var doc = File.ReadAllText(Path.Combine(RepoPaths.Root, "Hardcover", "HARDCOVER-DEVICE-TEST-PLAN.md"));

        Assert.True(Regex.Matches(doc, @"^- \*\*B\d+\.\*\*", RegexOptions.Multiline).Count >= 8);
    }

    [Fact]
    public void ReleaseThreeHasItsChecks()
    {
        var doc = File.ReadAllText(Path.Combine(RepoPaths.Root, "Hardcover", "HARDCOVER-DEVICE-TEST-PLAN.md"));

        Assert.True(Regex.Matches(doc, @"^- \*\*C\d+\.\*\*", RegexOptions.Multiline).Count >= 20);
        // What release 3 can't be signed off without: the transfer, the fix for group B, the ring both ways and the updates.
        foreach (var must in new[] { "TRANSFER done", "Blocked by policy", "RING relayed", "RING fallback", "by Hardcover" })
        {
            Assert.Contains(must, doc, StringComparison.Ordinal);
        }
    }
}
