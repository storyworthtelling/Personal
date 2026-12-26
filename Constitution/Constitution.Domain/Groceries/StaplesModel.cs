using Constitution.Domain.Documents;
using Constitution.Domain.Meals.Pipeline;
using Constitution.Domain.Recipes;
using Storyworthtelling.Time;

namespace Constitution.Domain.Groceries;

/// <summary>One staple on the page. <see cref="Item"/> is what is kept; <see cref="Name"/> is how it is written.</summary>
public sealed record StapleRow(Staple Item, string Name, bool Needed);

public sealed record StapleSection(string Label, IReadOnlyList<StapleRow> Rows);

/// <summary>The Staples side of the Meals tab (D184): the things the household always keeps, by store aisle, each ticked when it is time to restock.</summary>
public sealed record StaplesModel(IReadOnlyList<StapleSection> Sections, string? Line, string? Empty)
{
    public const string EmptySentence = "Nothing here yet. Add what you always keep, then check one when it’s time to restock.";

    public static StaplesModel Build(Pantry pantry)
    {
        ArgumentNullException.ThrowIfNull(pantry);
        var standing = pantry.Standing;
        if (standing.Count == 0)
        {
            return new StaplesModel([], null, EmptySentence);
        }

        var sections = Aisles.All
            .Select(aisle => new StapleSection(
                Aisles.Label(aisle),
                standing.Where(item => item.Aisle == aisle).Select(item => new StapleRow(item, PageText.Capitalise(item.Name), item.NeedMore)).ToList()))
            .Where(section => section.Rows.Count > 0)
            .ToList();
        return new StaplesModel(sections, LineFor(standing.Count(item => item.NeedMore)), null);
    }

    private static string LineFor(int needed) => needed == 0 ? "Nothing to buy yet." : Quantities.Number(needed) + " to buy on the next list";
}

/// <summary>The words the staples' cards use.</summary>
public static class StapleWords
{
    public const string AddTitle = "Add staples";
    public const string AddHint = "Flour, soy sauce, coffee";
    public const string AddHelp = "One or several, with commas between.";
    public const string SuggestedHeading = "In several of your recipes";
    public const string RenameTitle = "Change the name";
    public const string RenameAction = "Change";
    public const string MoveTitle = "Move to another aisle";
    public const string RemoveTitle = "Remove from staples";
    public const string RemoveDetail = "Undo from the dog-ear";
    public const string AlreadyKept = "That one is already on the list.";
    public const string HoldLabel = "Change this staple";
    public const string NeedsAName = "A staple needs a name.";
    public const string NotKept = "That change couldn’t be kept, so the staples were left as they were.";
    public const string Needed = "On the next list";
    public const string NotNeeded = "Not needed";

    public static string AddAction(int count) => count == 0 ? "Add" : "Add " + Quantities.Number(count);

    public static string NowIn(Aisle aisle) => Aisles.Label(aisle) + " now";

    public static string Recipes(int count) => Quantities.Count(count, "recipe");
}

/// <summary>What was typed, or written on the meal sheet's blank line, as names: split at commas and line ends, each ingredient once.</summary>
public static class StapleEntry
{
    public static IReadOnlyList<string> Read(string? text) =>
        (text ?? string.Empty)
            .Split([',', '\n', '\r'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(name => name.Length > Staple.MaxNameLength ? name[..Staple.MaxNameLength].TrimEnd() : name)
            .DistinctBy(IngredientNames.Key, StringComparer.Ordinal)
            .ToList();
}

/// <summary>An ingredient worth keeping, and how many cards in the box use it.</summary>
public sealed record StapleSuggestion(string Name, int Recipes);

/// <summary>The ingredients several cards share and nobody keeps yet, so the first list is quick to fill. Meat and fish are bought for a dinner, never kept.</summary>
public static class StapleSuggestions
{
    public const int FewestRecipes = 3;
    public const int Most = 8;

    public static IReadOnlyList<StapleSuggestion> From(IReadOnlyList<Recipe> cards, Pantry pantry)
    {
        ArgumentNullException.ThrowIfNull(cards);
        ArgumentNullException.ThrowIfNull(pantry);
        return cards
            .SelectMany(card => card.Ingredients.Select(item => item.Name).Where(name => name.Length <= Staple.MaxNameLength).DistinctBy(IngredientNames.Key, StringComparer.Ordinal))
            .GroupBy(IngredientNames.Key, StringComparer.Ordinal)
            .Where(group => group.Count() >= FewestRecipes && pantry.Find(group.First()) is not { Standing: true } && Aisles.Of(group.First()) != Aisle.MeatAndFish)
            .OrderByDescending(group => group.Count())
            .ThenBy(group => group.Key, StringComparer.Ordinal)
            .Take(Most)
            .Select(group => new StapleSuggestion(PageText.Capitalise(group.First()), group.Count()))
            .ToList();
    }
}

/// <summary>
/// Where the staples are kept. Each change answers null when it was kept, or the sentence that says why not. Names match however they are spelled
/// (<see cref="IngredientNames.Key"/>).
/// </summary>
public interface IStapleBook
{
    MealPantryRead Read();

    string? Add(IReadOnlyList<string> names);

    string? Need(IReadOnlyList<string> names, bool needed);

    string? Rename(string name, string to);

    string? Move(string name, Aisle aisle);

    string? Remove(string name);

    string? PutBack(Staple staple);
}
