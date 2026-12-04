namespace Constitution.Domain.Recipes.Links;

/// <summary>
/// Where the recipe page and its sign-in may navigate: NYT's own pages over https, nothing else. A redirect off the site, or a link
/// on the page that goes elsewhere, is not followed in the view that holds the owner's session.
/// </summary>
public static class NytHosts
{
    private const string Site = "nytimes.com";

    public static bool Allows(Uri address)
    {
        if (address.Scheme != Uri.UriSchemeHttps)
        {
            return false;
        }

        var host = address.Host.ToLowerInvariant();
        return host == Site || host.EndsWith("." + Site, StringComparison.Ordinal);
    }
}
