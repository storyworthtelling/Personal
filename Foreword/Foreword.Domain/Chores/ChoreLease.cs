namespace Foreword.Domain.Chores;

public enum PlanRole
{
    Unknown,
    Owner,
    Partner,
}

/// <summary>
/// Which install plans the chores. The owner's does, and the partner's follows; it plans only when
/// the owner's has been silent past the lease. Pure: nothing here plans, and time is passed in. Fails
/// closed, because two installs planning one day is the silent mistake and a late plan is not.
/// </summary>
public static class ChoreLease
{
    public static readonly TimeSpan DefaultLength = TimeSpan.FromHours(48);

    public static readonly TimeSpan MinimumLength = TimeSpan.FromHours(24);

    public static bool MayPlan(PlanRole role, DateTimeOffset? ownerLastHeard, DateTimeOffset now, TimeSpan lease)
    {
        switch (role)
        {
            case PlanRole.Owner:
                return true;
            case PlanRole.Partner:
                // A beat from the future is a clock running fast, so the owner is alive, not silent.
                return lease >= MinimumLength && ownerLastHeard is { } heard && heard <= now && now - heard > lease;
            default:
                return false;
        }
    }
}
