using Xunit;

namespace Codex.Tests.Guard;

/// <summary>
/// Opening a correspondence crashed Post: building the thread's view bound it, the bind asked the shell to redraw,
/// and the redraw ran inside the one that was building, so the inner redraw put the new view on the page and the
/// outer one then added it again, which Android refuses because the view already has a parent (log loop, week of
/// 2026-12-20). The heads cannot run here, so these read the source.
/// </summary>
public class PostRenderReentryTests
{
    private static string BodyOf(string source, string signature)
    {
        var start = source.IndexOf(signature, StringComparison.Ordinal);
        Assert.True(start >= 0, $"{signature} is missing");
        var open = source.IndexOf('{', start);
        var depth = 0;
        for (var i = open; i < source.Length; i++)
        {
            if (source[i] == '{') depth++;
            else if (source[i] == '}' && --depth == 0) return source[open..(i + 1)];
        }

        throw new InvalidOperationException($"{signature} has no closing brace");
    }

    [Fact]
    public void BuildingTheThreadViewBindsWithoutAskingForARedraw()
    {
        var mailbox = LogLoopSource.File("FocusPhone/Post.Android/MailboxArea.cs");
        var build = BodyOf(mailbox, "private View BuildThreadView(");
        Assert.Contains("BindOpenThread(null, redraw: false)", build);
        Assert.DoesNotContain("Invalidate()", build);

        var bind = BodyOf(mailbox, "private void BindOpenThread(");
        Assert.Contains("if (redraw)", bind);
    }

    [Fact]
    public void TheShellNeverRendersInsideARender()
    {
        var body = BodyOf(LogLoopSource.File("FocusPhone/Post.Android/PostActivity.cs"), "private void RenderContent(");
        Assert.Contains("if (rendering)", body);
        Assert.Contains("renderAgain", body);
    }
}
