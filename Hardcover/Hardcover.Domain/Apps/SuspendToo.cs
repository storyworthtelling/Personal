using Hardcover.Domain.Policy;

namespace Hardcover.Domain.Apps;

/// <summary>What Flyleaf's Unshelf card asks (H12): suspend this book too, or, from its undo, take that back.</summary>
public sealed record SuspendAsk(string Package, bool Undo);

public enum SuspendAnswer
{
    Kept,
    Refused,
    NotOwner,
}

/// <summary>
/// Whether Hardcover takes Flyleaf's Suspend too (H12, H13). A suspend is kept for any app the owner may block
/// (<see cref="HardBlock.IsFirstParty"/> never); the undo lets go only of a suspend this card asked for, and only
/// inside the undo window. Anything later is Admin mode's Unsuspend, like every other release.
/// </summary>
public static class SuspendToo
{
    /// <param name="askedAt">When the card last asked Hardcover to suspend this package, or null if it never did.</param>
    public static SuspendAnswer Decide(SuspendAsk ask, bool isOwner, DateTimeOffset? askedAt, DateTimeOffset now, TimeSpan undoWindow)
    {
        if (!isOwner)
        {
            return SuspendAnswer.NotOwner;
        }
        if (!PackageNames.IsPackage(ask.Package) || HardBlock.IsFirstParty(ask.Package))
        {
            return SuspendAnswer.Refused;
        }
        if (!ask.Undo)
        {
            return SuspendAnswer.Kept;
        }
        return askedAt is { } asked && now - asked <= undoWindow && now >= asked ? SuspendAnswer.Kept : SuspendAnswer.Refused;
    }
}
