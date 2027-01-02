using Android.Content;
using Codex.Domain.Music;
using Codex.Infrastructure.Music;
using Codex.Ui;

namespace Score;

/// <summary>
/// The streamed half of the library: the songs saved from the service Score uses now, and those saved from the others that
/// haven't been found again here yet. A song still waiting is shown and can't be played, so nothing the owner saved
/// goes missing without a word; the other services' own files are only ever read.
/// </summary>
public sealed class SavedStreams(Context context)
{
    private const string MovePreferences = "streamMove"; // not copy: a preferences file

    private readonly SavedStreamTracksStore saved = new(context, StreamingService.Current.SavedSongs);
    private readonly IReadOnlyList<SavedStreamTracksStore> elsewhere =
        [.. StreamingService.Current.SavedElsewhere.Select(name => new SavedStreamTracksStore(context, name))];
    private readonly string moveKey = StreamingService.Current.MoveKey;
    private readonly int searchesADay = StreamingService.Current.SearchesADay;

    private ISharedPreferences Prefs => context.GetSharedPreferences(MovePreferences, FileCreationMode.Private)!;

    private StreamMove Move
    {
        get => StreamMove.Read(Prefs.GetString(moveKey, null));
        set => Prefs.Edit()!.PutString(moveKey, value.Write())!.Apply();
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

    public bool Contains(string trackId) =>
        saved.Contains(trackId) || (IsFromElsewhere(trackId) && Waiting().Any(track => track.Id == trackId));

    public void Add(Track track)
    {
        if (IsFromElsewhere(track.Id))
        {
            Move = SameElsewhere(track.Id).Aggregate(Move, (move, id) => move.TakeBack(id));
            return;
        }

        saved.Add(track);
    }

    public IReadOnlyList<string> AddAll(IEnumerable<Track> tracks) => saved.AddAll(tracks);

    public void Remove(IReadOnlyList<string> trackIds)
    {
        foreach (var trackId in trackIds.Where(IsFromElsewhere).ToList())
        {
            Move = SameElsewhere(trackId).Aggregate(Move, (move, id) => move.LetGo(id));
        }

        saved.Remove(trackIds);
    }

    public void SetArt(IReadOnlyList<string> trackIds, string artRef) => saved.SetArt(trackIds, artRef);

    public void SetAvailability(IReadOnlyList<(string Id, TrackAvailability Availability)> changes) => saved.SetAvailability(changes);

    /// <summary>
    /// Looks for each waiting song on the service in use now, one at a time. Returns what the old ids became, or null when
    /// nothing was found this time. A song not found waits and is looked for again another day.
    /// </summary>
    public async Task<StreamMove?> FindAgainAsync(IStreamingCatalog catalog, CancellationToken cancellationToken)
    {
        var known = SettleKnown() is not null;
        var waiting = Waiting();
        var found = 0;
        foreach (var track in waiting.Take(searchesADay))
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

        // The same song may have waited under more than one service's id.
        if (found > 0)
        {
            SettleKnown();
        }

        if (waiting.Count > 0)
        {
            HeadLog.Info("Music", $"SAVED SONGS {found} of {waiting.Count} found on {StreamingService.Current.Name}"); // not copy: a log line
        }

        return found > 0 || known ? Move : null;
    }

    /// <summary>
    /// Pairs each waiting song with the one already saved here, which costs no search: going back to a service finds the
    /// songs left there. Returns what the ids became, or null when none was paired.
    /// </summary>
    public StreamMove? SettleKnown()
    {
        var here = new SongIndex(saved.Load());
        var before = Move;
        var pairs = AllElsewhere().Where(track => before.Waits(track.Id))
            .Select(track => (Old: track.Id, New: StreamMove.Match(track, here)?.Id))
            .Where(pair => pair.New is not null)
            .ToList();
        if (pairs.Count == 0)
        {
            return null;
        }

        return Move = pairs.Aggregate(before, (move, pair) => move.Found(pair.Old, pair.New!));
    }

    // One saved on two services waits once, or the library would show it twice.
    private IReadOnlyList<Track> Waiting()
    {
        var move = Move;
        var waiting = new List<Track>();
        var seen = new SongIndex([]);
        foreach (var track in AllElsewhere().Where(track => move.Waits(track.Id)))
        {
            if (StreamMove.Match(track, seen) is null)
            {
                waiting.Add(track);
                seen.Add(track);
            }
        }

        return waiting;
    }

    private IEnumerable<Track> AllElsewhere() => elsewhere.SelectMany(store => store.Load());

    private IReadOnlyList<string> SameElsewhere(string trackId)
    {
        var all = AllElsewhere().ToList();
        return all.Find(track => track.Id == trackId) is { } track
            ? [.. all.Where(other => other.Id == trackId || StreamMove.Match(track, [other]) is not null).Select(other => other.Id)]
            : [trackId];
    }

    private bool IsFromElsewhere(string trackId) =>
        !saved.Contains(trackId) && elsewhere.Any(store => store.Contains(trackId));
}
