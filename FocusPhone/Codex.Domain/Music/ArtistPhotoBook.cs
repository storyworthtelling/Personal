using System.Collections.Immutable;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Codex.Domain.Music;

/// <summary>Where an artist's photo came from: the owner's own, or found for them (owner's ruling, Dec 2026: their
/// official site first, otherwise the music service).</summary>
public enum ArtistPhotoSource
{
    Own,
    ArtistSite,
    Tidal,
    Deezer,
    AppleMusic,
}

/// <summary>
/// What Score knows about each artist's photo, keyed by the photo's file name (<see cref="ArtistPhotos.FileName"/>):
/// where a kept photo came from, when, and the artist's name (so its Drive backup can be named after them,
/// <see cref="ArtistPhotoBackup"/>; the book stays in the app's own files and never reaches a log), and when a look found
/// nothing, so an artist with no photo anywhere is not looked for on every visit.
/// </summary>
public sealed class ArtistPhotoBook
{
    /// <summary>How long nothing found stands before Score looks again: sites and catalogues change slowly.</summary>
    public static readonly TimeSpan LookAgainAfter = TimeSpan.FromDays(30);

    public static readonly ArtistPhotoBook Empty = new(ImmutableDictionary<string, Entry>.Empty);

    private static readonly JsonSerializerOptions Json = new() { Converters = { new JsonStringEnumConverter() } };

    private readonly ImmutableDictionary<string, Entry> entries;

    private ArtistPhotoBook(ImmutableDictionary<string, Entry> entries) => this.entries = entries;

    /// <summary>Whether to look for this artist's photo now.</summary>
    public bool Due(string file, bool hasFile, DateTimeOffset now) =>
        !hasFile
        && (!entries.TryGetValue(file, out var entry)
            || entry.Source is not null // found once, but the file has gone
            || now - entry.At >= LookAgainAfter);

    /// <summary>Where the kept photo came from; a photo with no entry was the owner's own, kept before the book.</summary>
    public ArtistPhotoSource? SourceOf(string file, bool hasFile) =>
        !hasFile ? null : entries.TryGetValue(file, out var entry) && entry.Source is { } source ? source : ArtistPhotoSource.Own;

    /// <summary>When the kept photo was kept, or null with no entry for it.</summary>
    public DateTimeOffset? KeptAt(string file) =>
        entries.TryGetValue(file, out var entry) && entry.Source is not null ? entry.At : null;

    /// <summary>The artist the photo is of, where the book was told.</summary>
    public string? ArtistOf(string file) => entries.TryGetValue(file, out var entry) ? entry.Artist : null;

    public ArtistPhotoBook Kept(string file, ArtistPhotoSource source, DateTimeOffset at, string? artist = null) =>
        new(entries.SetItem(file, new Entry(source, at, artist ?? ArtistOf(file))));

    public ArtistPhotoBook Missed(string file, DateTimeOffset at) =>
        new(entries.SetItem(file, new Entry(null, at, ArtistOf(file))));

    public string Write() =>
        JsonSerializer.Serialize(
            new Stored(entries.OrderBy(pair => pair.Key, StringComparer.Ordinal)
                .Select(pair => new StoredEntry(pair.Key, pair.Value.Source, pair.Value.At, pair.Value.Artist)).ToList()),
            Json);

    /// <summary>The book read back; one that will not read is empty, which costs only a look per artist.</summary>
    public static ArtistPhotoBook Read(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return Empty;
        }

        try
        {
            var stored = JsonSerializer.Deserialize<Stored>(text, Json);
            var builder = ImmutableDictionary.CreateBuilder<string, Entry>();
            foreach (var entry in stored?.Entries ?? [])
            {
                if (!string.IsNullOrEmpty(entry.File))
                {
                    builder[entry.File] = new Entry(entry.Source, entry.At, entry.Artist);
                }
            }

            return new(builder.ToImmutable());
        }
        catch (JsonException)
        {
            return Empty;
        }
    }

    private sealed record Entry(ArtistPhotoSource? Source, DateTimeOffset At, string? Artist);

    private sealed record Stored([property: JsonPropertyName("entries")] List<StoredEntry>? Entries);

    private sealed record StoredEntry(
        [property: JsonPropertyName("file")] string? File,
        [property: JsonPropertyName("source")] ArtistPhotoSource? Source,
        [property: JsonPropertyName("at")] DateTimeOffset At,
        [property: JsonPropertyName("artist"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Artist = null);
}
