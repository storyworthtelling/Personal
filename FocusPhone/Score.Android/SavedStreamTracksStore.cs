using Android.Content;
using Codex.Domain.Music;
using Codex.Infrastructure.Music;

namespace Score;

/// <summary>
/// Persists the streamed tracks the owner has explicitly saved — the "streamed" half
/// <see cref="MusicLibrary.Streamed"/> feeds into <c>LibraryMerge.Merge</c>, so a
/// saved track shows up in Songs, playlists, shuffle, and smart mix exactly like a
/// Drive-scanned one, per the merged-library rule. Only a track someone tapped Save
/// on ever lands here — a search result is never added just for having been found or
/// played (Discover's own Play is an audition, and touches nothing).
///
/// Same SharedPreferences-plus-codec shape as <see cref="SubscriptionStore"/>: no
/// database needed for a list this small, and Add/Remove read-modify-write the whole
/// list rather than something more granular, exactly like that store's
/// <c>SubscriptionList</c>.
///
/// Each streaming service has a file of its own (<see cref="StreamingService.SavedSongs"/>), so changing service writes over
/// nothing; <see cref="SavedStreams"/> is what the rest of Score asks.
/// </summary>
public sealed class SavedStreamTracksStore(Context context, string preferencesName)
{
    private const string TracksKey = "tracks";
    private const string LastValidatedKey = "lastValidatedUtcTicks";

    private ISharedPreferences Prefs => context.GetSharedPreferences(preferencesName, FileCreationMode.Private)!;

    public IReadOnlyList<Track> Load() => SavedStreamTracksCodec.Decode(Prefs.GetString(TracksKey, null));

    private void Save(IReadOnlyList<Track> tracks) =>
        Prefs.Edit()!.PutString(TracksKey, SavedStreamTracksCodec.Encode(tracks))!.Apply();

    public bool Contains(string trackId) => Load().Any(track => track.Id == trackId);

    /// <summary>No-ops if the track (by id) is already saved, so tapping Save twice
    /// on the same result can never duplicate it in the catalog.</summary>
    public void Add(Track track)
    {
        var tracks = Load();
        if (tracks.Any(existing => existing.Id == track.Id))
        {
            return;
        }

        Save([.. tracks, track]);
    }

    /// <summary>
    /// Adds a batch in one write, skipping any already saved (and any repeated within the
    /// batch). Returns the ids actually added, so an undo removes only what this call put in
    /// — a track the owner already had is never taken back out by someone else's undo.
    /// </summary>
    public IReadOnlyList<string> AddAll(IEnumerable<Track> tracks)
    {
        var current = Load();
        var known = current.Select(track => track.Id).ToHashSet();
        var added = tracks.Where(track => known.Add(track.Id)).ToList();
        if (added.Count > 0)
        {
            Save([.. current, .. added]);
        }

        return [.. added.Select(track => track.Id)];
    }

    public void Remove(string trackId) => Save([.. Load().Where(track => track.Id != trackId)]);

    /// <summary>Replaces a saved track's record in place (by id) — how
    /// <see cref="MusicLibrary.CatchUpOnSavedTracksAsync"/> updates a track's
    /// <c>Availability</c> after re-checking it, without disturbing its position or
    /// any other saved track.</summary>
    public void Replace(Track track) =>
        Save([.. Load().Select(existing => existing.Id == track.Id ? track : existing)]);

    /// <summary>When the saved list was last checked against the service's catalogue, or
    /// null if never. Read/written as raw UTC ticks — SharedPreferences has no native
    /// DateTimeOffset type, and ticks round-trip exactly without a format to agree on.</summary>
    public DateTimeOffset? LastValidatedUtc
    {
        get
        {
            var ticks = Prefs.GetLong(LastValidatedKey, -1);
            return ticks < 0 ? null : new DateTimeOffset(ticks, TimeSpan.Zero);
        }
        set => Prefs.Edit()!.PutLong(LastValidatedKey, value?.UtcTicks ?? -1)!.Apply();
    }
}
