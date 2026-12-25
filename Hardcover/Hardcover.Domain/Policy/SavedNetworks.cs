namespace Hardcover.Domain.Policy;

/// <summary>Matches the owner's saved Wi-Fi networks against a scan's names (pure).</summary>
public static class SavedNetworks
{
    /// <summary>Android quotes a saved network's name; a scan's is bare.</summary>
    public static string Unquote(string name) =>
        name.Length >= 2 && name[0] == '"' && name[^1] == '"' ? name[1..^1] : name;

    /// <summary>
    /// Whether any saved network shows in the scan. An empty scan is Unknown, not None: a scan the phone refused
    /// (no location permission or location off) returns the same empty list as one that found nothing, and the
    /// hotspot must never open on a scan that may not have run.
    /// </summary>
    public static SavedNetworkSight Sight(IEnumerable<string> saved, IEnumerable<string> scanned)
    {
        var seen = new HashSet<string>(scanned.Where(n => n.Length > 0), StringComparer.Ordinal);
        if (seen.Count == 0)
        {
            return SavedNetworkSight.Unknown;
        }

        return saved.Select(Unquote).Any(n => n.Length > 0 && seen.Contains(n))
            ? SavedNetworkSight.Seen
            : SavedNetworkSight.None;
    }
}
