namespace Codex.Domain.Policy;

/// <summary>Which Admin row Flyleaf's Settings draws.</summary>
public enum AdminRow
{
    None,
    Flyleafs,
    Hardcovers,
}

/// <summary>
/// Flyleaf's part in the lockdown, from who the platform says is the device owner (Hardcover plan §6.3–§6.6):
/// <see cref="Holder"/> while Flyleaf still holds it, <see cref="Dormant"/> once Hardcover does (Flyleaf passes on what
/// it hears and the card offers Suspend too), and <see cref="Plain"/> with neither (H31: the shelf and nothing else).
/// </summary>
public sealed class LockdownRole
{
    public static readonly LockdownRole Holder = new("holder");
    public static readonly LockdownRole Dormant = new("dormant");
    public static readonly LockdownRole Plain = new("plain");

    private readonly string word;

    private LockdownRole(string word) => this.word = word;

    public static LockdownRole For(bool flyleafIsOwner, bool hardcoverIsOwner) =>
        flyleafIsOwner ? Holder : hardcoverIsOwner ? Dormant : Plain;

    public static AdminRow Admin(LockdownRole role) =>
        role == Holder ? AdminRow.Flyleafs : role == Dormant ? AdminRow.Hardcovers : AdminRow.None;

    public static bool OffersSuspendToo(LockdownRole role) => role == Dormant;

    public override string ToString() => word;
}
