using Android.Content;
using Codex.Domain.Music;
using Codex.Infrastructure.Music;
using Codex.Infrastructure.Storage;

namespace Score;

/// <summary>
/// Persists the streamed tracks the owner has explicitly saved — the "streamed" half
/// <see cref="MusicLibrary.Streamed"/> feeds into <c>LibraryMerge.Merge</c>, so a
/// saved track shows up in Songs, playlists, shuffle, and smart mix exactly like a
/// Drive-scanned one, per the merged-library rule. Only a track someone tapped Save
/// on ever lands here — a search result is never added just for having been found or
/// played (Discover's own Play is an audition, and touches nothing).
///
/// The songs are rows in the music database (<see cref="SavedStreamStore"/>). They were one text in this preferences file,
/// which is moved across the first time it is asked for and then left as it was.
///
/// Each streaming service has a name of its own (<see cref="StreamingService.SavedSongs"/>), so changing service writes over
/// nothing; <see cref="SavedStreams"/> is what the rest of Score asks.
/// </summary>
public sealed class SavedStreamTracksStore(Context context, string preferencesName)
{
    private const string TracksKey = "tracks";
    private const string LastValidatedKey = "lastValidatedUtcTicks";

    private ISharedPreferences Prefs => context.GetSharedPreferences(preferencesName, FileCreationMode.Private)!;

    public IReadOnlyList<Track> Load() => With(songs => songs.Load(preferencesName));

    public bool Contains(string trackId) => With(songs => songs.Contains(preferencesName, trackId));

    /// <summary>No-ops if the track (by id) is already saved, so tapping Save twice
    /// on the same result can never duplicate it in the catalog.</summary>
    public void Add(Track track) => AddAll([track]);

    /// <summary>
    /// Adds a batch in one write, skipping any already saved (and any repeated within the
    /// batch). Returns the ids actually added, so an undo removes only what this call put in
    /// — a track the owner already had is never taken back out by someone else's undo.
    /// </summary>
    public IReadOnlyList<string> AddAll(IEnumerable<Track> tracks) => With(songs => songs.AddAll(preferencesName, tracks));

    public void Remove(IReadOnlyList<string> trackIds) => Do(songs => songs.Remove(preferencesName, trackIds));

    public void SetArt(IReadOnlyList<string> trackIds, string artRef) => Do(songs => songs.SetArt(preferencesName, trackIds, artRef));

    public void SetAvailability(IReadOnlyList<(string Id, TrackAvailability Availability)> changes) =>
        Do(songs => songs.SetAvailability(preferencesName, changes));

    private void Do(Action<SavedStreamStore> act) => With(songs =>
    {
        act(songs);
        return true;
    });

    private T With<T>(Func<SavedStreamStore, T> ask) => MusicDatabase.WithSaved(context, songs =>
    {
        songs.MoveIn(preferencesName, () => SavedStreamTracksCodec.Decode(Prefs.GetString(TracksKey, null)));
        return ask(songs);
    });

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
