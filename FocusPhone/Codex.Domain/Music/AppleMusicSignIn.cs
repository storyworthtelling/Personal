namespace Codex.Domain.Music;

/// <summary>
/// Apple Music's sign-in, on Apple's own pages in a window over Score's. The window may go to Apple and nowhere else.
/// </summary>
public static class AppleMusicSignIn
{
    /// <summary>
    /// The address Score's player page answers at. Apple's player needs a page with a secure address, and Android keeps
    /// this host for an app's own files: nothing at it is ever fetched, the app hands the page over itself.
    /// </summary>
    public const string PageOrigin = "https://appassets.androidplatform.net"; // not copy: an address

    public const string PageUrl = PageOrigin + "/score/apple-music.html"; // not copy: an address

    /// <summary>
    /// Run in Apple's window until it closes. Apple hands the token to the page that opened the window, and a web view
    /// can lose the link between two windows. Where it has, this stands in for that page and keeps what is said to it;
    /// what it returns is a list of those, empty while there is nothing.
    /// </summary>
    public const string ListenAtWindow = """
        (function () {
          if (!window.opener && !window.scoreHeard) {
            var heard = [];
            window.scoreHeard = heard;
            window.opener = { closed: false, postMessage: function (said) { heard.push(typeof said === 'string' ? said : JSON.stringify(said)); } };
          }
          return window.scoreHeard ? window.scoreHeard.splice(0) : [];
        })()
        """; // not copy: a script

    /// <summary>Whether Apple's window may go there: Apple's own sites over https, on the usual port.</summary>
    public static bool Allows(string? address) =>
        Uri.TryCreate(address, UriKind.Absolute, out var url)
        && url.Scheme == Uri.UriSchemeHttps
        && url.IsDefaultPort
        && url.UserInfo.Length == 0
        && (url.Host.Equals("apple.com", StringComparison.OrdinalIgnoreCase) // not copy: a host
            || url.Host.EndsWith(".apple.com", StringComparison.OrdinalIgnoreCase)); // not copy: a host

    /// <summary>The token in what <see cref="ListenAtWindow"/> returned, as the web view writes it; null with none.</summary>
    public static string? TokenHeard(string? returned)
    {
        if (string.IsNullOrEmpty(returned))
        {
            return null;
        }

        try
        {
            var said = System.Text.Json.JsonSerializer.Deserialize<List<string>>(returned) ?? [];
            return said.Select(AppleMusicWire.AuthorizedToken).FirstOrDefault(token => token is not null);
        }
        catch (System.Text.Json.JsonException)
        {
            return null;
        }
    }
}
