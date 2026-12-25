namespace Storyworthtelling.Updates;

/// <summary>
/// How long Hardcover's custodian holds a new build after it was published (H24): seven days for Hardcover,
/// which is the one app that can hold the next build to a rule, and nothing for any other app, Flyleaf included.
/// Flyleaf's own 72-hour wait (<see cref="SelfUpdateCoolOff"/>) stays while Flyleaf is the custodian, until release 3.
/// </summary>
public static class SelfUpdateHold
{
    public static readonly TimeSpan HardcoverWait = TimeSpan.FromDays(7);

    public static TimeSpan For(string package) =>
        string.Equals(package, SuiteApps.HardcoverPackage, StringComparison.Ordinal) ? HardcoverWait : TimeSpan.Zero;

    public static CoolOffVerdict Decide(string package, DateTimeOffset? publishedAt, DateTimeOffset now)
    {
        var wait = For(package);
        if (wait == TimeSpan.Zero)
        {
            return new CoolOffVerdict(false, null);
        }
        if (publishedAt is not { } published)
        {
            return new CoolOffVerdict(true, null);
        }
        var until = published + wait;
        return now >= until ? new CoolOffVerdict(false, null) : new CoolOffVerdict(true, until);
    }
}
