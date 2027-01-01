using Android.Content;
using Android.OS;
using Android.Provider;
using Codex.Domain.Car;
using Codex.Domain.Music;
using Codex.Ui;

namespace Score;

internal enum CarOutcome
{
    Started,
    Nothing,
    Refused,
}

/// <summary>
/// Puts something on for the car or a spoken ask, as Score's own screens do: the run being left keeps its place, the new
/// one starts and is stored, and its listening is counted. Called on the main thread; the reads leave it.
/// </summary>
internal static class CarStarter
{
    private const string Tag = "Car"; // not copy: a log tag

    private static readonly TimeSpan Wait = TimeSpan.FromSeconds(10);

    public static async Task<(CarOutcome Outcome, CarShelf? Shelf)> RunAsync(
        Context context, Func<CarShelf, CarStart?> choose, string how)
    {
        CarLink.Player?.SavePlace(); // written down before the shelf is read, so a switch back lands where it was
        var (shelf, start, built) = await Task.Run(() =>
        {
            var held = CarReads.Shelf(context);
            var chosen = choose(held);
            return (held, chosen, chosen is null ? null : CarReads.Build(context, held, chosen));
        });
        if (start is null || built is null)
        {
            HeadLog.Info(Tag, CarLog.Nothing(how));
            return (CarOutcome.Nothing, shelf);
        }

        using (await ScorePlayers.ConnectAsync(context, Wait))
        {
            if (!await ScorePlayers.StartAsync(built, Wait))
            {
                HeadLog.Warn(Tag, CarLog.Refused(how));
                return (CarOutcome.Refused, shelf);
            }
        }

        HeadLog.Info(Tag, CarLog.Started(start, how));
        CarReads.Keep(context, start);
        if (start.Side == CarSide.Music)
        {
            ListeningHandoffs.Leave(new Handoff(
                HandoffKind.Begin, start.Ids[start.Index], CarReads.Songs(shelf, start), start.Index, start.From, DateTimeOffset.UtcNow));
        }
        return (CarOutcome.Started, shelf);
    }

    public static CarAsk Heard(string? query, Bundle? extras) => new(
        query,
        extras?.GetString(MediaStore.ExtraMediaTitle),
        extras?.GetString(MediaStore.ExtraMediaArtist),
        extras?.GetString(MediaStore.ExtraMediaAlbum),
#pragma warning disable CA1422 // no longer named for apps, and still what the Assistant sends
        extras?.GetString(MediaStore.ExtraMediaPlaylist),
#pragma warning restore CA1422
        extras?.GetString(MediaStore.ExtraMediaGenre));
}
