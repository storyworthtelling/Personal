using Codex.Domain.Post;
using Codex.Domain.Timeline;
using Xunit;

namespace Codex.Tests.Post;

/// <summary>
/// Newsletters go to the next morning's brief and file themselves (Phase 2, release 1). Post hands each one to Foreword's
/// receiver; only when Foreword answers that it kept it is the newsletter filed.
/// </summary>
public class NewsletterHandoffTests
{
    private static readonly DateTimeOffset T0 = new(2026, 12, 12, 7, 30, 0, TimeSpan.Zero);

    private static TimelineItem Mail(MailClass? kind, string body = "First paragraph.\n\nSecond paragraph.", string? subject = "The weekly almanac") =>
        new(TimelineItemKind.Email, "letters@almanac.example", T0, "snippet", Incoming: true, SourceId: "gmail:abc123")
        {
            Body = body,
            Subject = subject,
            FromAddress = "letters@almanac.example",
            MailClass = kind,
        };

    [Theory]
    [InlineData(MailClass.Marketing)]
    [InlineData(MailClass.Bill)]
    [InlineData(MailClass.Human)]
    [InlineData(MailClass.Transactional)]
    [InlineData(null)]
    public void OnlyANewsletterIsHandedOver(MailClass? kind) =>
        Assert.Null(NewsletterHandoff.For(Mail(kind), "The Almanac"));

    [Fact]
    public void ANewsletterCarriesItsTitleSenderDayAndWords()
    {
        var payload = NewsletterHandoff.For(Mail(MailClass.Newsletter), "The Almanac")!;

        Assert.Equal("The weekly almanac", payload.Title);
        Assert.Equal("The Almanac", payload.From);
        Assert.Equal(T0, payload.Received);
        Assert.Equal("First paragraph.\n\nSecond paragraph.", payload.Body);
    }

    // The id is a digest: Post's source id never leaves the phone's own app.
    [Fact]
    public void ItsIdIsADigestOfTheSourceIdAndStable()
    {
        var first = NewsletterHandoff.For(Mail(MailClass.Newsletter), null)!;
        var again = NewsletterHandoff.For(Mail(MailClass.Newsletter), null)!;

        Assert.Equal(first.Id, again.Id);
        Assert.DoesNotContain("abc123", first.Id);
        Assert.Equal(16, first.Id.Length);
    }

    [Fact]
    public void WithNoNameTheSendersAddressStandsIn() =>
        Assert.Equal("letters@almanac.example", NewsletterHandoff.For(Mail(MailClass.Newsletter), null)!.From);

    [Fact]
    public void WithNoSubjectItIsCalledANewsletter() =>
        Assert.Equal("A newsletter", NewsletterHandoff.For(Mail(MailClass.Newsletter, subject: " "), null)!.Title);

    // A broadcast has a size limit; a newsletter longer than the brief would print is cut with an ellipsis.
    [Fact]
    public void ALongNewsletterIsCut()
    {
        var payload = NewsletterHandoff.For(Mail(MailClass.Newsletter, body: new string('w', NewsletterContract.MaxBody + 500)), null)!;

        Assert.Equal(NewsletterContract.MaxBody, payload.Body.Length);
        Assert.EndsWith("…", payload.Body);
    }

    [Fact]
    public void AnEmptyNewsletterIsNotHandedOver() =>
        Assert.Null(NewsletterHandoff.For(Mail(MailClass.Newsletter, body: "  "), null));

    [Fact]
    public void ANoticeWaitsUntilForewordHasRefusedForADay()
    {
        Assert.Null(NewsletterHandoff.Notice(failingSince: null, now: T0));
        Assert.Null(NewsletterHandoff.Notice(failingSince: T0, now: T0.AddHours(23)));
        Assert.Equal("Newsletters aren’t reaching Foreword.", NewsletterHandoff.Notice(T0, T0.AddDays(1))!.Value.Title);
    }
}
