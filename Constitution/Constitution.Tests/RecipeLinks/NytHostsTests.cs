using Constitution.Domain.Recipes.Links;
using Xunit;

namespace Constitution.Tests.RecipeLinks;

public sealed class NytHostsTests
{
    [Theory]
    [InlineData("https://cooking.nytimes.com/recipes/1234-apple-crisp")]
    [InlineData("https://myaccount.nytimes.com/auth/login")]
    [InlineData("https://www.nytimes.com/")]
    [InlineData("https://nytimes.com/")]
    public void NytPagesStayInTheView(string address)
    {
        Assert.True(NytHosts.Allows(new Uri(address)));
    }

    [Theory]
    [InlineData("http://cooking.nytimes.com/recipes/1234")]
    [InlineData("https://nytimes.com.example.com/")]
    [InlineData("https://examplenytimes.com/")]
    [InlineData("https://example.com/nytimes.com")]
    [InlineData("intent://cooking.nytimes.com/")]
    [InlineData("https://accounts.example.com/signin")]
    public void EverythingElseLeavesNothingFollowed(string address)
    {
        Assert.False(NytHosts.Allows(new Uri(address)));
    }
}
