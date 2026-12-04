namespace Constitution.Domain.Recipes.Links;

/// <summary>The words of reading a recipe from a link, written once.</summary>
public static class RecipePasteText
{
    public const string CopyFirstSentence = "Copy the recipe’s link from NYT Cooking first, then tap Paste a link again.";

    public const string ReadingSentence = "Reading the recipe.";

    /// <summary>Leads the plain reason the page couldn’t be reached (no network, a refused connection), which follows it.</summary>
    public const string NotReadPrefix = "The page wasn’t read: ";

    public const string SignInHeading = "Sign in to NYT.";

    public const string SignInNote = "Sign in the way you do on nytimes.com. Google sign-in doesn’t work in this window, so use your email and password, or Apple.";

    public const string SignedInAction = "I’m signed in";

    public const string NotNowAction = "Not now";

    public const string NotYetSentence = "No NYT sign-in found yet. Finish signing in, then tap again.";

    public static IReadOnlyList<string> All { get; } =
    [
        CopyFirstSentence, ReadingSentence, NotReadPrefix, SignInHeading, SignInNote, SignedInAction, NotNowAction, NotYetSentence,
        RecipePageReader.NotSignedInSentence, RecipePageReader.NoRecipeSentence, RecipePageReader.TooLongSentence, RecipeLink.NoLinkSentence,
    ];
}
