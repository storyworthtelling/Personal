using Codex.Domain.Post;
using Codex.Domain.Timeline;
using Xunit;

namespace Codex.Tests.Post;

/// <summary>
/// The Mailbox as bundles on the desk (Phase 2 design, the owner's approved mock-up 1): one bundle a correspondence,
/// its newest piece on top in full, the kinds waiting as marks, the corners of older pieces behind it, people before
/// businesses and lists.
/// </summary>
public class MailboxBundlesTests
{
    private static readonly DateTimeOffset T0 = new(2026, 12, 18, 9, 0, 0, TimeSpan.Zero);

    private static TimelineItem Text(string who, int minute, string words = "See you at four", bool incoming = true) =>
        new(TimelineItemKind.Message, who, T0.AddMinutes(minute), words, incoming, $"sms:{who}:{minute}");

    private static TimelineItem Mail(string from, int minute, string? subject = "Saturday plans", MailClass? kind = MailClass.Human,
        IReadOnlyList<AttachmentRef>? attachments = null, string? snippet = "words") =>
        new(TimelineItemKind.Email, from, T0.AddMinutes(minute), snippet, true, $"mail:{from}:{minute}")
        {
            Subject = subject,
            MailClass = kind,
            Attachments = attachments ?? [],
        };

    private static TimelineItem Voicemail(string who, int minute, string words) =>
        new(TimelineItemKind.Voicemail, who, T0.AddMinutes(minute), words, true, $"vm:{who}:{minute}");

    private static TimelineItem Call(string who, int minute, int type, int seconds) =>
        CallRecordMapper.Map($"call{minute}", who, T0.AddMinutes(minute).ToUnixTimeMilliseconds(), type, seconds);

    private static ContactThread Thread(params TimelineItem[] items) =>
        new(items[0].ContactKey, items.OrderBy(item => item.TimestampUtc).ToList(), items.Max(item => item.TimestampUtc));

    private static readonly AttachmentRef Photo = new("p1", "beach.jpg", "image/jpeg", 1000);
    private static readonly AttachmentRef Pdf = new("d1", "invoice.pdf", "application/pdf", 1000);

    [Fact]
    public void ATextIsAPostcardAMailALetterACallAnEnvelope()
    {
        Assert.Equal(PieceKind.Postcard, MailboxBundles.KindOf(Text("2125550101", 0)));
        Assert.Equal(PieceKind.Letter, MailboxBundles.KindOf(Mail("a@example.com", 0)));
        Assert.Equal(PieceKind.Envelope, MailboxBundles.KindOf(Call("2125550101", 0, 3, 0)));
        Assert.Equal(PieceKind.Envelope, MailboxBundles.KindOf(Voicemail("2125550101", 0, "Call me back")));
    }

    [Fact]
    public void AMailCarryingAFileIsAParcel()
    {
        Assert.Equal(PieceKind.Parcel, MailboxBundles.KindOf(Mail("a@example.com", 0, attachments: [Pdf])));
    }

    [Fact]
    public void ATextShowsItsWholeWords()
    {
        var words = "Running late, the bus broke down by the library. Save me a seat near the front.";

        Assert.Equal(words, MailboxBundles.WordsOf(Text("2125550101", 0, words)));
    }

    [Fact]
    public void AWordlessPictureTextSaysWhatItCarries()
    {
        var item = Text("2125550101", 0, "[MMS]") with { Attachments = [Photo] };

        Assert.Equal("Photo", MailboxBundles.WordsOf(item));
        Assert.True(MailboxBundles.HasPicture(item));
    }

    [Fact]
    public void AMailShowsItsSubject()
    {
        Assert.Equal("Saturday plans", MailboxBundles.WordsOf(Mail("a@example.com", 0)));
        Assert.Equal("No subject", MailboxBundles.WordsOf(Mail("a@example.com", 0, subject: " ")));
    }

    [Fact]
    public void AVoicemailShowsItsLength()
    {
        Assert.Equal("Voicemail · 42 seconds", MailboxBundles.WordsOf(Voicemail("2125550101", 0, "(0:42): Call me when you can")));
        Assert.Equal("Voicemail · 2 min", MailboxBundles.WordsOf(Voicemail("2125550101", 0, "2:05: Long one")));
        Assert.Equal("Voicemail", MailboxBundles.WordsOf(Voicemail("2125550101", 0, "Voicemail")));
    }

