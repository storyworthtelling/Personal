using Watch.Domain.Wave;

namespace Watch.Tests.Wave;

public class BrowsePagesTests
{
    [Fact]
    public void APageIsFoundByItsName()
    {
        var pages = new BrowsePages<string>();
        pages.Keep("a1", "Albums");

        Assert.Equal("Albums", pages.Find("a1"));
        Assert.Null(pages.Find("a2"));
    }

    [Fact]
    public void AForgottenPageIsGone()
    {
        var pages = new BrowsePages<string>();
        pages.Keep("a1", "Albums");

        pages.Forget("a1");

        Assert.Null(pages.Find("a1"));
        Assert.Equal(0, pages.Count);
    }

    [Fact]
    public void TheOldestGoesPastTheCap()
    {
        // Fix round, finding 13: a screen the system ends without finishing never forgets its page, so the pages are capped.
        var pages = new BrowsePages<string>();
        for (var page = 0; page < BrowsePages<string>.Most + 5; page++)
        {
            pages.Keep($"p{page}", $"page {page}");
        }

        Assert.Equal(BrowsePages<string>.Most, pages.Count);
        Assert.Null(pages.Find("p4"));
        Assert.Equal("page 5", pages.Find("p5"));
        Assert.Equal($"page {BrowsePages<string>.Most + 4}", pages.Find($"p{BrowsePages<string>.Most + 4}"));
    }

    [Fact]
    public void TheCapIsDeeperThanAnyoneBrowses()
    {
        Assert.InRange(BrowsePages<string>.Most, 16, 64);
    }

    [Fact]
    public void KeepingAgainMakesItTheNewest()
    {
        var pages = new BrowsePages<string>();
        pages.Keep("first", "Albums");
        for (var page = 1; page < BrowsePages<string>.Most; page++)
        {
            pages.Keep($"p{page}", "page");
        }

        pages.Keep("first", "Albums again");
        pages.Keep("one more", "page");

        Assert.Equal("Albums again", pages.Find("first"));
        Assert.Null(pages.Find("p1"));
    }
}
