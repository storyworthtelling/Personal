using Codex.Domain.Post;
using Codex.Domain.Timeline;
using Xunit;

namespace Codex.Tests.Post;

/// <summary>
/// Phase 2, release 1: unsubscribe in one tap. The way out is read from the mail's own List-Unsubscribe headers:
/// a one-click address (RFC 8058) is asked by POST, a mail address by a message, and anything that needs a page
/// opened is not one tap, so it is not offered. The request is owed until it lands, held for the undo window.
/// </summary>
public class UnsubscribeTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 12, 9, 0, 0, TimeSpan.Zero);

    [Fact]
    public void AOneClickAddressWinsWhenTheSenderSaysItTakesOne()
    {
        var route = UnsubscribeRoute.Read(
            "<mailto:leave@shop.example?subject=unsubscribe>, <https://shop.example/u/abc123>",
            "List-Unsubscribe=One-Click");

        Assert.Equal(new UnsubscribeRoute(UnsubscribeKind.OneClick, "https://shop.example/u/abc123"), route);
    }

    [Fact]
    public void WithoutOneClickTheMailAddressIsUsed()
    {
        var route = UnsubscribeRoute.Read(
            "<https://shop.example/u/abc123>, <mailto:leave@shop.example?subject=unsubscribe%20me>", null);

        Assert.Equal(UnsubscribeKind.Mail, route!.Kind);
        Assert.Equal("leave@shop.example", route.Address);
        Assert.Equal("unsubscribe me", route.Subject);
    }

    [Fact]
    public void AMailAddressWithNoSubjectIsAskedPlainly()
    {
        var route = UnsubscribeRoute.Read("<mailto:leave@shop.example>", null);

        Assert.Equal("leave@shop.example", route!.Address);
        Assert.Equal("Unsubscribe", route.Subject);
    }

    [Theory]
    [InlineData("<https://shop.example/u/abc123>", null)]
    [InlineData("<http://shop.example/u/abc123>", "List-Unsubscribe=One-Click")]
    [InlineData("", null)]
    [InlineData(null, "List-Unsubscribe=One-Click")]
    [InlineData("<mailto:>", null)]
    [InlineData("not a header", null)]
    public void NothingThatNeedsAPageOpenedIsOffered(string? header, string? post)
    {
        Assert.Null(UnsubscribeRoute.Read(header, post));
    }

    [Theory]
    [InlineData("https://shop.example/u/abc123")]
    [InlineData("mailto:leave@shop.example?subject=unsubscribe%20me")]
    public void TheStoredTextReadsBackAsTheSameRoute(string stored)
    {
        var route = UnsubscribeRoute.Parse(stored);

        Assert.Equal(stored, route!.Stored);
    }

    [Fact]
    public void TheStoredTextOfAReadRouteParsesBack()
    {
        var route = UnsubscribeRoute.Read("<mailto:leave@shop.example?subject=unsubscribe%20me>", null)!;

        Assert.Equal(route, UnsubscribeRoute.Parse(route.Stored));
    }

    private static TimelineItem Mail(string from, int day, string? unsubscribe) =>
        new(TimelineItemKind.Email, from, Now.AddDays(-day), "Sale", Incoming: true, $"<{from}-{day}@shop.example>")
        {
            FromAddress = from,
            Unsubscribe = unsubscribe,
        };

    [Fact]
    public void EachSenderIsAskedByItsNewestMailsRoute()
    {
        var items = new[]
        {
            Mail("news@shop.example", 5, "https://shop.example/u/old"),
            Mail("news@shop.example", 1, "https://shop.example/u/new"),
            Mail("deals@shop.example", 2, null),
            Mail("tips@shop.example", 3, "mailto:leave@shop.example"),
        };

        var ways = UnsubscribeRoute.For(items);

        Assert.Equal(
            [("news@shop.example", "https://shop.example/u/new"), ("tips@shop.example", "mailto:leave@shop.example")],
            ways);
    }

    [Fact]
    public void MailThatOffersNoWayOutOffersNothing()
    {
        Assert.Empty(UnsubscribeRoute.For([Mail("news@shop.example", 1, null), Mail("news@shop.example", 2, "nonsense")]));
    }

    [Fact]
    public void AnOwedRequestWaitsForItsUndoWindow()
    {
        var book = new Unsubscribes();
        book.Owe("news@shop.example", "https://shop.example/u/abc123", Now, Now.AddSeconds(6));

        Assert.Empty(book.Due(Now));
        Assert.Single(book.Due(Now.AddSeconds(6)));
    }

    [Fact]
    public void UndoWithdrawsIt()
    {
        var book = new Unsubscribes();
        book.Owe("news@shop.example", "https://shop.example/u/abc123", Now, Now);

        book.Withdraw("News@Shop.example");

        Assert.Empty(book.Due(Now));
    }

    [Fact]
    public void OwingTheSameSenderTwiceKeepsOne()
    {
        var book = new Unsubscribes();
        book.Owe("news@shop.example", "https://shop.example/u/1", Now, Now);
        book.Owe("news@shop.example", "https://shop.example/u/2", Now, Now);

        Assert.Single(book.Due(Now));
    }

    [Fact]
    public void ALandedRequestIsDone()
    {
        var book = new Unsubscribes();
        book.Owe("news@shop.example", "https://shop.example/u/abc123", Now, Now);

        book.Record("news@shop.example", landed: true, Now);

        Assert.Empty(book.Due(Now));
        Assert.Null(book.GaveUpAt);
    }

    [Fact]
    public void ARefusedRequestIsTriedAgainUntilAWeekHasGone_ThenLetGoAndSaid()
    {
        var book = new Unsubscribes();
        book.Owe("news@shop.example", "https://shop.example/u/abc123", Now, Now);

        book.Record("news@shop.example", landed: false, Now.AddDays(1));
        Assert.Single(book.Due(Now.AddDays(1)));

        var later = Now + Unsubscribes.GiveUpAfter + TimeSpan.FromMinutes(1);
        Assert.Equal(1, book.LetGo(later));
        Assert.Empty(book.Due(later));
        Assert.Equal(later, book.GaveUpAt);
    }

    [Fact]
    public void TheBookSurvivesARoundTrip_AndAGarbledOneIsEmpty()
    {
        var book = new Unsubscribes();
        book.Owe("news@shop.example", "https://shop.example/u/abc123", Now, Now.AddSeconds(6));
        book.LetGo(Now);

        var read = UnsubscribesCodec.Read(UnsubscribesCodec.Write(book));

        Assert.Equal(book.Due(Now.AddSeconds(6)), read.Due(Now.AddSeconds(6)));
        Assert.Empty(UnsubscribesCodec.Read("{not json").Due(Now));
    }

    [Fact]
    public void AGiveUpIsSaidForAWeek()
    {
        Assert.Null(Unsubscribes.Notice(null, Now));
        Assert.Equal("An unsubscribe didn’t go through.", Unsubscribes.Notice(Now.AddDays(-1), Now)!.Value.Title);
        Assert.Null(Unsubscribes.Notice(Now.AddDays(-8), Now));
    }
}
