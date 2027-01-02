using Storyworthtelling.Things;

namespace Binding.Domain.Things;

/// <summary>Every thing Binding knows. Immutable: each change is a new book, written down whole.</summary>
public sealed record ThingBook(IReadOnlyList<ThingEntry> Entries)
{
    public static readonly ThingBook Empty = new([]);

    private static readonly TimeSpan MendsKept = TimeSpan.FromDays(30);

    public ThingEntry? For(string key) => Entries.FirstOrDefault(entry => entry.Thing.Key == key);

    /// <summary>A thing heard on the Wi-Fi: a new one is added under its maker's name for it, or a plain one, and a known one keeps its name and its record.</summary>
    public ThingBook Found(FoundThing found)
    {
        var heard = new HouseThing(found.Id, found.Road, found.Kind, found.Host, found.Model, found.Version, string.Empty);
        return For(heard.Key) is { } known
            ? Change(heard.Key, _ => known with { Thing = heard with { Name = known.Thing.Name } })
            : new ThingBook([.. Entries, new ThingEntry(heard with { Name = NewName(found) }, ThingRecord.Empty, [])]);
    }

    public ThingBook Asked(string key, DateTimeOffset at, ThingAnswer answer) =>
        Change(key, entry => entry with { Record = entry.Record.With(at, answer) });

    /// <summary>An empty name changes nothing.</summary>
    public ThingBook Named(string key, string name) =>
        name.Trim() is { Length: > 0 } said ? Change(key, entry => entry with { Thing = entry.Thing with { Name = said } }) : this;

    public ThingBook MendedAt(string key, DateTimeOffset at) =>
        Change(key, entry => entry with { Mended = entry.Mended.Where(mend => at - mend <= MendsKept).Append(at).ToList() });

    public ThingBook Without(string key) => new(Entries.Where(entry => entry.Thing.Key != key).ToList());

    /// <summary>Puts a thing taken off the list back where it was; one found again meanwhile keeps its new address.</summary>
    public ThingBook PutBack(ThingEntry entry, int at)
    {
        if (For(entry.Thing.Key) is { } again)
        {
            return Change(entry.Thing.Key, _ => entry with { Thing = again.Thing with { Name = entry.Thing.Name } });
        }

        var entries = Entries.ToList();
        entries.Insert(Math.Clamp(at, 0, entries.Count), entry);
        return new ThingBook(entries);
    }

    private ThingBook Change(string key, Func<ThingEntry, ThingEntry> change) =>
        new(Entries.Select(entry => entry.Thing.Key == key ? change(entry) : entry).ToList());

    // WiZ doesn't say on the Wi-Fi what its lights were named, so a new one waits for a name.
    private string NewName(FoundThing found)
    {
        var plain = found.Name.Trim() is { Length: > 0 } said ? said : ThingWords.Kind(found.Kind);
        var name = plain;
        for (var next = 2; Entries.Any(entry => string.Equals(entry.Thing.Name, name, StringComparison.OrdinalIgnoreCase)); next++)
        {
            name = $"{plain} {next}";
        }

        return name;
    }
}
