using Constitution.Domain.Recipes.Links;
using Xunit;

namespace Constitution.Tests.RecipeLinks;

public class RecipeLinkTests
{
    [Fact]
    public void ReadsABareRecipeAddress()
    {
        var read = RecipeLink.Read("https://cooking.nytimes.com/recipes/1000001-sample-soup");

        Assert.Equal("https://cooking.nytimes.com/recipes/1000001-sample-soup", read.Address);
        Assert.Null(read.Sentence);
    }

    [Fact]
    public void FindsTheAddressInWhatTheShareButtonSends()
    {
        var read = RecipeLink.Read("Sample Soup https://cooking.nytimes.com/recipes/1000001-sample-soup?smid=ck-recipe-iOS-share\nfrom NYT Cooking");

        Assert.Equal("https://cooking.nytimes.com/recipes/1000001-sample-soup", read.Address);
    }

    [Fact]
    public void DropsTheTrackingAndTheFragment()
    {
        var read = RecipeLink.Read("https://cooking.nytimes.com/recipes/1000001-sample-soup?smid=x&utm=y#notes");

        Assert.Equal("https://cooking.nytimes.com/recipes/1000001-sample-soup", read.Address);
    }

    [Theory]
    [InlineData("")]
    [InlineData(null)]
    [InlineData("soup")]
    [InlineData("https://example.com/recipes/1-soup")]
    [InlineData("https://cooking.nytimes.com/")]
    [InlineData("https://cooking.nytimes.com/recipes/")]
    [InlineData("https://cooking.nytimes.com/recipes/abc-soup")]
    [InlineData("http://cooking.nytimes.com/recipes/1000001-sample-soup")]
    [InlineData("https://cooking.nytimes.com.example.net/recipes/1000001-sample-soup")]
    [InlineData("https://evil.example/?u=https://cooking.nytimes.com/recipes/1000001-x")]
    public void RefusesAnythingThatIsNotOneCookingRecipe(string? text)
    {
        var read = RecipeLink.Read(text);

        Assert.Null(read.Address);
        Assert.False(string.IsNullOrWhiteSpace(read.Sentence));
    }
}
