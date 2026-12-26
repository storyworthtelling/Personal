namespace Codex.Domain.Apps;

/// <summary>
/// Composes the continuous bookcase's shelf list from the domain state: the mantel-clock shelf,
/// the home's featured cover-out books, then the tray — the owner's sibling apps (cover-out), the
/// category shelves (spine-out, each with its bookend, in catalog order), and the leftover loose
/// apps (spine-out, no bookend). Spine prominence comes from usage, ranked once across every spine
/// so sizing is consistent down the whole tray. Empty sibling/loose/category shelves are dropped;
/// the clock and home shelves always show. An app featured on home is never also on a tray shelf:
/// it is withdrawn from the tray here, and the moment it is replaced it is back on the shelf
/// <see cref="AppTrayLayout"/> computed for it. Pure — <see cref="BookshelfLayout"/> then places it.
/// </summary>
public static class ShelfComposer
{
    public static IReadOnlyList<ShelfSpec> Compose(
        HomeFeatureSet home,
        TrayModel trayAll,
        IReadOnlyDictionary<string, long> usageByPackage,
        IReadOnlySet<string>? hiddenForNow = null)
    {
        var tray = WithoutFeatured(trayAll, home);
        var spinePackages = tray.Folders.SelectMany(f => f.Apps).Concat(tray.LooseApps)
            .Select(a => a.PackageName).ToList();
        var sizes = SpineSizing.Rank(usageByPackage, spinePackages);

        // The home is a fixed four-shelf face: the mantel clock on top, then the six featured books
        // TWO PER SHELF across three shelves (owner's layout), so it maps onto the four-compartment
        // painted home backdrop. All four are marked Home so the layout fills the first screen evenly.
        var shelves = new List<ShelfSpec> { new(ShelfFace.Clock, [], Home: true) };
        // A featured book hidden for now leaves no gap: the others close up. The home keeps its shelves all the same,
        // so the last may stand empty until the book is back.
        var homeShelves = Chunk(home.Packages, 2).Count();
        var shown = Chunk(home.Packages.Where(p => hiddenForNow?.Contains(p) != true).ToList(), 2).ToList();
        for (var i = 0; i < homeShelves; i++)
        {
            shelves.Add(new ShelfSpec(ShelfFace.CoverOut,
                i < shown.Count ? shown[i].Select(p => new ShelfEntry(p)).ToList() : [], Home: true));
        }

        if (tray.RepoApps.Count > 0)
        {
            shelves.Add(new ShelfSpec(ShelfFace.CoverOut,
                tray.RepoApps.Select(a => new ShelfEntry(a.PackageName)).ToList()));
        }

        foreach (var folder in tray.Folders)
        {
            shelves.Add(new ShelfSpec(
                ShelfFace.SpineOut,
                folder.Apps.Select(a => new ShelfEntry(a.PackageName, sizes[a.PackageName])).ToList(),
                BookendGlyph: folder.Category.Glyph,
                BookendName: folder.Category.Name));
        }

        if (tray.LooseApps.Count > 0)
        {
            shelves.Add(new ShelfSpec(ShelfFace.SpineOut,
                tray.LooseApps.Select(a => new ShelfEntry(a.PackageName, sizes[a.PackageName])).ToList()));
        }

        return shelves;
    }

    // The tray with every featured app taken out; folders that empty out are dropped with them.
    private static TrayModel WithoutFeatured(TrayModel tray, HomeFeatureSet home)
    {
        var featured = home.Packages.ToHashSet();
        bool Shown(TrayApp app) => !featured.Contains(app.PackageName);

        var folders = tray.Folders
            .Select(folder => folder with { Apps = folder.Apps.Where(Shown).ToList() })
            .Where(folder => folder.Apps.Count > 0)
            .ToList();
        return new TrayModel(
            tray.RepoApps.Where(Shown).ToList(),
            folders,
            tray.LooseApps.Where(Shown).ToList());
    }

    // Splits a list into fixed-size chunks (the last may be short), preserving order.
    private static IEnumerable<IReadOnlyList<T>> Chunk<T>(IReadOnlyList<T> items, int size)
    {
        for (var i = 0; i < items.Count; i += size)
        {
            yield return items.Skip(i).Take(size).ToList();
        }
    }
}
