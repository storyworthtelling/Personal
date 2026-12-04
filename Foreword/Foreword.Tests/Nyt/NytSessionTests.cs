using Foreword.Domain.Brief;
using Foreword.Infrastructure.Nyt;
using Xunit;

namespace Foreword.Tests.Nyt;

public class NytSessionWatchTests
{
    [Fact]
    public void NothingReadSaysNothing() =>
        Assert.Equal(NytSessionVerdict.Unknown, NytSessionWatch.Decide(read: 0, cut: 0));

    [Fact]
    public void ACleanMorningIsSignedIn() =>
        Assert.Equal(NytSessionVerdict.SignedIn, NytSessionWatch.Decide(read: 8, cut: 0));

    [Fact]
    public void OneCutArticleIsNotEnoughToAsk() =>
        Assert.Equal(NytSessionVerdict.SignedIn, NytSessionWatch.Decide(read: 8, cut: 1));

    [Fact]
    public void AFewCutAmongManyIsNotEnoughToAsk() =>
        Assert.Equal(NytSessionVerdict.SignedIn, NytSessionWatch.Decide(read: 8, cut: 3));

    [Theory]
    [InlineData(8, 4)]
    [InlineData(8, 8)]
    [InlineData(2, 2)]
    public void HalfOrMoreCutIsASessionThatNeedsSigningIn(int read, int cut) =>
        Assert.Equal(NytSessionVerdict.NeedsSignIn, NytSessionWatch.Decide(read, cut));
}

public class NytCookieTests
{
    [Fact]
    public void ReadsTheSessionOutOfTheJar() =>
        Assert.Equal("abc123", NytCookie.Read("nyt-a=x; NYT-S=abc123; nyt-b=y"));

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("nyt-a=x; other=y")]
    [InlineData("NYT-S=")]
    public void NoSessionInTheJarIsNull(string? jar) =>
        Assert.Null(NytCookie.Read(jar));

    [Fact]
    public void TheSavedCookieIsSetOnlyWhenTheJarHasNone()
    {
        Assert.True(NytCookie.ShouldSeed("nyt-a=x", "saved"));
        Assert.False(NytCookie.ShouldSeed("NYT-S=fresh", "saved"));
        Assert.False(NytCookie.ShouldSeed(null, ""));
    }

    [Fact]
    public void ARefreshedSessionIsWorthSaving()
    {
        Assert.Equal("fresh", NytCookie.Refreshed("NYT-S=fresh", "saved"));
        Assert.Null(NytCookie.Refreshed("NYT-S=saved", "saved"));
        Assert.Null(NytCookie.Refreshed("nyt-a=x", "saved"));
        Assert.Equal("fresh", NytCookie.Refreshed("NYT-S=fresh", ""));
    }
}
