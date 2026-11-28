using Codex.Domain.Post;
using Xunit;

namespace Codex.Tests.Post;

/// <summary>A text notification stays while its thread is on the desk, and goes once it is not.</summary>
public class TextNoticesTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 28, 12, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset Old = Now - TimeSpan.FromHours(2);
    private static readonly DateTimeOffset Fresh = Now - TimeSpan.FromMinutes(1);

    [Fact]
    public void AThreadStillOnTheDeskKeepsItsNotification()
    {
        var posted = new[] { new PostedText("alice", 1, Old) };
        Assert.Empty(TextNotices.Dealt(posted, new HashSet<string> { "alice" }, Now));
    }

    [Fact]
    public void AThreadTheDeskNoLongerHoldsLosesItsNotification()
    {
        var posted = new[] { new PostedText("bob", 1, Old) };
        var dealt = TextNotices.Dealt(posted, new HashSet<string> { "alice" }, Now);
        Assert.Equal(posted, dealt);
    }

    [Fact]
    public void ANotificationWithinTheSettleWindowIsLeftAlone()
    {
        var posted = new[] { new PostedText("bob", 1, Fresh) };
        Assert.Empty(TextNotices.Dealt(posted, new HashSet<string>(), Now));
    }

    [Fact]
    public void AnUntaggedNotificationGoesOnceItHasSettled()
    {
        var posted = new[] { new PostedText(null, 4711, Old) };
        Assert.Single(TextNotices.Dealt(posted, new HashSet<string> { "alice" }, Now));
    }

    [Fact]
    public void SettleIsTenMinutes()
    {
        Assert.Equal(TimeSpan.FromMinutes(10), TextNotices.Settle);
    }

    [Fact]
    public void TheThreadNotificationIdIsOneConstant()
    {
        Assert.Equal(1, TextNotices.ThreadNotificationId);
    }
}
