namespace Codex.Domain.Apps;

/// <summary>
/// The books the owner took off the shelf (Hardcover plan, release 1: the shelf's Block became Unshelf). A shelf
/// hide only: the app still runs, syncs and notifies. Suspending an app is the lockdown's, which Hardcover takes over
/// in release 3; until then Unshelf also blocks, so nothing the owner relies on loosens.
/// </summary>
public sealed record Unshelving(IReadOnlySet<string> Packages, bool Seeded)
{
    public static Unshelving Empty { get; } = new(new HashSet<string>(StringComparer.Ordinal), false);

    /// <summary>
    /// The first read after the update takes every book the owner had blocked off the shelf, as it already was; a
    /// list seeded once is never seeded again, so a book put back stays back.
    /// </summary>
    public static Unshelving Seed(Unshelving current, IEnumerable<string> blocked) =>
        current.Seeded ? current : new Unshelving(current.Packages.Union(blocked).ToHashSet(StringComparer.Ordinal), true);

    public bool Hides(string package) => Packages.Contains(package);

    public Unshelving Unshelve(string package) =>
        this with { Packages = Packages.Append(package).ToHashSet(StringComparer.Ordinal) };

    public Unshelving PutBack(string package) =>
        this with { Packages = Packages.Where(p => p != package).ToHashSet(StringComparer.Ordinal) };

    /// <summary>What the shelf leaves out: the unshelved books and, until Hardcover holds the suspend, the blocked ones.</summary>
    public static IReadOnlySet<string> OffTheShelf(Unshelving list, IEnumerable<string> blocked) =>
        list.Packages.Union(blocked).ToHashSet(StringComparer.Ordinal);
}
