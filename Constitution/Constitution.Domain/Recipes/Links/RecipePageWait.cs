namespace Constitution.Domain.Recipes.Links;

/// <summary>
/// Whether a recipe page the web view has loaded holds the recipe yet. The page describes its recipe in data the page itself may only
/// fill in once its script has run and the account has been checked, so the page is read again until a recipe is there, and taken as
/// it is when the time runs out so the reader can say what it found.
/// </summary>
public static class RecipePageWait
{
    public enum Verdict { Wait, Ready, GiveUp }

    public static readonly TimeSpan Patience = TimeSpan.FromSeconds(20);

    public static Verdict Decide(string html, TimeSpan elapsed)
    {
        if (RecipePageReader.Read(html).Payload is not null)
        {
            return Verdict.Ready;
        }

        return elapsed >= Patience ? Verdict.GiveUp : Verdict.Wait;
    }
}
