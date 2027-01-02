using System.Collections.Immutable;
using System.Text.Json;
using Codex.Domain.Design;

namespace Codex.Domain.Music;

/// <summary>
/// Moving the songs saved from one streaming service to another (Dec 2026: TIDAL to Apple Music). The old saves are never
/// written over, so going back loses nothing; this keeps what each became: the new service's song, or nothing for one the
/// owner has since removed.
/// </summary>
public sealed class StreamMove
{
    public static readonly StreamMove Empty = new(ImmutableDictionary<string, string>.Empty);

    // How far two copies' lengths may differ and still be one recording. A live or edited version is further off.
    private static readonly TimeSpan SameLength = TimeSpan.FromSeconds(4);

    private readonly ImmutableDictionary<string, string> became;

    private StreamMove(ImmutableDictionary<string, string> became) => this.became = became;

    /// <summary>Whether this song still waits to be found on the new service.</summary>
    public bool Waits(string oldId) => !became.ContainsKey(oldId);

    public string? NewIdOf(string oldId) => became.TryGetValue(oldId, out var id) && id.Length > 0 ? id : null;

    public StreamMove Found(string oldId, string newId) => new(became.SetItem(oldId, newId));

    /// <summary>The owner removed it before it was found: it isn't looked for again and isn't in the library.</summary>
    public StreamMove LetGo(string oldId) => new(became.SetItem(oldId, string.Empty));

    /// <summary>Undoes <see cref="LetGo"/>.</summary>
    public StreamMove TakeBack(string oldId) => new(became.Remove(oldId));

    /// <summary>A list of songs with each moved one under its new id, in the same places.</summary>
    public IReadOnlyList<string> Rename(IReadOnlyList<string> ids) => [.. ids.Select(id => NewIdOf(id) ?? id)];

    /// <summary>
    /// The same recording among what a search found: the same song by the same artist at the same length. One of the same
    /// album first, since a hit is on many compilations. Null when none is; a wrong song is worse than a struck one.
    /// </summary>
    public static Track? Match(Track saved, IReadOnlyList<Track> found) => Match(saved, new SongIndex(found));

    /// <summary>The same, among songs already indexed, for asking about many.</summary>
    public static Track? Match(Track saved, SongIndex found)
    {
        var same = found.SameSongs(saved)
            .Where(track => (saved.Duration <= TimeSpan.Zero || (track.Duration - saved.Duration).Duration() <= SameLength))
            .ToList();
        return same.FirstOrDefault(track => FilterMatch.Equals(track.AlbumName, saved.AlbumName)) ?? same.FirstOrDefault();
    }

    public string Write() => JsonSerializer.Serialize(became.OrderBy(pair => pair.Key, StringComparer.Ordinal).ToDictionary());

    /// <summary>The record read back; one that won't read is empty, which costs only another look.</summary>
    public static StreamMove Read(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return Empty;
        }

        try
        {
            return new((JsonSerializer.Deserialize<Dictionary<string, string>>(text) ?? []).ToImmutableDictionary());
        }
        catch (JsonException)
        {
            return Empty;
        }
    }
}
