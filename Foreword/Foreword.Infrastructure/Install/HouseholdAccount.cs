using Storyworthtelling.Voice;

namespace Foreword.Infrastructure.Install;

/// <summary>
/// The account the household belongs to, as this phone knows it: the one that owns the vault file in Drive, the same
/// answer every other app goes by. The stamp inside an old vault is only a hint to who else it may be, since nothing
/// writes one any more.
/// </summary>
public static class HouseholdAccount
{
    /// <param name="ownership">Whose the vault file is, or None when Drive didn't say.</param>
    /// <param name="account">The account signed in on this phone.</param>
    /// <param name="stamped">The owner an old vault names, or nothing.</param>
    /// <param name="known">What this phone knew before, or nothing.</param>
    public static string After(DriveFileOwnership ownership, string account, string stamped, string known)
    {
        var me = account.Trim();
        var said = string.IsNullOrWhiteSpace(stamped) ? known.Trim() : stamped.Trim();
        if (me.Length == 0)
        {
            return said;
        }

        return ownership switch
        {
            DriveFileOwnership.Owned => me,
            DriveFileOwnership.Shared => new[] { stamped.Trim(), known.Trim() }
                .FirstOrDefault(other => other.Length > 0 && !string.Equals(other, me, StringComparison.OrdinalIgnoreCase)) ?? string.Empty,
            _ => said,
        };
    }
}
