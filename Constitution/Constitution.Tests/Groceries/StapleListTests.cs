using Constitution.Domain.Groceries;
using Constitution.Domain.Recipes;
using static Constitution.Tests.Groceries.GroceryData;

namespace Constitution.Tests.Groceries;

/// <summary>The Staples side of the Meals tab as words: aisles, the line under the header, what is typed in, and what the recipe box suggests. Invented data.</summary>
public class StapleListTests
{
    [Fact]
    public void StaplesAreListedByAisleThenByName()
    {
        var model = StaplesModel.Build(Pantry.From([Out("milk", Aisle.DairyAndEggs), OnHand("salt", Aisle.BakingAndSpices, true), OnHand("butter", Aisle.DairyAndEggs, true)]));

        Assert.Equal(["Dairy and eggs", "Baking and spices"], model.Sections.Select(section => section.Label));
        Assert.Equal(["Butter", "Milk"], model.Sections[0].Rows.Select(row => row.Name));
        Assert.Equal([false, true], model.Sections[0].Rows.Select(row => row.Needed));
        Assert.Equal("1 to buy on the next list", model.Line);
        Assert.Null(model.Empty);
    }

    [Fact]
    public void AOneOffItemIsNotAStaple()
    {
        var model = StaplesModel.Build(Pantry.From([OnHand("spaghetti", Aisle.DryGoods)]));

        Assert.Empty(model.Sections);
        Assert.Equal(StaplesModel.EmptySentence, model.Empty);
        Assert.Null(model.Line);
    }

    [Fact]
    public void NothingTickedSaysSo() =>
        Assert.Equal("Nothing to buy yet.", StaplesModel.Build(Pantry.From([OnHand("salt", Aisle.BakingAndSpices, true)])).Line);

    [Fact]
    public void SeveralAreTypedAtOnceAndEachOnlyOnce() =>
        Assert.Equal(["flour", "soy sauce", "coffee"], StapleEntry.Read(" flour, soy sauce,, coffee\nFlour "));

    [Fact]
    public void ANameTooLongToKeepIsCut() =>
        Assert.Equal(Staple.MaxNameLength, Assert.Single(StapleEntry.Read(new string('a', 300))).Length);

    [Fact]
    public void AnIngredientInSeveralRecipesIsSuggestedMostUsedFirst()
    {
        var cards = Enumerable.Range(1, 4).Select(n => Card(
            "card-" + n, "Dish " + n, 4,
            n <= 3 ? [Item("1", null, "Garlic cloves"), Item(null, null, "salt"), Item("1", "lb", "chicken thighs")]
                   : [Item("1", null, "garlic clove"), Item("1", "tbsp", "cumin")])).ToList();

        var suggested = StapleSuggestions.From(cards, Pantry.From([OnHand("salt", Aisle.BakingAndSpices, true)]));

        var only = Assert.Single(suggested);
        Assert.Equal(("Garlic cloves", 4), (only.Name, only.Recipes));
    }

    [Fact]
    public void OneRecipeThatNamesAnIngredientTwiceCountsOnce()
    {
        var card = Card("twice", "Twice", 4, Item("1", null, "garlic"), Item("2", null, "garlic"), Item("3", null, "garlic"));

        Assert.Empty(StapleSuggestions.From([card], Pantry.Empty));
    }
}
