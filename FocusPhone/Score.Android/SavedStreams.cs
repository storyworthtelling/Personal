using Android.Content;
using Codex.Domain.Music;
using Codex.Infrastructure.Music;
using Codex.Ui;

namespace Score;

/// <summary>
/// The streamed half of the library: the songs saved from the service Score uses now, and those saved from the one before
/// that haven't been found again yet. A song still waiting is shown and can't be played, so nothing the owner saved
/// goes missing without a word; the old service's own file is only ever read.
/// </summary>
public sealed class SavedStreams(Context context)
{
    private const string MovePreferences = "streamMove"; // not copy: a preferences file
    private const string MoveKey = "became";

    private readonly SavedStreamTracksStore saved = new(context, StreamingService.Current.SavedSongs);
    private readonly SavedStreamTracksStore? before = StreamingService.Current.SavedSongsBefore is { } name ? new(context, name) : null;

    private ISharedPreferences Prefs => context.GetSharedPreferences(MovePreferences, FileCreationMode.Private)!;

    private StreamMove Move
    {
        get => StreamMove.Read(Prefs.GetString(MoveKey, null));
        set => Prefs.Edit()!.PutString(MoveKey, value.Write())!.Apply();
    }

    public DateTimeOffset? LastValidatedUtc
    {
        get => saved.LastValidatedUtc;
        set => saved.LastValidatedUtc = value;
    }

    /// <summary>Every saved song, the ones still waiting marked as not playable.</summary>
    public IReadOnlyList<Track> Load() =>
        [.. saved.Load(), .. Waiting().Select(track => track with { Availability = TrackAvailability.Unavailable })];

    /// <summary>The songs saved from the service in use now.</summary>
    public IReadOnlyList<Track> LoadCurrent() => saved.Load();

    public bool Contains(string trackId) => Load().Any(track => track.Id == trackId);

    public void Add(Track track)
    {
        if (IsFromBefore(track.Id))
        {
            Move = Move.TakeBack(track.Id);
            return;
        }

        saved.Add(track);
    }

    public IReadOnlyList<string> AddAll(IEnumerable<Track> tracks) => saved.AddAll(tracks);

    public void Remove(string trackId)
    {
        if (IsFromBefore(trackId))
        {
            Move = Move.LetGo(trackId);
            return;
        }

        saved.Remove(trackId);
    }

    public void Replace(Track track) => saved.Replace(track);

    /// <summary>
    /// Looks for each waiting song on the service in use now, one at a time. Returns what the old ids became, or null when
    /// nothing was found this time. A song not found waits and is looked for again another day.
    /// </summary>
    public async Task<StreamMove?> FindAgainAsync(IStreamingCatalog catalog, CancellationToken cancellationToken)
    {
        var waiting = Waiting();
        var found = 0;
        foreach (var track in waiting)
        {
            var match = StreamMove.Match(track, await catalog.SearchAsync($"{track.ArtistName} {track.Title}", cancellationToken));
            // Read again each time: the owner may have removed a song, or saved this one, while the search was out.
            if (match is null || !Move.Waits(track.Id))
            {
                continue;
            }

            saved.Add(match with { ArtRef = track.ArtRef, Bpm = track.Bpm });
            Move = Move.Found(track.Id, match.Id);
            found++;
        }

        if (waiting.Count > 0)
        {
            HeadLog.Info("Music", $"SAVED SONGS {found} of {waiting.Count} found on {StreamingService.Current.Name}"); // not copy: a log line
        }

        return found > 0 ? Move : null;
    }

    private IReadOnlyList<Track> Waiting()
    {
        if (before is null)
        {
            return [];
        }

        var move = Move;
        return [.. before.Load().Where(track => move.Waits(track.Id))];
    }

    private bool IsFromBefore(string trackId) =>
        !StreamingService.Current.Owns(trackId) && before?.Contains(trackId) == true;
}