    [Fact]
    public void ACallSaysHowItWent()
    {
        Assert.Equal("Missed call", MailboxBundles.WordsOf(Call("2125550101", 0, 3, 0)));
        Assert.Equal("Declined call", MailboxBundles.WordsOf(Call("2125550101", 0, 5, 0)));
        Assert.Equal("Call · 4 min", MailboxBundles.WordsOf(Call("2125550101", 0, 1, 245)));
        Assert.Equal("Call · 30 seconds", MailboxBundles.WordsOf(Call("2125550101", 0, 2, 30)));
    }

    [Fact]
    public void TheTopPieceIsTheNewestInFull()
    {
        var thread = Thread(Text("2125550101", 0, "first"), Text("2125550101", 5, "second"), Text("2125550101", 9, "third"));

        var bundle = MailboxBundles.For(thread, key => "Rowan Example");

        Assert.Equal("third", bundle.Top.Words);
        Assert.Equal(T0.AddMinutes(9), bundle.Newest);
        Assert.Null(bundle.Top.From);
    }

    [Fact]
    public void AtMostTwoCornersShowBehind()
    {
        Assert.Equal(0, MailboxBundles.For(Thread(Text("2125550101", 0)), key => "R").CornersBehind);
        Assert.Equal(1, MailboxBundles.For(Thread(Text("2125550101", 0), Text("2125550101", 1)), key => "R").CornersBehind);
        Assert.Equal(2, MailboxBundles.For(Thread(Text("2125550101", 0), Text("2125550101", 1), Text("2125550101", 2), Text("2125550101", 3)), key => "R").CornersBehind);
    }

    [Fact]
    public void TheMarksAreTheKindsWaitingNewestFirst()
    {
        var thread = Thread(Mail("2125550101", 0), Text("2125550101", 1), Voicemail("2125550101", 2, "hi"), Text("2125550101", 3));

        var bundle = MailboxBundles.For(thread, key => "R");

        Assert.Equal([PieceKind.Postcard, PieceKind.Envelope, PieceKind.Letter], bundle.Marks);
    }

    [Fact]
    public void AGroupPieceNamesItsSender()
    {
        var group = Text("2125550102", 4, "I can bring chairs") with { GroupId = "g1" };
        var thread = Thread(Text("2125550101", 0) with { GroupId = "g1" }, group) with { IsGroup = true };

        var bundle = MailboxBundles.For(thread, key => key == "2125550102" ? "Sam Example" : "Lee Example");

        Assert.Equal("Sam Example", bundle.Top.From);
    }

    [Fact]
    public void AGroupPieceTheOwnerSentSaysYou()
    {
        var mine = Text("2125550101", 4, "On my way", incoming: false) with { GroupId = "g1" };
        var thread = Thread(Text("2125550101", 0) with { GroupId = "g1" }, mine) with { IsGroup = true };

        Assert.Equal("You", MailboxBundles.For(thread, key => "Lee Example").Top.From);
    }

    [Fact]
    public void SortedMailFromOneSenderIsABusiness()
    {
        Assert.True(MailboxBundles.IsBusiness(Thread(Mail("news@example.com", 0, kind: MailClass.Newsletter), Mail("news@example.com", 1, kind: MailClass.Bill))));
        Assert.True(MailboxBundles.IsBusiness(Thread(Mail("shop@example.com", 0, kind: null) with { Unsubscribe = "mailto:off@example.com" })));
    }

    [Fact]
    public void APersonIsAnyoneWhoTextsCallsOrWritesByHand()
    {
        Assert.False(MailboxBundles.IsBusiness(Thread(Mail("a@example.com", 0, kind: MailClass.Human))));
        Assert.False(MailboxBundles.IsBusiness(Thread(Mail("a@example.com", 0, kind: null))));
        Assert.False(MailboxBundles.IsBusiness(Thread(Mail("a@example.com", 0, kind: MailClass.Bill), Text("a@example.com", 1))));
        Assert.False(MailboxBundles.IsBusiness(Thread(Mail("a@example.com", 0, kind: MailClass.Bill)) with { IsGroup = true }));
    }

    [Fact]
    public void PeopleComeFirstEachInTheirOwnOrder()
    {
        var shop = Thread(Mail("shop@example.com", 9, kind: MailClass.Marketing));
        var lee = Thread(Text("2125550101", 8));
        var bank = Thread(Mail("bank@example.com", 7, kind: MailClass.Bill));
        var sam = Thread(Text("2125550102", 6));

        var sorted = MailboxBundles.PeopleFirst([shop, lee, bank, sam]);

        Assert.Equal([lee, sam], sorted.People);
        Assert.Equal([shop, bank], sorted.Businesses);
    }
}
