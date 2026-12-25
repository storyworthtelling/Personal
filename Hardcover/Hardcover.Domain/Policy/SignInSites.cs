namespace Hardcover.Domain.Policy;

/// <summary>
/// The sign-in sites the owner adds to Admin-mode Chrome's allowlist (Admin mode → Sign-in sites…).
///
/// <para>Connecting a bank through Plaid sends Chrome to the bank's own sign-in page, and a bank or a
/// lender may also show its own human check. Under <c>URLBlocklist "*"</c> each of those hosts is refused
/// unless it is listed, and which banks the household uses is never written in code: the repository is
/// public, and a list of the owner's lenders is the kind of fact it must not carry. So the built-in list
/// (<see cref="PolicyContext.LoginBrowserUrlAllowlist"/>) holds only what is the same for everyone, and the
/// owner types the rest on the phone, where it stays.</para>
///
/// <para>Only a site may be typed, never a pattern: a wildcard or a bare top-level domain would turn the
/// sign-in browser into an open one. A pasted address keeps only its host, and a site covers its
/// subdomains (Chrome's rule), so "examplebank.com" also allows "login.examplebank.com".</para>
/// </summary>
public static class SignInSites
{
    public sealed record Reading(IReadOnlyList<string> Sites, string? Problem);

    private static readonly char[] Separators = [',', ';', ' ', '\n', '\r', '\t'];

    /// <summary>What the owner typed, as sites, or why it was refused. A refusal keeps nothing, so a
    /// typo never half-saves a list, and it never repeats what was typed.</summary>
    public static Reading Read(string? typed)
    {
        var sites = new List<string>();
        foreach (var part in (typed ?? string.Empty).Split(Separators, StringSplitOptions.RemoveEmptyEntries))
        {
            var site = SiteOf(part);
            if (site is null)
            {
                return new Reading([], "Each one needs to be a site, such as example.com, with no * in it.");
            }

            if (!sites.Contains(site, StringComparer.Ordinal))
            {
                sites.Add(site);
            }
        }

        return new Reading(sites, null);
    }

    /// <summary>The built-in list with the owner's sites after it, each once. A stored site that no longer
    /// reads as one is left out rather than trusted.</summary>
    public static IReadOnlyList<string> Allowlist(IEnumerable<string>? ownersSites)
    {
        var list = PolicyContext.LoginBrowserUrlAllowlist.ToList();
        foreach (var stored in ownersSites ?? [])
        {
            var site = SiteOf(stored);
            if (site is not null && !list.Contains(site, StringComparer.Ordinal))
            {
                list.Add(site);
            }
        }

        return list;
    }

    private static string? SiteOf(string typed)
    {
        var text = typed.Trim().ToLowerInvariant();
        var scheme = text.IndexOf("://", StringComparison.Ordinal);
        if (scheme >= 0)
        {
            var name = text[..scheme];
            if (name is not ("http" or "https"))
            {
                return null;
            }

            text = text[(scheme + 3)..];
        }

        var end = text.IndexOfAny(['/', '?', '#']);
        if (end >= 0)
        {
            text = text[..end];
        }

        text = text.TrimEnd('.');
        return IsSite(text) ? text : null;
    }

    private static bool IsSite(string host)
    {
        var labels = host.Split('.');
        if (labels.Length < 2)
        {
            return false;
        }

        foreach (var label in labels)
        {
            if (label.Length is 0 or > 63 || label[0] == '-' || label[^1] == '-'
                || !label.All(c => char.IsAsciiLetterLower(c) || char.IsAsciiDigit(c) || c == '-'))
            {
                return false;
            }
        }

        var top = labels[^1];
        return top.Length >= 2 && top.All(char.IsAsciiLetterLower);
    }
}
