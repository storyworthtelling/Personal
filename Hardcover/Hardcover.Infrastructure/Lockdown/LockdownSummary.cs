using Hardcover.Domain.Unlock;
using Hardcover.Infrastructure.Apps;
using Storyworthtelling.Lockdown;
using Storyworthtelling.Time;

namespace Hardcover.Infrastructure.Lockdown;

/// <summary>
/// What the read-only Admin screen says Hardcover read from the lockdown file (plan §5.4): counts and the Admin
/// delay, in words. It names no package, site or account id, so it is safe on a screen and in the log.
/// </summary>
public static class LockdownSummary
{
    public static string Words(LockdownSnapshot snapshot)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        var ratings = snapshot.PlayRatings is { } json ? RatingBookCodec.Decode(json.GetRawText()).Entries.Count : 0;
        var delay = snapshot.UnlockDelay ?? UnlockStateMachine.DefaultUnlockDelay;
        return string.Join(", ",
                   Quantities.Count(snapshot.ApprovedApps.Count, "approved app"),
                   Quantities.Count(snapshot.SuspendedApps.Count, "suspended app"),
                   Quantities.Count(snapshot.SignInSites.Count, "sign-in site"),
                   Quantities.Count(snapshot.ResetProtectionAccounts.Count, "reset-protection account"),
                   "ratings for " + Quantities.Count(ratings, "app"))
               + $". Admin mode waits {UnlockDelayText.Format(delay)}.";
    }
}
