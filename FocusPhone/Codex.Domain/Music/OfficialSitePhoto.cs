using System.Net;
using System.Text.RegularExpressions;

namespace Codex.Domain.Music;

/// <summary>
/// The picture an artist's own site offers for itself when it is shared: its Open Graph image, else its Twitter
/// card's. That is the photo a band chooses to be seen by, which is why the site comes first (owner's ruling).
/// </summary>
public static partial class OfficialSitePhoto
{
    private static readonly string[] Wanted = ["og:image:secure_url", "og:image", "twitter:image", "twitter:image:src"]; // not copy: meta names

    /// <summary>The picture's address, absolute, or null when the page offers none worth fetching.</summary>
    public static Uri? ImageIn(string html, Uri page)
    {
        var offered = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (Match tag in MetaTag().Matches(html))
        {
            string? name = null;
            string? content = null;
            foreach (Match attribute in Attribute().Matches(tag.Value))
            {
                var key = attribute.Groups["key"].Value;
                var value = attribute.Groups["value"].Value;
                if (key.Equals("property", StringComparison.OrdinalIgnoreCase) || key.Equals("name", StringComparison.OrdinalIgnoreCase))
                {
                    name = value;
                }
                else if (key.Equals("content", StringComparison.OrdinalIgnoreCase))
                {
                    content = value;
                }
            }

            if (name is not null && content is not null)
            {
                offered.TryAdd(name.Trim(), WebUtility.HtmlDecode(content).Trim());
            }
        }

        foreach (var name in Wanted)
        {
            if (offered.TryGetValue(name, out var address) && Usable(address, page) is { } image)
            {
                return image;
            }
        }

        return null;
    }

    private static Uri? Usable(string address, Uri page)
    {
        if (address.Length == 0 || !Uri.TryCreate(page, address, out var image)
            || (image.Scheme != Uri.UriSchemeHttps && image.Scheme != Uri.UriSchemeHttp))
        {
            return null;
        }

        // A drawn logo is never a photo of them.
        return image.AbsolutePath.EndsWith(".svg", StringComparison.OrdinalIgnoreCase) ? null : image;
    }

    [GeneratedRegex("<meta\\b[^>]*>", RegexOptions.IgnoreCase)]
    private static partial Regex MetaTag();

    [GeneratedRegex("(?<key>[a-zA-Z:-]+)\\s*=\\s*(?:\"(?<value>[^\"]*)\"|'(?<value>[^']*)')")]
    private static partial Regex Attribute();
}
