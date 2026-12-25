namespace Hardcover.Domain.Policy;

/// <summary>
/// Factory reset protection, aimed at a second person (owner's ruling, Dec 2026). The settings screen's reset is
/// already refused, but a wipe from recovery mode or the bootloader cannot be stopped by an app. What the device
/// owner can do is name the Google accounts that must sign in after any reset, so a wipe is useless without the
/// partner's account. The platform takes the numeric Google account ids, not addresses.
/// </summary>
public static class FactoryResetGuard
{
    public static IReadOnlyList<string> Accounts(IEnumerable<string?> ids) =>
        ids.Where(id => !string.IsNullOrWhiteSpace(id))
            .Select(id => id!.Trim())
            .Distinct(StringComparer.Ordinal)
            .ToArray();

    public static bool Enabled(IReadOnlyList<string> accounts) => accounts.Count > 0;

    public static bool IsGoogleId(string id) => id.Length > 0 && id.All(char.IsAsciiDigit);
}
