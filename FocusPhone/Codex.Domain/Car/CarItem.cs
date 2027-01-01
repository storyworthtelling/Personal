namespace Codex.Domain.Car;

/// <summary>How the car lays a row out. It draws the row itself: a list leads with the words, a grid with the picture.</summary>
public enum CarLook
{
    List,
    Grid,

    /// <summary>A small tinted mark beside a word: Artists, Albums, Genres.</summary>
    Mark,
}

/// <summary>The marks Score's tabs and library rows wear.</summary>
public enum CarMark
{
    None,
    Playing,
    Music,
    Podcasts,
    Artists,
    Albums,
    Genres,
}

/// <summary>
/// One thing on the car's screen: a page to open or something to play. <paramref name="Art"/> is the picture's key
/// (<see cref="CarArt"/>), <paramref name="Group"/> the heading it sits under, <paramref name="Heard"/> how far through it
/// is, from 0 to 1.
/// </summary>
public sealed record CarItem(
    string Id,
    string Title,
    string? Subtitle = null,
    bool Opens = false,
    string? Art = null,
    string? Group = null,
    CarLook Look = CarLook.List,
    CarMark Mark = CarMark.None,
    double? Heard = null);

/// <summary>A picture's key on the car's shelf: a song's cover, a show's logo or an artist's photo.</summary>
public static class CarArt
{
    public const string SongPrefix = "song/";     // not copy: a key
    public const string ShowPrefix = "show/";     // not copy: a key
    public const string ArtistPrefix = "artist/"; // not copy: a key

    public static string Song(string trackId) => SongPrefix + trackId;

    public static string Show(string feedId) => ShowPrefix + feedId;

    public static string Artist(string name) => ArtistPrefix + name;
}
