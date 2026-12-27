using Xunit;

namespace Codex.Tests.Guard;

/// <summary>
/// The worker, the Mailbox opening and an act's own sync can each sort the mail at once. Two passes read the same message a
/// moment apart, asked Claude twice and each put its event on the calendar (log loop, week of 2026-12-27).
/// </summary>
public class MailSortingGuardTests
{
    [Fact]
    public void OnePassSortsTheMailAtATime()
    {
        var source = LogLoopSource.File("FocusPhone/Post.Android/MailIntelligence.cs");
        var wait = source.IndexOf("await OneAtATime.WaitAsync(", StringComparison.Ordinal);

        Assert.True(wait >= 0 && wait < source.IndexOf("LoadRecent(", StringComparison.Ordinal), "The mail is read before the pass has its turn.");
        Assert.Contains("OneAtATime.Release()", source, StringComparison.Ordinal);
    }

    [Fact]
    public void AMessageWhoseEventFailedIsLeftToBeReadAgain()
    {
        Assert.Contains("EventRetryStore.AskAgain(", LogLoopSource.File("FocusPhone/Post.Android/MailIntelligence.cs"), StringComparison.Ordinal);
        Assert.Contains("EventsPlaced.Failed", LogLoopSource.File("FocusPhone/Post.Android/PostEvents.cs"), StringComparison.Ordinal);
    }
}
