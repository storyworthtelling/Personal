using Constitution.Domain.Recipes.Links;
using Xunit;

namespace Constitution.Tests.RecipeLinks;

public class RecipePageReaderTests
{
    private static string Page(string json) =>
        $"<html><head><title>Sample Soup</title><script type=\"application/ld+json\">{json}</script></head><body></body></html>";

    private const string Soup = """
        {"@context":"https://schema.org","@type":"Recipe","name":"Sample Soup",
         "recipeYield":"4 servings",
         "recipeIngredient":["2 tablespoons olive oil","1 onion, chopped","  ","4 cups broth"],
         "recipeInstructions":[
           {"@type":"HowToStep","text":"Heat the oil."},
           {"@type":"HowToStep","text":"Add the onion and cook 5 minutes."}]}
        """;

    [Fact]
    public void ReadsTheTitleIngredientsAndSteps()
    {
        var read = RecipePageReader.Read(Page(Soup));

        Assert.Null(read.Sentence);
        Assert.Equal("Sample Soup", read.Payload!.Title);
        Assert.Equal(["2 tablespoons olive oil", "1 onion, chopped", "4 cups broth"], read.Payload.Ingredients);
        Assert.Equal(["Heat the oil.", "Add the onion and cook 5 minutes."], read.Payload.Steps);
    }

    [Fact]
    public void ReadsTheRecipeOutOfAGraph()
    {
        var json = "{\"@context\":\"https://schema.org\",\"@graph\":[{\"@type\":\"WebPage\",\"name\":\"x\"},"
                   + "{\"@type\":[\"Recipe\"],\"name\":\"Graph Soup\",\"recipeIngredient\":[\"1 egg\"],\"recipeInstructions\":\"Boil it.\"}]}";

        var read = RecipePageReader.Read(Page(json));

        Assert.Equal("Graph Soup", read.Payload!.Title);
        Assert.Equal(["Boil it."], read.Payload.Steps);
    }

    [Fact]
    public void ReadsARecipeInAnArrayOfBlocks()
    {
        var json = "[{\"@type\":\"BreadcrumbList\"}," + Soup + "]";

        Assert.Equal("Sample Soup", RecipePageReader.Read(Page(json)).Payload!.Title);
    }

    [Fact]
    public void FlattensSectionedInstructions()
    {
        var json = """
            {"@type":"Recipe","name":"Two Parts","recipeIngredient":["1 egg"],
             "recipeInstructions":[{"@type":"HowToSection","name":"Sauce","itemListElement":[
               {"@type":"HowToStep","text":"Whisk."},{"@type":"HowToStep","text":"Heat."}]},
               "Serve."]}
            """;

        Assert.Equal(["Whisk.", "Heat.", "Serve."], RecipePageReader.Read(Page(json)).Payload!.Steps);
    }

    [Fact]
    public void DecodesEntitiesAndStripsMarkupInLines()
    {
        var json = """
            {"@type":"Recipe","name":"Tom &amp; Jerry's","recipeIngredient":["1 cup milk &amp; cream","2 <b>eggs</b>"],"recipeInstructions":["Stir&nbsp;well."]}
            """;

        var read = RecipePageReader.Read(Page(json));

        Assert.Equal("Tom & Jerry's", read.Payload!.Title);
        Assert.Equal(["1 cup milk & cream", "2 eggs"], read.Payload.Ingredients);
        Assert.Equal(["Stir well."], read.Payload.Steps);
    }

    [Fact]
    public void ASecondBlockThatIsNotJsonDoesNotHideTheRecipe()
    {
        var html = "<script type=\"application/ld+json\">{ not json</script>" + Page(Soup);

        Assert.Equal("Sample Soup", RecipePageReader.Read(html).Payload!.Title);
    }

    [Fact]
    public void AMissingRecipeSaysSoWithoutQuotingThePage()
    {
        var read = RecipePageReader.Read("<html><body>Log in to see this recipe. Secret words.</body></html>");

        Assert.Null(read.Payload);
        Assert.DoesNotContain("Secret", read.Sentence);
        Assert.False(string.IsNullOrWhiteSpace(read.Sentence));
    }

    [Fact]
    public void ARecipeWithNothingToCookIsRefused()
    {
        var read = RecipePageReader.Read(Page("{\"@type\":\"Recipe\",\"name\":\"Empty\"}"));

        Assert.Null(read.Payload);
    }

    [Fact]
    public void ALoginWallIsToldApartFromAPageWithNoRecipe()
    {
        var read = RecipePageReader.Read("<html><body><p>Thank you for your patience while we verify access.</p></body></html>");

        Assert.Equal(RecipePageReader.NotSignedInSentence, read.Sentence);
    }
}
