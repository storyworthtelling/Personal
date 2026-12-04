namespace Storyworthtelling.Updates;

/// <summary>Whether a build of the installer must keep waiting, and until when (null: no date can be given).</summary>
public sealed record CoolOffVerdict(bool Waits, DateTimeOffset? Until);

/// <summary>
/// A new build of the app that enforces the rules waits before it is installed (owner's ruling, Dec 2026). The
/// installed build is the only thing that can hold the next one to a rule, so a change that loosened every guard
/// would otherwise take effect on the next install; with the wait, it takes effect three days after it was
/// published, which is time to read what changed. Other apps are not held.
/// </summary>
public static class SelfUpdateCoolOff
{
    public static readonly TimeSpan Wait = TimeSpan.FromHours(72);

    public static CoolOffVerdict Decide(
        string candidatePackage, string installerPackage, DateTimeOffset? publishedAt, DateTimeOffset now)
    {
        if (!string.Equals(candidatePackage, installerPackage, StringComparison.Ordinal))
        {
            return new CoolOffVerdict(false, null);
        }

        if (publishedAt is not { } published)
        {
            return new CoolOffVerdict(true, null);
        }

        var until = published + Wait;
        return now >= until ? new CoolOffVerdict(false, null) : new CoolOffVerdict(true, until);
    }
}
