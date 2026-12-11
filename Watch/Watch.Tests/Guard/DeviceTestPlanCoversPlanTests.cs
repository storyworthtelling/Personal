using System.Text.RegularExpressions;

namespace Watch.Tests.Guard;

/// <summary>
/// The device test plan (W-10.1.1) is the owner's checklist for everything the tests could prove only against fakes. A PBI the
/// plan flags Device, a chunk whose progress notes say "device check pending", or a constant recorded as chosen and not measured,
/// which the test plan does not name, would simply never be checked on a watch, and nothing else would notice. This reads
/// <c>P14-PLAN.md</c>, <c>P14-PROGRESS.md</c> and the test plan by content, as Constitution's guard does for P13.
/// </summary>
public class DeviceTestPlanCoversPlanTests
{
    private const string TestPlanFile = "P14-DEVICE-TEST-PLAN.md";
    private const string PlanFile = "P14-PLAN.md";
    private const string ProgressFile = "P14-PROGRESS.md";

    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(2);

    // A PBI's own heading: "**W-5.1.9 · Overnight ...". A retired one is struck through ("~~**W-5.1.8"), and is no PBI.
    private static readonly Regex PbiStart = new(@"(?<!~~)\*\*W-(?<id>\d+\.\d+\.\d+) ·", RegexOptions.CultureInvariant, Patience);

    // A PBI's flags: "**S · Tests + Device · L2 · medium**", or "**Device · owner**".
    private static readonly Regex Flags = new(
        @"\*\*(?:(?:XS|S|M|L|XL) · )?(?:Tests|Owner|Device)[^*\n]*\*\*", RegexOptions.CultureInvariant, Patience);

    // A check in the test plan: "**D7 · The buzz overnight** (W-5.1.9, W-1.3.1)".
    private static readonly Regex CheckLine = new(
        @"^\*\*(?<check>[A-Z]+\d+) · [^\n]*$", RegexOptions.CultureInvariant | RegexOptions.Multiline, Patience);

    private static readonly Regex PbiId = new(@"W-\d+\.\d+\.\d+(?![\d.]*\d)", RegexOptions.CultureInvariant, Patience);

    // A chunk or fix round in the progress file, at the top heading level.
    private static readonly Regex ChunkHeading = new(
        @"^# (?<name>Chunk [A-Z]\d+|Release [A-Z] fix round)\b", RegexOptions.CultureInvariant | RegexOptions.Multiline, Patience);

    private static readonly Regex DevicePending = new(
        @"device check pending|not verified on a device|met a (?:watch|device|phone)|until a device|on a device",
        RegexOptions.CultureInvariant | RegexOptions.IgnoreCase, Patience);

    /// <summary>Every PBI in the plan whose flags name the Device level.</summary>
    internal static IReadOnlySet<string> DevicePbis(string plan)
    {
        var ids = new SortedSet<string>(StringComparer.Ordinal);
        var starts = PbiStart.Matches(plan).ToList();
        for (var index = 0; index < starts.Count; index++)
        {
            var from = starts[index].Index;
            var to = index + 1 < starts.Count ? starts[index + 1].Index : plan.Length;
            var heading = plan.IndexOf("\n#", from, StringComparison.Ordinal);
            if (heading >= 0 && heading < to)
            {
                to = heading;
            }

            var block = plan[from..to];
            if (Flags.Matches(block).Any(flag => flag.Value.Contains("Device", StringComparison.Ordinal)))
            {
                ids.Add("W-" + starts[index].Groups["id"].Value);
            }
        }

        return ids;
    }

    /// <summary>Every PBI the test plan names on a check's own line, and the check ids in the order they appear.</summary>
    internal static (IReadOnlySet<string> Covered, IReadOnlyList<string> Checks) Checks(string testPlan)
    {
        var covered = new SortedSet<string>(StringComparer.Ordinal);
        var checks = new List<string>();
        foreach (Match line in CheckLine.Matches(testPlan))
        {
            checks.Add(line.Groups["check"].Value);
            foreach (Match id in PbiId.Matches(line.Value))
            {
                covered.Add(id.Value);
            }
        }

        return (covered, checks);
    }

    /// <summary>The chunks and fix rounds whose notes leave something for a device.</summary>
    internal static IReadOnlyList<string> DevicePendingChunks(string progress)
    {
        var headings = ChunkHeading.Matches(progress).ToList();
        var names = new List<string>();
        for (var index = 0; index < headings.Count; index++)
        {
            var from = headings[index].Index;
            var next = progress.IndexOf("\n# ", from + 1, StringComparison.Ordinal);
            var body = next < 0 ? progress[from..] : progress[from..next];
            if (DevicePending.IsMatch(body))
            {
                names.Add(headings[index].Groups["name"].Value);
            }
        }

        return names;
    }

    /// <summary>Every name the progress file's "Un-evidenced constants" sections put in backticks.</summary>
    internal static IReadOnlySet<string> UnevidencedConstants(string progress)
    {
        var names = new SortedSet<string>(StringComparer.Ordinal);
        var inside = false;
        foreach (var line in progress.Split('\n'))
        {
            if (line.StartsWith('#'))
            {
                inside = line.Contains("Un-evidenced", StringComparison.Ordinal);
                continue;
            }

            if (!inside)
            {
                continue;
            }

            foreach (Match name in Regex.Matches(line, "`([^`]+)`", RegexOptions.CultureInvariant, Patience))
            {
                names.Add(name.Groups[1].Value);
            }
        }

        return names;
    }

