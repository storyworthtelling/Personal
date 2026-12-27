using System.Text.RegularExpressions;
using Xunit;

namespace Codex.Tests.Guard;

/// <summary>
/// Undoing a filing froze Post (log loop, week of 2026-12-27): the click handler loaded the whole archive once for each
/// message. And the tap it judged dead was named by the dog-ear's words, which hold a correspondent's name.
/// </summary>
public class UndoFilingGuardTests
{
    [Fact]
    public void NoFilingOrOwedDeleteLoadsTheWholeArchive()
    {
        Assert.DoesNotContain("LoadArchive(", LogLoopSource.File("FocusPhone/Post.Android/Filing.cs"), StringComparison.Ordinal);
        Assert.DoesNotContain("LoadArchive(", LogLoopSource.File("FocusPhone/Post.Android/PostSync.cs"), StringComparison.Ordinal);
    }

    [Fact]
    public void ACorrespondenceIsPutBackInOneGo()
    {
        foreach (var file in new[] { "MailboxArea.cs", "Dash/DashListener.cs" })
        {
            Assert.DoesNotMatch(new Regex(@"foreach[^\n]*\n\s*\{\s*Filing\.Unfile\("), LogLoopSource.File($"FocusPhone/Post.Android/{file}"));
        }
    }

    [Fact]
    public void TheDogEarAndAPersonsRowAreNeverNamedByTheirWords()
    {
        const string kit = "FocusPhone/Codex.Ui.Android";

        Assert.Matches(new Regex(@"class FoldView\s*:\s*View,\s*ITapNamed"), LogLoopSource.File($"{kit}/DogEar.cs"));
        Assert.Contains("ITapNamed { TapName: { } tapName }", LogLoopSource.File($"{kit}/Diagnostics/TapWatch.cs"), StringComparison.Ordinal);
        Assert.Contains("Personal", LogLoopSource.File($"{kit}/ActionCard.cs"), StringComparison.Ordinal);
        Assert.Matches(new Regex(@"new CardAction\(chosen\.Name,[\s\S]{0,700}Personal: true"), LogLoopSource.File("FocusPhone/Post.Android/MailboxArea.cs"));
        Assert.Matches(new Regex(@"new CardAction\(\$""\{match\.Name\}[^\n]*Personal: true"), LogLoopSource.File("FocusPhone/Post.Android/EmailComposeActivity.cs"));
    }
}
