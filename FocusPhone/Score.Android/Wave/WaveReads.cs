using Android.Content;
using Codex.Domain.Audio;
using Codex.Infrastructure.Wave;
using Codex.Ui;
using Watch.Domain.Wave;

namespace Score;

/// <summary>
/// What Score holds when the wrist asks (P14 C2), read from the stores Score's own screens read: the catalogue cache, the
/// saved TIDAL tracks, the playlists, the subscriptions and their cached episodes, the two queue stores and the edit kept
/// beside each, the progress book, the podcast settings and the equalizer. The library is read once and reused for
/// <see cref="WaveReplies.LibraryLife"/>, so the pages the wrist gathers come from one edition. Off the main thread: every
/// read is a database or a store.
/// </summary>
internal static class WaveReads
{
    private const string Tag = "Wave";  // not copy: a log tag

    private static readonly object Gate = new();
    private static WaveLibrary? library;
    private static DateTimeOffset readAt;

    public static ScoreReads For(Context context, PlayerState? player) => new(
        () => Library(context),
        medium => Queue(context, medium).Load(),
        medium => Queue(context, medium).LoadEdit(),
        () => new PlaybackProgressStore(context).Load(),
        () => player,
        () => new PlaybackSettingsStore(context).Load(),
        () => new EqualizerStore(context).LoadLibrary()?.Active,
        medium => Queue(context, medium).LoadChangedAt());

    /// <summary>The library, read now or reused from a read made in the last minute.</summary>
    public static WaveLibrary Library(Context context)
    {
        var now = DateTimeOffset.UtcNow;
        lock (Gate)
        {
            if (library is { } held && WaveReplies.Fresh(readAt, now))
            {
                return held;
            }
        }

        var progress = new PlaybackProgressStore(context).Load();
        IReadOnlyList<Codex.Domain.Music.Track> owned;
        IReadOnlyList<Codex.Domain.Music.Track> streamed;
        using (var database = MusicDatabase.Open(context))
        {
            owned = database.Catalog.LoadAll();
            streamed = Codex.Domain.Music.Tempos.Fill(new SavedTidalTracksStore(context).Load(), database.Catalog.Tempos.LoadAll());
        }
        var episodes = new EpisodeCacheStore(context).Load().Episodes;
        var played = PodcastShelf.DoneEpisodes(episodes, new PodcastStore(context).ListenedIds, new PlaybackProgressBook(progress));
        var read = new WaveLibrary(new ScoreShelf(
            owned, streamed, new PlaylistStore(context).Load(), new SubscriptionStore(context).Load(), episodes, [.. played]));

        lock (Gate)
        {
            library = read;
            readAt = now;
        }
        return read;
    }

    /// <summary>The picture behind an art ask, by Score's own precedence.</summary>
    public static Func<ArtAsk, WaveLibrary, string?> Art(Context context)
    {
        var overrides = new ArtworkOverrideStore(context);
        var shows = new PodcastArtworkCache(context);
        return (ask, held) => ArtRelay.PictureFor(ask, held, overrides.Resolve, shows.ExistingPath);
    }

    /// <summary>
    /// What a queue turn keeps before it is answered: the order heard (a podcast order is what was put in by hand, so the
    /// standing arrangement keeps it at the front), the edit, and the places the watch reached, through the running service
    /// (whose book is the one it saves) or else straight into the store.
    /// </summary>
    public static async Task KeepAsync(Context context, QueueTurn turn, TimeSpan left)
    {
        var store = Queue(context, turn.Medium);
        if (turn.Order is { } order)
        {
            store.Save(order);
            if (turn.Medium == WaveMedium.Podcast)
            {
                store.SavePinned(order);
            }
        }
        if (turn.KeepEdit)
        {
            store.SaveEdit(turn.Held);
        }
        if (turn.Resumes.Count > 0 && !await ScorePlayers.ResumedAsync(turn.Resumes, left))
        {
            var progress = new PlaybackProgressStore(context);
            var book = new PlaybackProgressBook(progress.Load());
            Record(book, turn.Resumes);
            progress.Save(book.Export());
        }
    }

    /// <summary>Places the watch reached, into a progress book: each keeps the length the book already knew for it.</summary>
    public static void Record(PlaybackProgressBook book, IReadOnlyList<ResumePoint> resumes)
    {
        var lengths = book.Export().ToDictionary(entry => entry.MediaId, entry => entry.Duration, StringComparer.Ordinal);
        foreach (var point in resumes)
        {
            book.Record(point.MediaId, point.Position, lengths.GetValueOrDefault(point.MediaId), point.At);
        }
    }

    /// <summary>
    /// The start the wrist asked for, from Score's own items and settings: a track at speed one with no skip-silence, as
    /// Score's music starts; an episode at its show's own (<c>PodcastsArea</c>). Null when an item is no longer there.
    /// </summary>
    public static PhoneStart? Start(Context context, StartOnPhone plan, WaveLibrary held)
    {
        var items = new List<AndroidX.Media3.Common.MediaItem>();
        foreach (var mediaId in plan.MediaIds)
        {
            if (held.Item(mediaId) is not { } item)
            {
                HeadLog.Warn(Tag, "WAVE a start from the wrist named an item no longer in the library");
                return null;
            }
            if (plan.Medium == WaveMedium.Music && held.Track(item.Id) is { } track)
            {
                items.Add(ScoreMediaItems.ForTrack(track));
            }
            else if (plan.Medium == WaveMedium.Podcast && held.Episode(item.Id) is { } episode)
            {
                items.Add(ScoreMediaItems.ForEpisode(episode));
            }
            else
            {
                return null;
            }
        }

        if (plan.Medium == WaveMedium.Music)
        {
            return new PhoneStart(items, plan.Index, plan.From, 1.0f, false, plan.Play);
        }
        var starting = held.Episode(held.Item(plan.MediaIds[plan.Index])!.Value.Id)!;
        var settings = new PlaybackSettingsStore(context).Load().For(starting.FeedId);
        return new PhoneStart(items, plan.Index, plan.From, settings.Speed, settings.SkipSilence, plan.Play);
    }

    /// <summary>The tracks of a music start, for the phone's listening recorder.</summary>
    public static IReadOnlyList<Codex.Domain.Music.Track> Tracks(StartOnPhone plan, WaveLibrary held) =>
        [.. plan.MediaIds.Select(mediaId => held.Item(mediaId) is { } item ? held.Track(item.Id) : null).OfType<Codex.Domain.Music.Track>()];

    private static QueueStore Queue(Context context, WaveMedium medium) =>
        medium == WaveMedium.Music ? QueueStore.ForMusic(context) : QueueStore.ForPodcasts(context);
}
