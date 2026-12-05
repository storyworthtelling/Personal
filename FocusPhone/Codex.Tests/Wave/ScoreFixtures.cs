using Codex.Domain.Audio;
using Codex.Domain.Music;
using Codex.Infrastructure.Wave;

namespace Codex.Tests.Wave;

/// <summary>
/// An invented Score library for the Wave relay's tests (P14 C2): the Juniper Trio's owned album with a hidden track, Robin
/// Hale's streamed track, a pulled stream, a stream that duplicates an owned song, a road-trip playlist, and two invented
/// shows on example.com. Drive file ids and TIDAL ids are invented shapes.
/// </summary>
internal static class ScoreFixtures
{
    public static readonly DateTimeOffset T0 = new(2026, 11, 28, 16, 20, 0, TimeSpan.Zero);

    public const string FieldNotesFile = "1FieldNotesFileAbc";
    public const string LowTideFile = "1LowTideFileXyz";
    public const string HiddenId = "1LowTideFileXyz~hidden";
    public const string HarborLightsId = "tidal:12345";
    public const string PulledId = "tidal:99999";
    public const string LongFieldFeed = "https://feeds.example.com/long-field.xml";
    public const string KitchenFeed = "https://feeds.example.com/kitchen-science.xml";

    public static readonly Track FieldNotes = new(
        FieldNotesFile, "Field Notes", "The Juniper Trio", "Low Country", "The Juniper Trio", 1, 1, "Folk", TimeSpan.FromSeconds(222),
        ArtRef: "/data/art/low-country.jpg", Bpm: 118);

    public static readonly Track LowTide = new(
        LowTideFile, "Low Tide", "The Juniper Trio", "Low Country", "The Juniper Trio", 2, 1, "Folk", TimeSpan.FromSeconds(251));

    /// <summary>A hidden track split from the end of Low Tide's file: its own id, the file it shares, where it starts.</summary>
    public static readonly Track Hidden = new(
        HiddenId, "Hidden Song", "The Juniper Trio", "Low Country", "The Juniper Trio", 3, 1, "Folk", TimeSpan.FromSeconds(95),
        SourceFileId: LowTideFile, ClipStart: TimeSpan.FromSeconds(301));

    public static readonly Track HarborLights = new(
        HarborLightsId, "Harbor Lights", "Robin Hale", "Coastline", "Robin Hale", 4, 1, "Indie", TimeSpan.FromSeconds(245),
        ArtRef: "/data/tidal/12345.jpg", Availability: TrackAvailability.Streaming);

    public static readonly Track Pulled = new(
        PulledId, "Gone Song", "Robin Hale", "Old Coast", "Robin Hale", 1, 1, "Indie", TimeSpan.FromSeconds(200),
        Availability: TrackAvailability.Unavailable);

    /// <summary>A stream of a song the owner has: the owned file wins (<see cref="LibraryMerge"/>).</summary>
    public static readonly Track StreamedFieldNotes = new(
        "tidal:777", "Field Notes", "The Juniper Trio", "Low Country (Deluxe)", "The Juniper Trio", 1, 1, "Folk", TimeSpan.FromSeconds(223),
        Availability: TrackAvailability.Streaming);

    public static readonly Playlist RoadTrip = Playlist.Manual("road-trip", "Road trip", [LowTideFile, FieldNotesFile, HarborLightsId, "1MissingFile"]);

    public static readonly PodcastSubscription LongField = new(LongFieldFeed, "The Long Field", T0.AddDays(-30), 0);

    public static readonly PodcastSubscription Kitchen = new(KitchenFeed, "Kitchen Science", T0.AddDays(-20), 1);

    public static readonly Episode Episode42 = new("lf-42", LongFieldFeed, "Episode 42", T0.AddDays(-2), TimeSpan.FromMinutes(52),
        "https://feeds.example.com/audio/lf-42.mp3");

    public static readonly Episode Episode41 = new("lf-41", LongFieldFeed, "Episode 41", T0.AddDays(-9), TimeSpan.FromMinutes(50),
        "https://feeds.example.com/audio/lf-41.mp3");

    public static readonly Episode Bread = new("ks-bread", KitchenFeed, "Bread, again", T0.AddDays(-5), null,
        "https://feeds.example.com/audio/ks-bread.mp3");

    public static readonly Episode NoAudio = new("lf-trailer", LongFieldFeed, "Trailer", T0.AddDays(-1));

    public static readonly Episode Unsubscribed = new("gone-1", "https://feeds.example.com/gone.xml", "Old show", T0.AddDays(-1), null,
        "https://feeds.example.com/audio/gone-1.mp3");

    public static ScoreShelf Shelf(
        IReadOnlyList<Track>? owned = null, IReadOnlyList<Track>? saved = null, IReadOnlyList<Playlist>? playlists = null,
        IReadOnlyList<Episode>? episodes = null, IReadOnlyCollection<string>? played = null) =>
        new(
            owned ?? [FieldNotes, LowTide, Hidden],
            saved ?? [HarborLights, Pulled, StreamedFieldNotes],
            playlists ?? [RoadTrip],
            [LongField, Kitchen],
            episodes ?? [Episode41, Bread, Episode42, NoAudio, Unsubscribed],
            played ?? ["lf-41"]);

    public static WaveLibrary Library() => new(Shelf());

    /// <summary>A Track numbered for a library of many.</summary>
    public static Track Numbered(int n) => new($"1File{n:D5}", $"Song {n:D5}", "The Juniper Trio", "Many", "The Juniper Trio", n % 900, 1, "Folk",
        TimeSpan.FromSeconds(180));
}
