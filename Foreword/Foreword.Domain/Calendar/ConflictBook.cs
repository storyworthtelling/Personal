using System.Text.Json;

namespace Foreword.Domain.Calendar;

/// <summary>
/// What the conflict dog-ear holds: the last check's conflicts and the keys let go with "Not a problem". A let-go
/// key outlives the checks, so a conflict let go stays let go; only the newest <see cref="MaxLetGo"/> are kept.
/// </summary>
public sealed record ConflictBook(IReadOnlyList<Conflict> Found, IReadOnlyList<string> LetGoKeys)
{
    public const int MaxLetGo = 200;

    public static ConflictBook Empty { get; } = new([], []);

    /// <summary>What waits behind the fold today: not let go, and not already past.</summary>
    public IReadOnlyList<Conflict> Waiting(DateOnly today) =>
        [.. Found.Where(conflict => conflict.Date >= today && !LetGoKeys.Contains(conflict.Key))];

    public ConflictBook LetGo(string key) =>
        this with { LetGoKeys = [.. LetGoKeys.Where(kept => kept != key).Append(key).TakeLast(MaxLetGo)] };

    public ConflictBook WithFound(IReadOnlyList<Conflict> found) => this with { Found = found };

    // not copy: the stored shape
    public string Write() => JsonSerializer.Serialize(new Stored(
        [.. Found.Select(c => new StoredConflict(c.Kind.ToString(), c.Date.ToString("O"), c.At.ToString("O"), c.Key, c.Headline, c.Detail))],
        [.. LetGoKeys]));

    /// <summary>The stored book, or an empty one when it won't read: a lost book only means the next check fills it.</summary>
    public static ConflictBook Read(string? json)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            return Empty;
        }

        try
        {
            var stored = JsonSerializer.Deserialize<Stored>(json);
            if (stored is null)
            {
                return Empty;
            }

            var found = (stored.Found ?? [])
                .Where(c => Enum.TryParse<ConflictKind>(c.Kind, out _) && DateOnly.TryParse(c.Date, out _) && DateTime.TryParse(c.At, out _))
                .Select(c => new Conflict(Enum.Parse<ConflictKind>(c.Kind), DateOnly.Parse(c.Date), DateTime.Parse(c.At, null, System.Globalization.DateTimeStyles.RoundtripKind), c.Key, c.Headline, c.Detail))
                .ToList();
            return new ConflictBook(found, stored.LetGo ?? []);
        }
        catch (JsonException)
        {
            return Empty;
        }
    }

    private sealed record Stored(List<StoredConflict>? Found, List<string>? LetGo);

    private sealed record StoredConflict(string Kind, string Date, string At, string Key, string Headline, string Detail);
}
