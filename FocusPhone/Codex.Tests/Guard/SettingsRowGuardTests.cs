using System.Text.RegularExpressions;
using Xunit;

namespace Codex.Tests.Guard;

/// <summary>
/// While an update run was going, Flyleaf's Settings drew "Checking…" as a row that leads somewhere, with a chevron and a
/// tap that did nothing, and it was pressed seven times (log loop, week of 2026-12-27).
/// </summary>
public class SettingsRowGuardTests
{
    [Fact]
    public void NoRowThatLeadsSomewhereDoesNothing()
    {
        var root = AppContext.BaseDirectory;
        while (root is not null && !File.Exists(Path.Combine(root, "CLAUDE.md")))
        {
            root = Path.GetDirectoryName(root);
        }
        var source = File.ReadAllText(Path.Combine(root!, "FocusPhone", "Flyleaf.Android", "LauncherSettingsActivity.cs"));

        Assert.DoesNotMatch(new Regex(@"AddNavRow\([^;]*=>\s*\{\s*\}\s*\);"), source);
        Assert.Contains("PaperUi.StatusLine(this, \"Checking…\")", source, StringComparison.Ordinal);
    }
}
