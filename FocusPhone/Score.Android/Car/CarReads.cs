using Android.Content;
using AndroidX.Media3.Common;
using Codex.Domain.Audio;
using Codex.Domain.Car;
using Codex.Domain.Music;
using Codex.Ui;

namespace Score;

/// <summary>
/// What the car is shown, read from the stores Score's own screens read, and what a start from the car hands the player.
/// The library is held a few minutes, since a page is opened with every tap; the queues, the places and what is played are
/// read each time. Off the main thread: every read is a database or a store.
/// </summary>
internal static class CarReads
{
    private static readonly TimeSpan LibraryLife = TimeSpan.FromMinutes(5);
    private static readonly object Gate = new();
    private static MusicCatalog? catalog;
    private static CarShelf? last;
    private static DateTimeOffset readAt;

    public static CarShelf Shelf(Context context)
    {
        var progress = new PlaybackProgressStore(context).Load();
        var episodes = new EpisodeCacheStore(context).Load().Episodes;
        return last = new CarShelf(
            Catalog(context),
            new PlaylistStore(context).Load(),
            new SubscriptionStore(context).Load(),
            episodes,
            PodcastShelf.DoneEpisodes(episodes, new PodcastStore(context).ListenedIds, new PlaybackProgressBook(progress)),
            QueueStore.ForMusic(context).Load(),
            QueueStore.ForPodcasts(context).Load(),
            progress);
    }

    /// <summary>The shelf as last read: a page's pictures are asked for one by one, and each needs only its names.</summary>
    public static CarShelf Held(Context context) => last ?? Shelf(context);

    /// <summary>The start as the player takes it: a song at speed one, an episode at its show's own, as Score's screens do.</summary>
    public static PhoneStart Build(Context context, CarShelf shelf, CarStart start)
    {
        if (start.Side == CarSide.Music)
        {
            return new PhoneStart(
                [.. Songs(shelf, start).Select(ScoreMediaItems.ForTrack)], start.Index, start.From, 1.0f, SkipSilence: false, Play: true);
        }

        var episodes = start.Ids.Select(id => shelf.Episode(id)!).ToList();
        var settings = new PlaybackSettingsStore(context).Load().For(episodes[start.Index].FeedId);
        return new PhoneStart(
            [.. episodes.Select(ScoreMediaItems.ForEpisode)], start.Index, start.From, settings.Speed, settings.SkipSilence, Play: true);
    }

    public static IReadOnlyList<Track> Songs(CarShelf shelf, CarStart start) => [.. start.Ids.Select(id => shelf.Song(id)!)];

    /// <summary>
    /// Stores a run the car put on, as Score's screens do: the music run with its radio's song, or the episodes, the one
    /// asked for kept as put in by hand so the standing arrangement leaves it there to come back to.
    /// </summary>
    public static void Keep(Context context, CarStart start)
    {
        if (!start.Keeps)
        {
            return;
        }

        if (start.Side == CarSide.Music)
        {
            var music = QueueStore.ForMusic(context);
            music.Save(start.Ids);
            music.SaveRadioSeed(start.RadioSeed);
            return;
        }

        var podcasts = QueueStore.ForPodcasts(context);
        podcasts.Save(start.Ids);
        var asked = start.Ids[start.Index];
        podcasts.SavePinned([asked, .. podcasts.LoadPinned().Where(id => id != asked)]);
    }

    /// <summary>A show's speed, kept as Playing keeps it.</summary>
    public static void KeepSpeed(Context context, string feedId, float speed)
    {
        var store = new PlaybackSettingsStore(context);
        var settings = store.Load();
        store.Save(settings.With(feedId, settings.For(feedId).WithSpeed(speed)));
    }

    private static MusicCatalog Catalog(Context context)
    {
        lock (Gate)
        {
            if (catalog is { } held && DateTimeOffset.UtcNow - readAt < LibraryLife)
            {
                return held;
            }

            using var database = MusicDatabase.Open(context);
            var streamed = Tempos.Fill(new SavedStreams(context).Load(), database.Catalog.Tempos.LoadAll());
            catalog = new MusicCatalog(LibraryMerge.Merge(database.Catalog.LoadAll(), streamed));
            readAt = DateTimeOffset.UtcNow;
            return catalog;
        }
    }
}
