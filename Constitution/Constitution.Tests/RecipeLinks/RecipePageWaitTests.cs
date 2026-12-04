using Constitution.Domain.Recipes.Links;
using Xunit;

namespace Constitution.Tests.RecipeLinks;

public class RecipePageWaitTests
{
    private const string WithRecipe =
        "<script type=\"application/ld+json\">{\"@type\":\"Recipe\",\"name\":\"Sample Soup\",\"recipeIngredient\":[\"1 onion\"],\"recipeInstructions\":\"Boil.\"}</script>";

    [Fact]
    public void ThePageIsReadyOnceItHoldsARecipe() =>
        Assert.Equal(RecipePageWait.Verdict.Ready, RecipePageWait.Decide(WithRecipe, TimeSpan.FromSeconds(1)));

    [Fact]
    public void ThePageWaitsWhileItHoldsNone() =>
        Assert.Equal(RecipePageWait.Verdict.Wait, RecipePageWait.Decide("<html>Loading</html>", TimeSpan.FromSeconds(5)));

    [Fact]
    public void ThePageIsTakenAsItIsWhenThePatienceRunsOut() =>
        Assert.Equal(RecipePageWait.Verdict.GiveUp, RecipePageWait.Decide("<html>Loading</html>", RecipePageWait.Patience));

    [Fact]
    public void ARecipeWinsEvenAtTheLastMoment() =>
        Assert.Equal(RecipePageWait.Verdict.Ready, RecipePageWait.Decide(WithRecipe, RecipePageWait.Patience));
}

public class NytSessionTests
{
    [Fact]
    public void FindsTheSessionInTheCookieJar() =>
        Assert.True(NytSession.IsSignedIn("nyt-a=x; NYT-S=abc123; other=y"));

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("nyt-a=x; other=y")]
    [InlineData("NYT-S=")]
    [InlineData("xNYT-S=abc")]
    public void NoSessionMeansNotSignedIn(string? jar) =>
        Assert.False(NytSession.IsSignedIn(jar));
}

public class RecipePasteTextTests
{
    [Fact]
    public void EverySentenceFollowsTheHouseStyle()
    {
        foreach (var text in RecipePasteText.All)
        {
            Assert.DoesNotContain('\'', text);
            Assert.DoesNotContain("please", text, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain(text, char.IsDigit);
        }
    }

    [Fact]
    public void TheSignedOutSentenceOffersTheSignInInPlace() =>
        Assert.DoesNotContain("Settings", RecipePageReader.NotSignedInSentence);
}
