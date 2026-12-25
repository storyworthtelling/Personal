namespace Hardcover.Domain.Policy;

/// <summary>
/// Whose phone the policy is for (H36). Only the owner's exists; a children's device would be a second value with
/// its own table, and no rule outside <see cref="PolicyProfiles"/> and <see cref="PermissionGrantTable"/> asks which.
/// </summary>
public enum PolicyProfile
{
    Owner,
}

/// <summary>What a profile allows: the third-party apps kept runnable.</summary>
public sealed record ProfileTable(IReadOnlySet<string> AllowlistedPackages);

public static class PolicyProfiles
{
    public static ProfileTable For(PolicyProfile profile) => profile switch
    {
        PolicyProfile.Owner => new ProfileTable(PolicyContext.AllowlistedPackages),
        _ => throw new ArgumentOutOfRangeException(nameof(profile), profile, "No policy table is written for this profile."),
    };
}
