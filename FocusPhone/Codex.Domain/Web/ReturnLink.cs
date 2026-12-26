using System.Text.RegularExpressions;
using Codex.Domain.Policy;

namespace Codex.Domain.Web;

/// <summary>Where a return link goes. A null package is the person's choice among the apps that open it.</summary>
public sealed record ReturnAim(string Link, string? Package);

/// <summary>
/// The link a page in the restricted browser ends on to go back to the app that opened it, as a sign-in does:
/// <c>com.example.tickets://oauth?code=…</c>. Every app's is handed on (owner's ruling, Dec 2026); there is no list
/// of apps. <see cref="LinkPolicy"/> still decides which web pages may open.
///
/// <para>A link that acts on the phone (a call, a text), reaches the Play Store or another browser, or names a file or
/// script is not a return link, and stays blocked. An <c>intent:</c> link is read for its address and package only,
/// so a page can't choose the screen, the action or the extras.</para>
/// </summary>
/// <param name="Link">The address to open.</param>
/// <param name="Package">The app an <c>intent:</c> link names, the only one it may go to.</param>
public sealed partial record ReturnLink(string Link, string? Package)
{
    private static readonly HashSet<string> OtherSchemes = new(StringComparer.OrdinalIgnoreCase)
    {
        "http", "https", "ws", "wss", "ftp",
        "market", "android-app", "intent", "package",
        "googlechrome", "googlechromes",
        "file", "content", "data", "blob", "javascript", "about", "view-source", "chrome",
        "tel", "voicemail", "sip", "sms", "smsto", "mms", "mmsto", "mailto", "geo",
    };

    private static readonly HashSet<string> NeverOpened = new(StringComparer.Ordinal)
    {
        PolicyContext.PlayStorePackage, PolicyContext.SettingsPackage, PolicyContext.LoginBrowserPackage,
    };

    private static readonly string[] Answers = ["code", "error", "access_token", "id_token"];
    private static readonly string[] Questions = ["client_id", "redirect_uri"];

    /// <summary>The return link in an address, or null when it isn't one.</summary>
    public static ReturnLink? Read(string target)
    {
        ArgumentNullException.ThrowIfNull(target);
        if (Scheme().Match(target) is not { Success: true } match)
        {
            return null;
        }

        var scheme = match.Groups["scheme"].Value;
        if (string.Equals(scheme, "intent", StringComparison.OrdinalIgnoreCase))
        {
            return ReadIntent(target[(scheme.Length + 1)..]);
        }

        return OtherSchemes.Contains(scheme) ? null : new ReturnLink(target, null);
    }

    /// <summary>
    /// Where it goes among the apps that open it: the one it names, else the one that opened the page, else the only
    /// one. With several and none of those, the person picks, so a sign-in code is never given to a guess. Null when
    /// no app may take it.
    /// </summary>
    public ReturnAim? Aim(IEnumerable<string> opens, string? opener)
    {
        var apps = MayOpen(opens);
        if (Package is not null)
        {
            return apps.Contains(Package) ? new ReturnAim(Link, Package) : null;
        }

        if (opener is not null && apps.Contains(opener))
        {
            return new ReturnAim(Link, opener);
        }

        return apps.Count switch
        {
            0 => null,
            1 => new ReturnAim(Link, apps.Single()),
            _ => new ReturnAim(Link, null),
        };
    }

    /// <summary>
    /// Whether a web address could be the way back to an app that takes its answer on one of its own: it leaves the
    /// site the page opened on, or it carries a sign-in's answer. The sign-in's own pages do neither.
    /// </summary>
    public static bool IsWebReturn(string target, bool offSite)
    {
        ArgumentNullException.ThrowIfNull(target);
        if (offSite)
        {
            return true;
        }

        var names = ParameterNames(target).ToHashSet(StringComparer.OrdinalIgnoreCase);
        return Answers.Any(names.Contains) && !Questions.Any(names.Contains);
    }

    /// <summary>A web address goes back only to the app that opened the page, and only when that app opens it.</summary>
    public static ReturnAim? AimWeb(string target, bool offSite, IEnumerable<string> opens, string? opener) =>
        opener is not null && IsWebReturn(target, offSite) && MayOpen(opens).Contains(opener)
            ? new ReturnAim(target, opener)
            : null;

    private static HashSet<string> MayOpen(IEnumerable<string> opens) =>
        opens.Where(package => !NeverOpened.Contains(package)).ToHashSet(StringComparer.Ordinal);

    // intent://host/path?query#Intent;scheme=tickets;package=com.example.tickets;…;end
    private static ReturnLink? ReadIntent(string rest)
    {
        const string marker = "#Intent;";
        var at = rest.LastIndexOf(marker, StringComparison.Ordinal);
        if (at < 0)
        {
            return null;
        }

        var parts = rest[(at + marker.Length)..].Split(';');
        string? Part(string name) => parts
            .Where(part => part.StartsWith(name + "=", StringComparison.Ordinal))
            .Select(part => Uri.UnescapeDataString(part[(name.Length + 1)..]))
            .FirstOrDefault(value => value.Length > 0);

        // One level only: an intent link that holds another is refused with the other schemes.
        return Part("scheme") is { } scheme && Scheme().IsMatch(scheme + ":") && !OtherSchemes.Contains(scheme)
            ? new ReturnLink($"{scheme}:{rest[..at]}", Part("package"))
            : null;
    }

    private static IEnumerable<string> ParameterNames(string target)
    {
        var start = target.IndexOfAny(['?', '#']);
        return start < 0
            ? []
            : target[(start + 1)..].Split(['&', '#', '?'], StringSplitOptions.RemoveEmptyEntries).Select(pair => pair.Split('=')[0]);
    }

    // Android allows an underscore in a scheme, which System.Uri doesn't.
    [GeneratedRegex(@"\A(?<scheme>[A-Za-z][A-Za-z0-9+.\-_]*):")]
    private static partial Regex Scheme();
}
