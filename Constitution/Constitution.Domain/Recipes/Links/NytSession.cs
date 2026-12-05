namespace Constitution.Domain.Recipes.Links;

/// <summary>Whether the web view's cookie jar holds an NYT session, read from the <c>Cookie</c> header the jar returns.</summary>
public static class NytSession
{
    private const string Name = "NYT-S";

    public static bool IsSignedIn(string? cookieHeader)
    {
        foreach (var part in (cookieHeader ?? string.Empty).Split(';'))
        {
            var pair = part.Trim();
            var equals = pair.IndexOf('=');
            if (equals > 0 && pair[..equals] == Name && equals < pair.Length - 1)
            {
                return true;
            }
        }

        return false;
    }
}
