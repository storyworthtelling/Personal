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

    // A PBI's own heading: "**W-5.1.9 · Overnight ...". A retired one is struck through ("~~**W-5.1.8"): it is no PBI, but it
    // still ends the one above it, so its flags are never read as that PBI's.
    private static readonly Regex PbiStart = new(@"(?<struck>~~)?\*\*W-(?<id>\d+\.\d+\.\d+) ·", RegexOptions.CultureInvariant, Patience);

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

    private static readonly Regex Backticked = new("`([^`]+)`", RegexOptions.CultureInvariant, Patience);

    private static readonly Regex Identifier = new(@"^[A-Z][A-Za-z]*(?:\.[A-Z][A-Za-z]*)*$", RegexOptions.CultureInvariant, Patience);

    private static readonly Regex Lead = new(@"^- `([^`]+)`", RegexOptions.CultureInvariant, Patience);

    private static readonly Regex ChosenNotMeasured = new(
        @"chosen,? (?:and )?not measured|unevidenced", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase, Patience);

    private static readonly Regex CoverageName = new(@"Chunk [A-Z]\d+|Release [A-Z] fix round", RegexOptions.CultureInvariant, Patience);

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
            if (starts[index].Groups["struck"].Success)
            {
                continue;
            }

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

    /// <summary>
    /// The constants the progress file records as chosen and not measured: every name in backticks under an "Un-evidenced
    /// constants" heading, and, in any other paragraph that says "chosen, not measured" (or "chosen and not measured", or
    /// "unevidenced"), every dotted name in backticks (<c>Type.Member</c>) and the name a paragraph opens with. An undotted name in
    /// the middle of such a paragraph is too often an API or a test to hold; group K names those by hand.
    /// </summary>
    internal static IReadOnlySet<string> UnevidencedConstants(string progress)
    {
        var names = new SortedSet<string>(StringComparer.Ordinal);
        var inside = false;
        foreach (var paragraph in Paragraphs(progress))
        {
            if (paragraph.StartsWith('#'))
            {
                inside = paragraph.Contains("Un-evidenced", StringComparison.Ordinal);
                continue;
            }

            if (inside)
            {
                foreach (Match name in Backticked.Matches(paragraph))
                {
                    names.Add(name.Groups[1].Value);
                }

                continue;
            }

            if (!ChosenNotMeasured.IsMatch(paragraph))
            {
                continue;
            }

            foreach (Match name in Backticked.Matches(paragraph))
            {
                var value = name.Groups[1].Value;
                if (Identifier.IsMatch(value) && (value.Contains('.', StringComparison.Ordinal) || Lead.Match(paragraph).Groups[1].Value == value))
                {
                    names.Add(value);
                }
            }
        }

        return names;
    }

    // A paragraph is a heading line, or a bullet or plain line with the indented lines that continue it.
    private static IEnumerable<string> Paragraphs(string text)
    {
        var current = new List<string>();
        foreach (var line in text.Split('\n'))
        {
            var continues = line.StartsWith(' ') && !line.TrimStart().StartsWith("- ", StringComparison.Ordinal);
            if (continues && current.Count > 0)
            {
                current.Add(line.Trim());
                continue;
            }

            if (current.Count > 0)
            {
                yield return string.Join(' ', current);
                current.Clear();
            }

            if (line.Trim().Length > 0)
            {
                current.Add(line.Trim());
            }
        }

        if (current.Count > 0)
        {
            yield return string.Join(' ', current);
        }
    }

    /// <summary>The chunk and fix-round names the test plan's coverage table lists.</summary>
    internal static IReadOnlySet<string> CoverageRows(string testPlan)
    {
        var rows = new SortedSet<string>(StringComparer.Ordinal);
        var inside = false;
        foreach (var line in testPlan.Split('\n'))
        {
            if (line.StartsWith('#'))
            {
                inside = line.StartsWith("## Coverage", StringComparison.Ordinal);
                continue;
            }

            if (!inside || !line.StartsWith("| ", StringComparison.Ordinal))
            {
                continue;
            }

            var section = line.Split('|')[1];
            foreach (Match name in CoverageName.Matches(section))
            {
                rows.Add(name.Value);
            }
        }

        return rows;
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
    public void AStruckPbiBoundsThePbiAboveIt()
    {
        const string plan = "**W-5.1.7 · The tile**, no count.\n~~**W-5.1.8 · First run**~~ — retired. **S · Device · L2 · medium**\n"
            + "**W-5.1.9 · Overnight**. **S · Owner · L2 · medium**\n";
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
    public void DottedNamesBesideChosenNotMeasuredAreConstants()
    {
        const string progress = "## Decisions\n\n- **Waits added, chosen and not measured:** `JustEndedCall.SightingLag` 10 s,\n"
            + "  `ElsewhereLongest` 4 h.\n- `DashLimits`: 24 people. Chosen, not measured.\n"
            + "- **Photos** not over `ChannelClient.Send`, which is measured.\n- Tests: `ATest.Name` written first.\n";
        Assert.Equal(["DashLimits", "JustEndedCall.SightingLag"], UnevidencedConstants(progress).ToArray());
    }

    [Fact]
    public void AChunkCountsOnlyInTheCoverageTable()
    {
        const string testPlan = "Chunk A2 is mentioned here.\n\n## Coverage: what each chunk left\n\n| Section | Checks |\n|---|---|\n"
            + "| Chunk A3 (the face) | C1 |\n\n## Group A\n\n| Chunk A4 | not the table |\n";
        Assert.Equal(["Chunk A3"], CoverageRows(testPlan).ToArray());
    }

    [Fact]
    public void ThePlanHasDevicePbisToCover()
    {
        var pbis = DevicePbis(Read(PlanFile));
        Assert.True(pbis.Count >= 22, "Only " + pbis.Count + " Device PBIs read from " + PlanFile + "; the plan had 22.");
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
        var rows = CoverageRows(testPlan);
        var missing = chunks.Where(chunk => !rows.Contains(chunk)).ToList();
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
