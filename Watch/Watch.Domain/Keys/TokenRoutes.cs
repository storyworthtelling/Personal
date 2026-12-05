namespace Watch.Domain.Keys;

/// <summary>A route the token source answered by, how it went, and how many times it has gone this way in this process.</summary>
public sealed record TokenRouteSeen(TokenFrom From, TokenTrouble Trouble, int Count);

/// <summary>A token Drive refused and the source let go, by where it was held, and how many times this process.</summary>
public sealed record TokenLetGo(TokenFrom From, int Count);

/// <summary>
/// The sign-in observed in use, with no adb (P14 C4, the owner's request): every answer of the token source by its route (the
/// watch's own account, the phone's handover, or neither) and what stood in the way (a consent screen on the watch, no account,
/// no phone …), and each token Drive refused that was let go. Each outcome is said the first time it happens in the process,
/// then at 10, 100, 1000 …, with its count, so the log isn't flooded. Only routes and outcomes: never a token or an account.
/// </summary>
public sealed class TokenRoutes(Action<TokenRouteSeen> route, Action<TokenLetGo> letGo)
{
    private readonly Lock gate = new();
    private readonly Dictionary<(TokenFrom, TokenTrouble), int> routes = [];
    private readonly Dictionary<TokenFrom, int> refused = [];

    /// <summary>Whether a count is worth saying: the first, then each power of ten.</summary>
    public static bool Worth(int count)
    {
        if (count < 1)
        {
            return false;
        }
        while (count % 10 == 0)
        {
            count /= 10;
        }
        return count == 1;
    }

    public void Answered(WatchTokenAnswer answer)
    {
        int count;
        lock (gate)
        {
            var key = (answer.From, answer.Trouble);
            count = routes[key] = routes.GetValueOrDefault(key) + 1;
        }
        if (Worth(count))
        {
            route(new TokenRouteSeen(answer.From, answer.Trouble, count));
        }
    }

    public void Refused(TokenFrom from)
    {
        int count;
        lock (gate)
        {
            count = refused[from] = refused.GetValueOrDefault(from) + 1;
        }
        if (Worth(count))
        {
            letGo(new TokenLetGo(from, count));
        }
    }
}
