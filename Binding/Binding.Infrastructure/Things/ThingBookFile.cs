using System.Text.Json;
using System.Text.Json.Serialization;
using Binding.Domain.Things;
using Storyworthtelling.Things;

namespace Binding.Infrastructure.Things;

/// <summary>
/// The things Binding knows, in one file of the app's own. Written whole to a second file and then moved over the first, so a
/// phone that dies mid-write keeps the last good one. One that won't read is set aside rather than written over.
/// </summary>
public sealed class ThingBookFile(string path, Action<string>? warn = null)
{
    private static readonly JsonSerializerOptions Options = new()
    {
        Converters = { new JsonStringEnumConverter() },
        WriteIndented = false,
    };

    public ThingBook Load()
    {
        if (!File.Exists(path))
        {
            return ThingBook.Empty;
        }

        try
        {
            var stored = JsonSerializer.Deserialize<Stored>(File.ReadAllText(path), Options);
            return stored?.Things is { } things && things.All(IsWhole)
                ? new ThingBook(things.Select(Read).ToList())
                : SetAside("it isn’t a list of things");
        }
        catch (JsonException broken)
        {
            return SetAside(broken.GetType().Name);
        }
    }

    public void Save(ThingBook book)
    {
        var fresh = path + ".new";
        File.WriteAllText(fresh, JsonSerializer.Serialize(new Stored(book.Entries.Select(Write).ToList()), Options));
        File.Move(fresh, path, overwrite: true);
    }

    private ThingBook SetAside(string why)
    {
        File.Move(path, path + ".unread", overwrite: true);
        warn?.Invoke($"THINGS couldn’t be read and were set aside: {why}");
        return ThingBook.Empty;
    }

    private static bool IsWhole(StoredThing? thing) => thing is { Id.Length: > 0, Host.Length: > 0, Name.Length: > 0 };

    private static ThingEntry Read(StoredThing one) => new(
        new HouseThing(one.Id, one.Road, one.Kind, one.Host, one.Model ?? string.Empty, one.Version ?? string.Empty, one.Name),
        new ThingRecord(one.Asks ?? []),
        one.Mended ?? []);

    private static StoredThing Write(ThingEntry entry) => new(
        entry.Thing.Id, entry.Thing.Road, entry.Thing.Kind, entry.Thing.Host, entry.Thing.Model, entry.Thing.Version, entry.Thing.Name,
        entry.Record.Asks, entry.Mended);

    private sealed record Stored(IReadOnlyList<StoredThing>? Things);

    private sealed record StoredThing(
        string Id, ThingRoad Road, ThingKind Kind, string Host, string? Model, string? Version, string Name,
        IReadOnlyList<ThingAsk>? Asks, IReadOnlyList<DateTimeOffset>? Mended);
}
