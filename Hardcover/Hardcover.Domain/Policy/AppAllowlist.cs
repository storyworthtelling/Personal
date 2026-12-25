namespace Hardcover.Domain.Policy;

/// <summary>Where an installed app came from, as far as the platform says.</summary>
public enum InstallSource
{
    /// <summary>Part of the system image (including a system app that Play has updated).</summary>
    System,
    /// <summary>Installed by the Play Store.</summary>
    Play,
    /// <summary>Anything else: a sideload, another store, a file manager, the owner's own silent installer.</summary>
    Other,
}

public readonly record struct InstalledApp(string Package, InstallSource Source);

/// <summary>
/// The approved-apps rule (owner's ruling, Dec 2026): an app the owner added is suspended until the owner approves
/// it in Admin mode, instead of running until it is found to be bad. The system's own apps and the owner's suite are
/// never touched, and an app that did not come from Play is suspended even when approved, since Play is where its
/// rating is read.
/// </summary>
public static class AppAllowlist
{
    /// <summary>The apps the plan should suspend for want of approval.</summary>
    public static IReadOnlySet<string> Unapproved(
        IEnumerable<InstalledApp> installed, IReadOnlySet<string> approved, IReadOnlySet<string> exempt)
    {
        var result = new HashSet<string>(StringComparer.Ordinal);
        foreach (var app in installed)
        {
            if (app.Source == InstallSource.System || IsExempt(app.Package, exempt))
            {
                continue;
            }

            if (app.Source == InstallSource.Other || !approved.Contains(app.Package))
            {
                result.Add(app.Package);
            }
        }
        return result;
    }

    /// <summary>
    /// What the first pass approves so that turning the rule on does not suspend what the owner already relies on:
    /// every Play app on the phone that is not in a never-visible category. Taken once.
    /// </summary>
    public static IReadOnlySet<string> Seed(
        IEnumerable<InstalledApp> installed, IReadOnlySet<string> neverVisible, IReadOnlySet<string> exempt) =>
        installed
            .Where(app => app.Source == InstallSource.Play
                && !IsExempt(app.Package, exempt)
                && !neverVisible.Contains(app.Package))
            .Select(app => app.Package)
            .ToHashSet(StringComparer.Ordinal);

    private static bool IsExempt(string package, IReadOnlySet<string> exempt) =>
        exempt.Contains(package) || package.StartsWith(PolicyContext.OwnerPackagePrefix, StringComparison.Ordinal);
}