    private static string Read(string name) => File.ReadAllText(Path.Combine(WatchFiles.RepoRoot(), "Watch", name));

    [Fact]
    public void DevicePbisAreReadFromTheirFlags()
    {
        const string plan = "### E5\n\n**W-5.1.1 · People** (A14). **M · Owner · L2 · medium**\n"
            + "**W-5.1.2 · Replying** by voice. **M · Owner + Device · L2 · medium**\n"
            + "~~**W-5.1.8 · First run**~~ — retired. **S · Device · L2 · medium**\n"
            + "**W-5.1.9 · Overnight**\n- *Acceptance:* calls.\n**S · Device · L2 · medium**\n\n"
            + "### E10\n\n**W-10.1.2 · The run**, with the owner. **Device · owner**\n";
        Assert.Equal(["W-10.1.2", "W-5.1.2", "W-5.1.9"], DevicePbis(plan).ToArray());
    }

    [Fact]
    public void AFlagUnderTheNextHeadingIsNotThePbis()
    {
        const string plan = "**W-1.1.1 · Tokens**\n**S · Tests · L2 · medium**\n\n## 6. Risks\n\n**S · Device · x**\n";
        Assert.Empty(DevicePbis(plan));
    }

    [Fact]
    public void OnlyACheckLineCoversAPbiAndALongerIdDoesNot()
    {
        const string testPlan = "Covers W-2.1.1 in prose.\n**B1 · The face** (W-2.1.11, W-3.1.2)\n- Steps: W-4.1.1.\n";
        var (covered, checks) = Checks(testPlan);
        Assert.Equal(["W-2.1.11", "W-3.1.2"], covered.ToArray());
        Assert.DoesNotContain("W-2.1.1", covered);
        Assert.DoesNotContain("W-4.1.1", covered);
        Assert.Equal(["B1"], checks.ToArray());
    }

    [Fact]
    public void AChunkIsPendingWhenItsNotesSaySo()
    {
        const string progress = "# Chunk A1 · tokens\n\nAll tests.\n\n# Chunk A2 · views\n\n## Not done\n\n"
            + "Built, device check pending.\n\n# Release A fix round\n\nNothing here has met a watch.\n";
        Assert.Equal(["Chunk A2", "Release A fix round"], DevicePendingChunks(progress).ToArray());
    }

    [Fact]
    public void ConstantsComeOnlyFromTheirSections()
    {
        const string progress = "## Decisions\n\n`Other` 3.\n\n## Un-evidenced constants\n\n`TodayHold.Fresh` (10 minutes), "
            + "`BeatWaits`.\n\n### Known limits\n\n`Elsewhere`.\n";
        Assert.Equal(["BeatWaits", "TodayHold.Fresh"], UnevidencedConstants(progress).ToArray());
    }

    [Fact]
    public void ThePlanHasDevicePbisToCover()
    {
        var pbis = DevicePbis(Read(PlanFile));
        Assert.Contains("W-5.1.9", pbis);
        Assert.Contains("W-10.1.2", pbis);
        Assert.DoesNotContain("W-5.1.8", pbis);
        Assert.DoesNotContain("W-1.1.1", pbis);
    }

    [Fact]
    public void EveryDevicePbiHasACheck()
    {
        var (covered, _) = Checks(Read(TestPlanFile));
        var missing = DevicePbis(Read(PlanFile)).Where(id => !covered.Contains(id)).ToList();
        Assert.True(missing.Count == 0, "No check names, in " + TestPlanFile + ": " + string.Join(", ", missing));
    }

    [Fact]
    public void EveryCheckIdIsItsOwn()
    {
        var (_, checks) = Checks(Read(TestPlanFile));
        Assert.NotEmpty(checks);
        var repeated = checks.GroupBy(check => check, StringComparer.Ordinal).Where(group => group.Count() > 1).Select(group => group.Key);
        Assert.Empty(repeated);
    }

    [Fact]
    public void EveryDevicePendingChunkIsInThePlan()
    {
        var testPlan = Read(TestPlanFile);
        var chunks = DevicePendingChunks(Read(ProgressFile));
        Assert.NotEmpty(chunks);
        var missing = chunks.Where(chunk => !Regex.IsMatch(testPlan, Regex.Escape(chunk) + @"(?!\d)", RegexOptions.CultureInvariant, Patience)).ToList();
        Assert.True(missing.Count == 0, "Not in " + TestPlanFile + ": " + string.Join(", ", missing));
    }

    [Fact]
    public void EveryUnevidencedConstantIsInThePlan()
    {
        var testPlan = Read(TestPlanFile);
        var constants = UnevidencedConstants(Read(ProgressFile));
        Assert.NotEmpty(constants);
        var missing = constants.Where(name => !testPlan.Contains("`" + name + "`", StringComparison.Ordinal)).ToList();
        Assert.True(missing.Count == 0, "Not in " + TestPlanFile + ": " + string.Join(", ", missing));
    }

    [Fact]
    public void ResultsStayOutOfTheRepository()
    {
        var testPlan = Read(TestPlanFile);
        Assert.Contains("own copy in Drive", testPlan, StringComparison.Ordinal);
        Assert.Contains("reopen", testPlan, StringComparison.Ordinal);
    }
}
