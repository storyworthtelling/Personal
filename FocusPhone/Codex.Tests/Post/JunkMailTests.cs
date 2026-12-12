using Codex.Domain.Post;
using Codex.Domain.Timeline;
using Xunit;

namespace Codex.Tests.Post;

/// <summary>
/// Junk goes to the source's trash (recoverable there for 30 days), never into the Mailbox,
/// and a trash that keeps failing becomes a dog-ear rather than a silent pile at the source.
/// </summary>
public class JunkMailTests
{
    private static readonly DateTimeOffset T0 = new(2026, 12, 12, 9, 0, 0, TimeSpan.Zero);

    private static TimelineItem Mail(string from, string id, MailClass? kind, string? address = null) =>
        new(TimelineItemKind.Email, from, T0, "words", Incoming: true, SourceId: id)
        {
            FromAddress = address,
            MailClass = kind,
        };

    private static TimelineItem Text(string who, string id) =>
        new(TimelineItemKind.Message, who, T0, "hi", Incoming: true, SourceId: id);

    [Theory]
    [InlineData(MailClass.Marketing, true)]
    [InlineData(MailClass.Newsletter, false)]
    [InlineData(MailClass.Bill, false)]
    [InlineData(MailClass.Human, false)]
    [InlineData(MailClass.Transactional, false)]
    [InlineData(null, false)]
    public void OnlyMarketingIsJunk(MailClass? kind, bool junk) =>
        Assert.Equal(junk, JunkMail.IsJunk(kind));

    // The long press's "Marketing" teaches the senders of the correspondence's mail, never a
    // text's number: a text is never sorted.
    [Fact]
    public void TheSendersOfACorrespondenceAreItsMailsAddresses()
    {
        var senders = JunkMail.SendersOf([
            Mail("deals@shop.example", "m1", null),
            Mail("Shop", "m2", null, address: "offers@shop.example"),
            Mail("deals@shop.example", "m3", null),
            Text("2125550101", "sms:1"),
        ]);

        Assert.Equal(["deals@shop.example", "offers@shop.example"], senders);
    }

    [Fact]
    public void ACorrespondenceWithNoMailHasNoSender() =>
        Assert.Empty(JunkMail.SendersOf([Text("2125550101", "sms:1")]));

    // A failing trash is remembered from its first failure, forgotten on the first pass that
    // trashes everything, and said only once it has failed for a day.
    [Fact]
    public void AFailureIsRememberedFromTheFirstAndForgottenOnAClearPass()
    {
        var first = JunkMail.FailingSince(previous: null, failed: 2, now: T0);
        Assert.Equal(T0, first);

        Assert.Equal(T0, JunkMail.FailingSince(first, failed: 1, now: T0.AddHours(3)));
        Assert.Null(JunkMail.FailingSince(first, failed: 0, now: T0.AddHours(4)));
    }

    [Fact]
    public void ANoticeWaitsUntilTheTrashHasFailedForADay()
    {
        Assert.Null(JunkMail.Notice(failingSince: null, now: T0));
        Assert.Null(JunkMail.Notice(failingSince: T0, now: T0.AddHours(23)));

        var notice = JunkMail.Notice(failingSince: T0, now: T0.AddHours(24));
        Assert.NotNull(notice);
        Assert.Equal("Junk mail isn’t reaching the trash.", notice!.Value.Title);
        Assert.DoesNotContain("please", notice.Value.Detail, StringComparison.OrdinalIgnoreCase);
    }
}
