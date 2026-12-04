using System.Net;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Constitution.Domain.Recipes.Links;

/// <summary>What a recipe page came to: the card's words, or the sentence for why there are none.</summary>
public sealed record RecipePageRead(RecipeReadPayload? Payload, string? Sentence);

/// <summary>
/// Reads a recipe page with code, not with a model: the page describes its recipe to search engines as schema.org
/// <c>Recipe</c> data in a <c>script type="application/ld+json"</c> block, and that block is parsed here into the three parts a card
/// is made of. The words go through <see cref="RecipeWords.Parse"/>, the bounds a typed or scanned card is held to, and into the same
/// three boxes the owner checks before keeping it. Nothing else on the page is read or kept, and a refusal never quotes it.
/// </summary>
public static class RecipePageReader
{
    public const string NotSignedInSentence = "NYT Cooking didn’t show the recipe. Check that this phone is signed in to NYT in Settings, then try the link again.";

    public const string NoRecipeSentence = "That page didn’t have a recipe on it.";

    public const string TooLongSentence = "That recipe is too long to be a card.";

    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(2);

    private static readonly Regex JsonBlock = new(
        @"<script[^>]*type\s*=\s*[""']application/ld\+json[""'][^>]*>(.*?)</script>",
        RegexOptions.CultureInvariant | RegexOptions.IgnoreCase | RegexOptions.Singleline, Timeout);

    private static readonly Regex Tags = new(@"<[^>]+>", RegexOptions.CultureInvariant, Timeout);

    private static readonly Regex Spaces = new(@"\s+", RegexOptions.CultureInvariant, Timeout);

    // not copy: phrases NYT's own page shows a reader it hasn't signed in, matched against the page
    private static readonly string[] SignedOutPhrases = ["verify access", "already a subscriber", "enable javascript"];

    public static RecipePageRead Read(string? html)
    {
        var page = html ?? string.Empty;
        foreach (Match block in JsonBlock.Matches(page))
        {
            JsonDocument document;
            try
            {
                document = JsonDocument.Parse(block.Groups[1].Value);
            }
            catch (JsonException)
            {
                continue;
            }

            using (document)
            {
                var recipe = FindRecipe(document.RootElement);
                if (recipe is { } found)
                {
                    return Shape(found);
                }
            }
        }

        var signedOut = SignedOutPhrases.Any(phrase => page.Contains(phrase, StringComparison.OrdinalIgnoreCase));
        return new RecipePageRead(null, signedOut ? NotSignedInSentence : NoRecipeSentence);
    }

    private static RecipePageRead Shape(JsonElement recipe)
    {
        var title = Clean(Text(recipe, "name"));
        var ingredients = Lines(recipe, "recipeIngredient");
        var steps = new List<string>();
        if (recipe.TryGetProperty("recipeInstructions", out var instructions))
        {
            Steps(instructions, steps);
        }

        var parsed = RecipeWords.Parse(title, JsonSerializer.Serialize(ingredients), JsonSerializer.Serialize(steps));
        if (parsed.Payload is { } payload)
        {
            return new RecipePageRead(payload, null);
        }

        return new RecipePageRead(null, parsed.RefusedField == "recipe" ? NoRecipeSentence : TooLongSentence);
    }

    private static JsonElement? FindRecipe(JsonElement node)
    {
        switch (node.ValueKind)
        {
            case JsonValueKind.Array:
                foreach (var item in node.EnumerateArray())
                {
                    if (FindRecipe(item) is { } inArray)
                    {
                        return inArray;
                    }
                }

                return null;
            case JsonValueKind.Object:
                if (IsRecipe(node))
                {
                    return node;
                }

                return node.TryGetProperty("@graph", out var graph) ? FindRecipe(graph) : null;
            default:
                return null;
        }
    }

    private static bool IsRecipe(JsonElement node)
    {
        if (!node.TryGetProperty("@type", out var type))
        {
            return false;
        }

        return type.ValueKind switch
        {
            JsonValueKind.String => type.GetString() == "Recipe",
            JsonValueKind.Array => type.EnumerateArray().Any(item => item.ValueKind == JsonValueKind.String && item.GetString() == "Recipe"),
            _ => false,
        };
    }

    private static void Steps(JsonElement node, List<string> into)
    {
        switch (node.ValueKind)
        {
            case JsonValueKind.String:
                Add(into, node.GetString());
                break;
            case JsonValueKind.Array:
                foreach (var item in node.EnumerateArray())
                {
                    Steps(item, into);
                }

                break;
            case JsonValueKind.Object:
                // A section holds its steps; a step holds its words.
                if (node.TryGetProperty("itemListElement", out var inner))
                {
                    Steps(inner, into);
                }
                else
                {
                    Add(into, Text(node, "text"));
                }

                break;
        }
    }

    private static List<string> Lines(JsonElement recipe, string property)
    {
        var lines = new List<string>();
        if (recipe.TryGetProperty(property, out var value) && value.ValueKind == JsonValueKind.Array)
        {
            foreach (var item in value.EnumerateArray().Where(item => item.ValueKind == JsonValueKind.String))
            {
                Add(lines, item.GetString());
            }
        }

        return lines;
    }

    private static string? Text(JsonElement node, string property) =>
        node.TryGetProperty(property, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;

    private static void Add(List<string> into, string? text)
    {
        var line = Clean(text);
        if (line.Length > 0)
        {
            into.Add(line);
        }
    }

    // Markup out, entities decoded, every run of white space (a non-breaking space too) one space.
    private static string Clean(string? text) =>
        Spaces.Replace(WebUtility.HtmlDecode(Tags.Replace(text ?? string.Empty, string.Empty)).Replace(' ', ' '), " ").Trim();
}
