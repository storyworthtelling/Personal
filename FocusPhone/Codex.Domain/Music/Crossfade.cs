using Storyworthtelling.Time;

namespace Codex.Domain.Music;

/// <summary>
/// The Listening group's three settings (the Score card's approved board 7): how long a crossfade is, from
/// off to <see cref="Longest"/> seconds a second at a time; whether an album played in order plays straight
/// through (on to start); and whether podcasts fade (off to start, so an episode never talks over the next).
/// </summary>
public sealed record CrossfadeSettings(int Seconds, bool AlbumsStraightThrough, bool Podcasts)
{
    public const int Longest = 12;

    public static readonly CrossfadeSettings Default = new(0, AlbumsStraightThrough: true, Podcasts: false);

    public static int Clamp(int seconds) => Math.Clamp(seconds, 0, Longest);
}

/// <summary>
/// One side of a song change, as the playback service knows it: a library track, an episode, or something
/// Score has no record of. <see cref="Length"/> is the length the player measured when it has one, since a
/// tag can be wrong and the player's is where the song actually ends; zero is not known.
/// </summary>
public sealed record FadeSide(Track? Track, bool IsEpisode, TimeSpan Length)
{
    public static readonly FadeSide Unknown = new(null, false, TimeSpan.Zero);

    public static FadeSide Of(Track track, TimeSpan? measured = null) =>
        new(track, false, measured ?? track.Duration);

    public static FadeSide Episode(TimeSpan length) => new(null, true, length);
}

/// <summary>
/// Whether one song fades into the next, and for how long. A fade happens only between two things the
/// tail player can open again (a Drive file or an episode; a streamed song plays in the service's own player), never
/// between the two halves of one file, never between an album's songs played in order while that is on,
/// and never into or out of an episode unless podcasts are ticked. A fade ends the song early, so it is held
/// under a tenth of either song (<see cref="MostOfASong"/>) and the listening log still counts it heard;
/// under a second is no fade.
/// </summary>
public static class Crossfade
{
    public const double MostOfASong = 0.08;

    private static readonly TimeSpan Shortest = TimeSpan.FromSeconds(1);

    public static TimeSpan? Between(CrossfadeSettings settings, FadeSide current, FadeSide next)
    {
        if (settings.Seconds <= 0 || !Reopens(current) || !Reopens(next))
        {
            return null;
        }
        if ((current.IsEpisode || next.IsEpisode) && !settings.Podcasts)
        {
            return null;
        }
        if (current.Track is { } from && next.Track is { } to)
        {
            if (from.ResolvedSourceId == to.ResolvedSourceId)
            {
                return null;
            }
            if (settings.AlbumsStraightThrough && InOrderOnOneAlbum(from, to))
            {
                return null;
            }
        }
        if (current.Length <= TimeSpan.Zero)
        {
            return null;
        }

        // The next one's length holds the fade too when it is known; an episode's often isn't until it opens.
        var shorter = next.Length > TimeSpan.Zero && next.Length < current.Length ? next.Length : current.Length;
        var cap = TimeSpan.FromTicks((long)(shorter.Ticks * MostOfASong));
        var fade = TimeSpan.FromSeconds(settings.Seconds);
        fade = fade < cap ? fade : TimeSpan.FromSeconds(Math.Floor(cap.TotalSeconds));
        return fade < Shortest ? null : fade;
    }

    /// <summary>
    /// The outgoing and incoming volumes <paramref name="through"/> the fade (0 to 1), at equal power, so the
    /// two together sound as loud halfway as either alone.
    /// </summary>
    public static (double Outgoing, double Incoming) Gains(double through)
    {
        if (through <= 0)
        {
            return (1.0, 0.0);
        }
        if (through >= 1)
        {
            return (0.0, 1.0);
        }
        var angle = through * Math.PI / 2;
        return (Math.Cos(angle), Math.Sin(angle));
    }

    private static bool Reopens(FadeSide side) =>
        side.IsEpisode || side.Track is { Availability: TrackAvailability.Local };

    private static bool InOrderOnOneAlbum(Track from, Track to)
    {
        if (string.IsNullOrWhiteSpace(from.AlbumName)
            || !string.Equals(from.DisplayAlbum, to.DisplayAlbum, StringComparison.OrdinalIgnoreCase)
            || !string.Equals(from.DisplayAlbumArtist, to.DisplayAlbumArtist, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        var fromDisc = Math.Max(1, from.DiscNumber);
        var toDisc = Math.Max(1, to.DiscNumber);
        return (toDisc == fromDisc && to.TrackNumber == from.TrackNumber + 1)
            || (toDisc == fromDisc + 1 && to.TrackNumber == 1);
    }
}

/// <summary>The Listening group's words for the crossfade.</summary>
public static class CrossfadeWords
{
    /// <summary>The group's quiet line: "Crossfade 6 seconds", or "Crossfade off".</summary>
    public static string Line(int seconds) => "Crossfade " + (seconds <= 0 ? "off" : Quantities.Count(seconds, "second"));

    /// <summary>Under the slider, where it is: "6 seconds", or "Off".</summary>
    public static string Slider(int seconds) => seconds <= 0 ? "Off" : Quantities.Count(seconds, "second");
}
