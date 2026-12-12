using Foreword.Domain.Brief;
using Foreword.Domain.Models;
using Xunit;

namespace Foreword.Tests.Brief;

/// <summary>
/// Post's newsletters, kept on this phone until a morning brief prints them (Phase 2, release 1). Each is kept once by its id,
/// at most a week, and the newest few if more arrive than a brief should carry.
/// </summary>
public class NewsletterShelfTests
{
    private static readonly DateTimeOffset T0 = new(2026, 12, 12, 7, 0, 0, TimeSpan.Zero);

    private static Newsletter Letter(string id, int hoursAgo = 1, string title = "The weekly almanac") =>
        new(id, title, "The Almanac", T0.AddHours(-hoursAgo), "First paragraph.\n\nSecond paragraph.");

    [Fact]
    public void ANewsletterIsKeptOnceByItsId()
    {
        var shelf = NewsletterShelf.Empty.Accept(Letter("a1"), T0).Accept(Letter("a1", title: "Again"), T0);

        Assert.Equal(["The weekly almanac"], shelf.Waiting.Select(letter => letter.Title));
    }

    [Fact]
    public void TheyWaitOldestFirst()
    {
        var shelf = NewsletterShelf.Empty.Accept(Letter("new", 1), T0).Accept(Letter("old", 5), T0);

        Assert.Equal(["old", "new"], shelf.Waiting.Select(letter => letter.Id));
    }

    [Fact]
    public void PrintedOnesGo()
    {
        var shelf = NewsletterShelf.Empty.Accept(Letter("a1"), T0).Accept(Letter("a2"), T0).Printed(["a1"]);

        Assert.Equal(["a2"], shelf.Waiting.Select(letter => letter.Id));
    }

    // A printed newsletter offered again (Post had no answer in time) is not printed twice.
    [Fact]
    public void APrintedNewsletterOfferedAgainIsNotKeptAgain()
    {
        var shelf = NewsletterShelf.Empty.Accept(Letter("a1"), T0).Printed(["a1"]).Accept(Letter("a1"), T0);

        Assert.Empty(shelf.Waiting);
    }

    [Fact]
    public void OneOlderThanAWeekIsLetGo()
    {
        var shelf = NewsletterShelf.Empty.Accept(Letter("stale", hoursAgo: 8 * 24), T0).Accept(Letter("fresh"), T0);

        Assert.Equal(["fresh"], shelf.Waiting.Select(letter => letter.Id));
    }

    [Fact]
    public void OnlyTheNewestFewWait()
    {
        var shelf = NewsletterShelf.Empty;
        for (var i = 0; i < NewsletterShelf.MostWaiting + 3; i++)
        {
            shelf = shelf.Accept(Letter($"n{i}", hoursAgo: 100 - i), T0);
        }

        Assert.Equal(NewsletterShelf.MostWaiting, shelf.Waiting.Count);
        Assert.DoesNotContain(shelf.Waiting, letter => letter.Id == "n0");
    }

    [Fact]
    public void TheShelfRoundTrips()
    {
        var shelf = NewsletterShelf.Empty.Accept(Letter("a1"), T0).Printed(["a1"]).Accept(Letter("a2"), T0);

        var again = NewsletterShelfCodec.Decode(NewsletterShelfCodec.Encode(shelf));

        Assert.Equal(shelf.Waiting, again.Waiting);
        Assert.Empty(again.Accept(Letter("a1"), T0).Waiting.Where(letter => letter.Id == "a1"));
    }

    [Theory]
    [InlineData("")]
    [InlineData("not json")]
    [InlineData("{\"waiting\": 7}")]
    public void AShelfThatWillNotReadIsEmpty(string text) =>
        Assert.Empty(NewsletterShelfCodec.Decode(text).Waiting);

    // On the page a newsletter is a story in its own section: its title, who sent it and when, and its paragraphs.
    [Fact]
    public void ANewsletterPrintsAsAStoryInTheNewslettersSection()
    {
        var article = NewsletterShelf.AsArticle(Letter("a1"));

        Assert.Equal(NewsletterShelf.Section, article.Section);
        Assert.Equal("The weekly almanac", article.Title);
        Assert.StartsWith("From The Almanac", article.Byline);
        Assert.Equal(["First paragraph.", "Second paragraph."], article.Body.OfType<TextBlock>().Select(block => block.Text));
    }
}
