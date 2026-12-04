namespace Foreword.Infrastructure.Nyt;

/// <summary>
/// The NYT session cookie, read out of the web view's cookie jar. The jar is where NYT refreshes the session as pages are read, so a copy
/// saved earlier must never replace what the jar already holds: it is only put there when the jar has none, and a newer value in
/// the jar is the one worth saving.
/// </summary>
public static class NytCookie
{
    public const string Name = "NYT-S";

    /// <summary>The session's value in a <c>Cookie</c> header such as the jar returns, or null when there is none.</summary>
    public static string? Read(string? header)
    {
        foreach (var part in (header ?? string.Empty).Split(';'))
        {
            var pair = part.Trim();
            var equals = pair.IndexOf('=');
            if (equals > 0
                && string.Equals(pair[..equals], Name, StringComparison.Ordinal)
                && pair[(equals + 1)..] is { Length: > 0 } value)
            {
                return value;
            }
        }

        return null;
    }

    /// <summary>Whether to put the saved cookie in the jar: only when there is one saved and the jar holds no session.</summary>
    public static bool ShouldSeed(string? jarHeader, string saved) =>
        !string.IsNullOrEmpty(saved) && Read(jarHeader) is null;

    /// <summary>The jar's session when it differs from the saved one, otherwise null.</summary>
    public static string? Refreshed(string? jarHeader, string saved) =>
        Read(jarHeader) is { } fresh && fresh != saved ? fresh : null;
}
