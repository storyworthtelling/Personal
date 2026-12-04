namespace Foreword.Domain.Brief;

/// <summary>What a morning's reading says about the NYT sign-in.</summary>
public enum NytSessionVerdict
{
    /// <summary>No article was read, so the morning says nothing either way.</summary>
    Unknown,

    SignedIn,

    /// <summary>Most of the articles stopped at NYT's notice, so the session has probably lapsed.</summary>
    NeedsSignIn,
}

/// <summary>
/// Whether the stored NYT session is still working, judged from how the day's articles came back. An article that ends in NYT's
/// notice after the page has had its full time to finish was read as someone not signed in. One or two odd ones are a slow page,
/// so the session is only called lapsed when at least two were cut and they are half or more of what was read. A later clean
/// morning says signed in again, which is how the nudge clears itself.
/// </summary>
public static class NytSessionWatch
{
    public const int LeastCut = 2;

    public static NytSessionVerdict Decide(int read, int cut)
    {
        if (read <= 0)
        {
            return NytSessionVerdict.Unknown;
        }

        return cut >= LeastCut && cut * 2 >= read ? NytSessionVerdict.NeedsSignIn : NytSessionVerdict.SignedIn;
    }
}
