using System.Text.Json;

namespace Hardcover.Domain.Apps;

/// <summary>
/// The apps Flyleaf's shelf has hidden for now (Lapses) and until when, as Flyleaf last sent them: the suspend that
/// goes with them is the lockdown's once Hardcover is the owner. A list that doesn't line up is refused whole.
/// </summary>
public sealed class HiddenForNowList
{
    private readonly IReadOnlyDictionary<string, DateTimeOffset> until;

    private HiddenForNowList(IReadOnlyDictionary<string, DateTimeOffset> until) => this.until = until;

    public static HiddenForNowList Empty { get; } = new(new Dictionary<string, DateTimeOffset>(StringComparer.Ordinal));

    /// <summary>The broadcast's two extras: package names, and beside each the Unix milliseconds it ends.</summary>
    public static HiddenForNowList? Read(IReadOnlyList<string>? packages, IReadOnlyList<long>? untilMillis)
    {
        if (packages is null || untilMillis is null || packages.Count != untilMillis.Count || packages.Count > 500)
        {
            return null;
        }
        var map = new Dictionary<string, DateTimeOffset>(StringComparer.Ordinal);
        for (var i = 0; i < packages.Count; i++)
        {
            if (!PackageNames.IsPackage(packages[i]))
            {
                return null;
            }
            map[packages[i]] = DateTimeOffset.FromUnixTimeMilliseconds(untilMillis[i]);
        }
        return new HiddenForNowList(map);
    }

    public IReadOnlyList<string> ActiveAt(DateTimeOffset now) =>
        until.Where(entry => entry.Value > now).Select(entry => entry.Key).Order(StringComparer.Ordinal).ToList();

    public static string Encode(HiddenForNowList list) =>
        JsonSerializer.Serialize(list.until.ToDictionary(entry => entry.Key, entry => entry.Value.ToUnixTimeMilliseconds()));

    public static HiddenForNowList? Decode(string? json)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            return null;
        }
        try
        {
            var map = JsonSerializer.Deserialize<Dictionary<string, long>>(json);
            return map is null ? null : Read(map.Keys.ToList(), map.Values.ToList());
        }
        catch (JsonException)
        {
            return null;
        }
    }
}
