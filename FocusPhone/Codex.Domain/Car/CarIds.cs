namespace Codex.Domain.Car;

/// <summary>
/// The ids the car hands back: a page (<c>album␟artist␟name</c>), or a song with the page it was tapped on
/// (<c>song␟id␟page</c>), so a song plays the rest of its album or playlist after it. The parts are joined by the unit
/// separator, which no name or address holds.
/// </summary>
public static class CarIds
{
    private const char Separator = '\u001f';

    // not copy: every one of these is a key
    public const string Root = "root";
    public const string NowPlaying = "now";
    public const string Music = "music";
    public const string Podcasts = "podcasts";
    public const string Artists = "artists";
    public const string Albums = "albums";
    public const string Genres = "genres";
    public const string ShuffleAll = "shuffle-all";

    public const string Resume = "resume";
    public const string UpNext = "next";
    public const string Playlist = "playlist";
    public const string Artist = "artist";
    public const string Album = "album";
    public const string Genre = "genre";
    public const string Show = "show";
    public const string Song = "song";
    public const string Episode = "episode";
    public const string Shuffle = "shuffle";

    public static string Of(params string[] parts) => string.Join(Separator, parts);

    /// <summary>The kind, and everything after it.</summary>
    public static (string Kind, string After) Read(string id)
    {
        var at = id.IndexOf(Separator);
        return at < 0 ? (id, string.Empty) : (id[..at], id[(at + 1)..]);
    }

    /// <summary>The first part of <paramref name="rest"/>, and what follows it.</summary>
    public static (string First, string After) Split(string rest) => Read(rest);
}
