using Codex.Domain.Post;
using Codex.Domain.Timeline;
using Xunit;

namespace Codex.Tests.Post;

/// <summary>
/// Junk no longer stays in the Mailbox (Phase 2, release 1): marketing mail is gone from
/// it the moment it is judged, and goes to the source's trash behind it (<see cref="JunkMail"/>).
/// </summary>
public class MailboxSectionsTests
{
    private static readonly DateTimeOffset T0 = new(2026, 6, 1, 8, 0, 0, TimeSpan.Zero);

    private static TimelineItem Email(string contactKey, string sourceId, MailClass? mailClass) =>
        new(TimelineItemKind.Email, contactKey, T0, "hi", Incoming: true, SourceId: sourceId)
        {
            MailClass = mailClass,
        };

    [Fact]
    public void MarketingMailIsLeftOut()
    {
        var marketing = Email("shop@example.com", "m1", MailClass.Marketing);
        var human = Email("friend@example.com", "m2", MailClass.Human);

        Assert.Equal([human], MailboxSections.WithoutJunk([marketing, human]));
    }

    // Null means "not yet judged": waiting is the Mailbox's job, and treating an unjudged
    // message as junk would be a guess exactly like guessing it was human.
    [Fact]
    public void AnUnjudgedMessageStaysInTheMailbox()
    {
        var unjudged = Email("someone@example.com", "m1", mailClass: null);

        Assert.Equal([unjudged], MailboxSections.WithoutJunk([unjudged]));
    }

    [Theory]
    [InlineData(MailClass.Human)]
    [InlineData(MailClass.Newsletter)]
    [InlineData(MailClass.Bill)]
    [InlineData(MailClass.Transactional)]
    public void EveryOtherKindStays(MailClass kind)
    {
        var item = Email("someone@example.com", "m1", kind);

        Assert.Equal([item], MailboxSections.WithoutJunk([item]));
    }
}
