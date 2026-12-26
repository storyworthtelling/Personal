namespace Codex.Domain.Music;

/// <summary>Where a stored tempo came from.</summary>
public enum TempoOrigin
{
    /// <summary>Nobody has given one yet.</summary>
    None,

    /// <summary>A public catalog (Deezer).</summary>
    Catalog,

    /// <summary>Score, listening to the song.</summary>
    Heard,
}

/// <summary>What Score has learned of a song's tempo, and what it has already tried, so nothing is asked or heard twice.</summary>
/// <param name="Bpm">The tempo, or 0 while unknown.</param>
/// <param name="AskedAt">When the catalog last answered that it has none.</param>
/// <param name="HeardVersion">The <see cref="TempoDetector.Version"/> that listened and wasn't sure; 0 for never.</param>
/// <param name="Misses">How many times the song's audio couldn't be read.</param>
public sealed record TempoEntry(int Bpm, TempoOrigin Origin, DateTimeOffset? AskedAt = null, int HeardVersion = 0, int Misses = 0)
{
    public static readonly TempoEntry Unknown = new(0, TempoOrigin.None);

    /// <summary>A catalog that had none is asked again after this long: new releases get measured late.</summary>
    public static readonly TimeSpan AskAgainAfter = TimeSpan.FromDays(90);

    /// <summary>A file that can't be read this many times is let be.</summary>
    public const int MostMisses = 3;

    public bool IsToAsk(DateTimeOffset now) => Bpm <= 0 && (AskedAt is not { } asked || now - asked >= AskAgainAfter);

    /// <summary>Whether to listen to the song: the catalog has said it has none, and Score holds the audio (a stream it can't).</summary>
    public bool IsToHear(Track track) =>
        Bpm <= 0 && AskedAt is not null && track.Availability == TrackAvailability.Local
        && track.Duration >= TempoDetector.Shortest && HeardVersion < TempoDetector.Version && Misses < MostMisses;
}

/// <summary>Learned tempos laid over a library: a file's own tag wins, and a song with neither stays unknown.</summary>
public static class Tempos
{
    public static IReadOnlyList<Track> Fill(IReadOnlyList<Track> tracks, IReadOnlyDictionary<string, TempoEntry> learned) =>
        [.. tracks.Select(track => track.Bpm <= 0 && learned.TryGetValue(track.Id, out var entry) && entry.Bpm > 0
            ? track with { Bpm = entry.Bpm }
            : track)];

    /// <summary>How many songs still have something to try, on any network.</summary>
    public static int Due(IReadOnlyList<Track> tracks, IReadOnlyDictionary<string, TempoEntry> learned, DateTimeOffset now) =>
        tracks.Count(track => track.Bpm <= 0 && learned.GetValueOrDefault(track.Id, TempoEntry.Unknown) is var entry
            && (entry.IsToAsk(now) || entry.IsToHear(track)));
}
