using Android.Content;

namespace Hardcover;

/// <summary>
/// The apps the owner approved in Admin mode (AppAllowlist). Kept in this app's own preferences, which a
/// reinstall of a blocked app cannot reach. The first pass seeds it once from what is already on the phone.
/// </summary>
public class ApprovedAppsStore
{
    private const string PreferencesName = "approved-apps";
    private const string ApprovedKey = "approved";
    private const string SeededKey = "seeded";

    private readonly ISharedPreferences preferences;

    public ApprovedAppsStore(Context context)
    {
        preferences = context.GetSharedPreferences(PreferencesName, FileCreationMode.Private)!;
    }

    public bool Seeded => preferences.GetBoolean(SeededKey, false);

    public IReadOnlySet<string> Load() =>
        preferences.GetStringSet(ApprovedKey, [])!.ToHashSet(StringComparer.Ordinal);

    public void Seed(IEnumerable<string> packages)
    {
        var all = Load().Union(packages).ToList();
        preferences.Edit()!.PutStringSet(ApprovedKey, all)!.PutBoolean(SeededKey, true)!.Apply();
    }

    public void Approve(string package)
    {
        var all = Load().Append(package).Distinct().ToList();
        preferences.Edit()!.PutStringSet(ApprovedKey, all)!.Apply();
    }

    public void Revoke(string package)
    {
        var all = Load().Where(p => p != package).ToList();
        preferences.Edit()!.PutStringSet(ApprovedKey, all)!.Apply();
    }
}
