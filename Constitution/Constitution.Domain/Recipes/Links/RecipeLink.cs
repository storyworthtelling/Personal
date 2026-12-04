using System.Text.RegularExpressions;

namespace Constitution.Domain.Recipes.Links;

/// <summary>What pasted words came to: the one recipe address they held, or the sentence for why there is none.</summary>
public sealed record RecipeLinkRead(string? Address, string? Sentence);

/// <summary>
/// Finds the one NYT Cooking recipe address in what was pasted or shared. The Cooking app's Share button sends a few words and an
/// address together, so the address is looked for in the text rather than expected to be all of it. Only a recipe on
/// <c>cooking.nytimes.com</c> over https is taken, and only its path: the tracking in the query and the fragment are dropped, so the
/// same recipe is always the same address. The host is compared whole, so a look-alike or an address carried inside another's query is refused.
/// </summary>
public static class RecipeLink
{
    public const string NoLinkSentence = "Paste the link to a recipe from NYT Cooking.";

    private const string Host = "cooking.nytimes.com";

    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(1);

    private static readonly Regex Candidate = new(@"https?://[^\s<>""']+", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase, Timeout);

    private static readonly Regex RecipePath = new(@"^/recipes/\d+(?:-[^/]*)?$", RegexOptions.CultureInvariant, Timeout);

    public static RecipeLinkRead Read(string? text)
    {
        foreach (Match match in Candidate.Matches(text ?? string.Empty))
        {
            if (Uri.TryCreate(match.Value.TrimEnd('.', ',', ')', ';'), UriKind.Absolute, out var uri)
                && uri.Scheme == Uri.UriSchemeHttps
                && string.Equals(uri.Host, Host, StringComparison.OrdinalIgnoreCase)
                && RecipePath.IsMatch(uri.AbsolutePath))
            {
                return new RecipeLinkRead($"https://{Host}{uri.AbsolutePath}", null);
            }
        }

        return new RecipeLinkRead(null, NoLinkSentence);
    }
}
