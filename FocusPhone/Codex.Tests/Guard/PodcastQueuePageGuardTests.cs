using System.Text.RegularExpressions;
using Xunit;

namespace Codex.Tests.Guard;

/// <summary>
/// The podcast queue's page draws only the rows on the screen and decides nothing as it is drawn (log loop, week of
/// 2026-12-27: it built a row for every unplayed episode, rebuilt the queue each time, and Score was ended for not answering).
/// </summary>
public class PodcastQueuePageGuardTests
{
    private static readonly string Source = LogLoopSource.File("FocusPhone/Score.Android/PodcastsArea.cs");

    [Fact]
    public void TheQueueIsARecyclingList()
    {
        var pane = Body("private View BuildQueuePane()");

        Assert.Contains("new ListView(", pane, StringComparison.Ordinal);
        Assert.Contains("new QueueAdapter(", pane, StringComparison.Ordinal);
        Assert.DoesNotContain("ScrollView", pane, StringComparison.Ordinal);
        Assert.DoesNotContain("RebuildQueue(", pane, StringComparison.Ordinal);
    }

    [Fact]
    public void NoEpisodeIsFoundByWalkingTheList() =>
        Assert.DoesNotMatch(new Regex(@"episodes\.(First|FirstOrDefault|Any)\("), Source);

    [Fact]
    public void ThePlayersTailIsLeftAloneWhenItIsRight()
    {
        var sync = Body("private void SyncControllerTail()");

        Assert.True(sync.IndexOf("QueueTail.Differs(", StringComparison.Ordinal) is var check && check >= 0
            && check < sync.IndexOf("RemoveMediaItems(", StringComparison.Ordinal));
    }

    [Fact]
    public void ARefreshDrawsThePageOnce()
    {
        var refresh = Body("private async Task RefreshFeedsAsync()");
        var afterwards = refresh[refresh.IndexOf("episodeCache.Save(", StringComparison.Ordinal)..];

        Assert.DoesNotContain("Say(", afterwards, StringComparison.Ordinal);
        Assert.Single(Regex.Matches(afterwards, @"Invalidate\(\)"));
    }

    private static string Body(string signature)
    {
        var start = Source.IndexOf(signature, StringComparison.Ordinal);
        Assert.True(start >= 0, signature + " is gone.");
        return Source[start..Source.IndexOf("\n    }\n", start, StringComparison.Ordinal)];
    }
}
