using Android.Content;
using Codex.Domain.Apps;

namespace Flyleaf;

/// <summary>
/// The books the owner took off the shelf (<see cref="Unshelving"/>), in this app's preferences (<c>unshelved</c>).
/// The first read seeds it once from the old blocklist, so every book that was off the shelf before the update
/// stays off it after.
/// </summary>
public class UnshelvedStore
{
    private const string PreferencesName = "unshelved";
    private const string PackagesKey = "packages";
    private const string SeededKey = "seeded";

    private readonly Context context;
    private readonly ISharedPreferences preferences;

    public UnshelvedStore(Context context)
    {
        this.context = context;
        preferences = context.GetSharedPreferences(PreferencesName, FileCreationMode.Private)!;
    }

    public Unshelving Load()
    {
        var stored = new Unshelving(
            preferences.GetStringSet(PackagesKey, [])!.ToHashSet(StringComparer.Ordinal),
            preferences.GetBoolean(SeededKey, false));
        if (stored.Seeded)
        {
            return stored;
        }

        var seeded = Unshelving.Seed(stored, new BlocklistStore(context).Load().BlockedPackages);
        Save(seeded);
        return seeded;
    }

    public void Save(Unshelving list) =>
        preferences.Edit()!
            .PutStringSet(PackagesKey, list.Packages.ToList())!
            .PutBoolean(SeededKey, list.Seeded)!
            .Apply();
}
