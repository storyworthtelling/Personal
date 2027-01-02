using Android.App;
using Android.Content;
using Android.Graphics;
using Android.OS;
using Android.Support.V4.Media;
using Android.Support.V4.Media.Session;
using Android.Views;
using AndroidX.Media;
using AndroidX.Media3.Session;
using Codex.Domain.Car;
using Codex.Domain.Music;
using Codex.Infrastructure.Wave;
using Codex.Ui;
using CarKeys = AndroidX.Media.Utils.MediaConstants;
using MediaController = AndroidX.Media3.Session.MediaController;

namespace Score;

/// <summary>
/// Score in the car (the owner's approved boards, Jan 2027). Android Auto binds this service, draws its own screens from
/// the pages it is handed (<see cref="CarBrowse"/>), and plays through the session kept here, which mirrors whichever of
/// <see cref="PlaybackService"/>'s two players is on: a car holds one session for the whole drive, and the service has two.
/// It is a service of its own, over the older media library Android Auto speaks, because Microsoft's binding of Media3 1.5
/// leaves out the call that lists a page.
///
/// <para>Nothing plays by itself: what was last on is shown paused, and Android Auto's own setting starts it, as it does
/// for any music app. Everything here runs on the main thread but the reads.</para>
/// </summary>
[Service(
    Name = Codex.Domain.Policy.PolicyContext.AudioPackage + ".CarService",
    Label = "Score",
    Exported = true)]
[IntentFilter(["android.media.browse.MediaBrowserService"])]
public class CarService : MediaBrowserServiceCompat
{
    private const string Tag = "Car"; // not copy: a log tag
    private const string NothingFound = "Nothing in your library matches that.";
    private const string NothingToPlay = "Nothing to pick up yet. Choose something from Music or Podcasts.";
    private const string DidNotStart = "That didn’t start. Try it again.";
    private const string DidNotPlay = "That can’t be played right now.";

    private static readonly TimeSpan TroubleStays = TimeSpan.FromSeconds(8);
    private static readonly TimeSpan StartWait = TimeSpan.FromSeconds(10);

    private const long SongActions = PlaybackStateCompat.ActionSkipToNext | PlaybackStateCompat.ActionSkipToPrevious;
    private const long Actions = PlaybackStateCompat.ActionPlay | PlaybackStateCompat.ActionPause | PlaybackStateCompat.ActionPlayPause
        | PlaybackStateCompat.ActionStop | PlaybackStateCompat.ActionSeekTo | PlaybackStateCompat.ActionPlayFromMediaId
        | PlaybackStateCompat.ActionPlayFromSearch | PlaybackStateCompat.ActionPrepare;

    private MediaSessionCompat? session;
    private global::Google.Common.Util.Concurrent.IListenableFuture? binding;
    private Handler? handler;
    private CarShelf? shelf;
    private CarNow? waiting;      // what was last on, shown paused until something plays
    private string? trouble;      // said on the car's screen until the next change
    private string shownId = string.Empty;
    private string? coverKey;
    private Bitmap? cover;
    private bool queued;          // a redraw is already on its way
    private bool said;            // who connected, logged once

    public override void OnCreate()
    {
        base.OnCreate();
        handler = new Handler(Looper.MainLooper!);
        session = new MediaSessionCompat(this, "ScoreCar") { Active = true }; // not copy: a session tag
        session.SetCallback(new Controls(this), handler);
        session.SetSessionActivity(PendingIntent.GetActivity(
            this, 0, new Intent(this, typeof(ScoreActivity)), PendingIntentFlags.Immutable | PendingIntentFlags.UpdateCurrent));
        SessionToken = session.SessionToken;

        CarArtProvider.Grant(this);
        CarLink.Changed += Redraw;

        // Holds Score's playback service up for the drive, so a tap has a player to start.
        var token = new SessionToken(this, new ComponentName(this, Java.Lang.Class.FromType(typeof(PlaybackService))));
        binding = new MediaController.Builder(this, token).SetApplicationLooper(Looper.MainLooper!)!.BuildAsync();
        Redraw();
        ReadShelf();
    }

    public override void OnDestroy()
    {
        HeadLog.Info(Tag, CarLog.Gone);
        CarLink.Changed -= Redraw;
        CarLink.Player?.SavePlace();
        if (binding is not null)
        {
            MediaController.ReleaseFuture(binding);
        }
        if (session is not null)
        {
            session.Active = false;
            session.Release();
            session = null;
        }
        base.OnDestroy();
    }

    // ---- The pages ----

    public override BrowserRoot? OnGetRoot(string clientPackageName, int clientUid, Bundle? rootHints)
    {
        if (!CarGuests.Welcome(clientPackageName, PackageName!))
        {
            return null;
        }
        if (!said && clientPackageName != PackageName)
        {
            said = true;
            HeadLog.Info(Tag, CarLog.Connected(clientPackageName));
        }

        // Getting in the car: what was on a speaker at home waits on the phone for the car to play it.
        if (clientPackageName == CarGuests.AndroidAuto && Speakers.Current is not null)
        {
            handler!.Post(() => Speakers.ComeHome(play: false));
        }

        var extras = new Bundle();
        extras.PutBoolean(CarKeys.BrowserServiceExtrasKeySearchSupported, true);
        extras.PutInt(CarKeys.DescriptionExtrasKeyContentStyleBrowsable, CarKeys.DescriptionExtrasValueContentStyleGridItem);
        extras.PutInt(CarKeys.DescriptionExtrasKeyContentStylePlayable, CarKeys.DescriptionExtrasValueContentStyleListItem);
        return new BrowserRoot(CarIds.Root, extras);
    }

    public override void OnLoadChildren(string parentId, Result result) => Answer(result, held => CarBrowse.Children(held, parentId));

    public override void OnSearch(string query, Bundle? extras, Result result) => Answer(result, held => CarBrowse.Search(held, query));

    // Read off the main thread and answered on it; a read that fails answers an empty page rather than leaving the car waiting.
    private void Answer(Result result, Func<CarShelf, IReadOnlyList<CarItem>> page)
    {
        result.Detach();
        Task.Run(() =>
        {
            IReadOnlyList<CarItem> items = [];
            CarShelf? read = null;
            try
            {
                read = CarReads.Shelf(this);
                items = page(read);
            }
            catch (Exception e)
            {
                HeadLog.Quiet(Tag, "CAR a page wouldn’t read", e);
            }
            handler?.Post(() =>
            {
                shelf = read ?? shelf;
                result.SendResult(new Android.Runtime.JavaList<MediaBrowserCompat.MediaItem>(items.Select(Row)));
            });
        });
    }

    private MediaBrowserCompat.MediaItem Row(CarItem item)
    {
        var extras = new Bundle();
        extras.PutInt(CarKeys.DescriptionExtrasKeyContentStyleSingleItem, item.Look switch
        {
            CarLook.Grid => CarKeys.DescriptionExtrasValueContentStyleGridItem,
            CarLook.Mark => CarKeys.DescriptionExtrasValueContentStyleCategoryGridItem,
            _ => CarKeys.DescriptionExtrasValueContentStyleListItem,
        });
        if (item.Group is { } group)
        {
            extras.PutString(CarKeys.DescriptionExtrasKeyContentStyleGroupTitle, group);
        }
        if (item.Heard is { } heard)
        {
            extras.PutInt(CarKeys.DescriptionExtrasKeyCompletionStatus, heard >= 1
                ? CarKeys.DescriptionExtrasValueCompletionStatusFullyPlayed
                : CarKeys.DescriptionExtrasValueCompletionStatusPartiallyPlayed);
            extras.PutDouble(CarKeys.DescriptionExtrasKeyCompletionPercentage, heard);
        }

        var words = new MediaDescriptionCompat.Builder()
            .SetMediaId(item.Id)!
            .SetTitle(item.Title)!
            .SetSubtitle(item.Subtitle)!
            .SetExtras(extras)!;
        if (item.Art is { } art)
        {
            words.SetIconUri(CarArtProvider.For(this, art));
        }
        else if (Mark(item.Mark) is { } mark)
        {
            words.SetIconUri(Android.Net.Uri.Parse($"{ContentResolver.SchemeAndroidResource}://{PackageName}/drawable/{mark}"));
        }
        return new MediaBrowserCompat.MediaItem(
            words.Build()!, item.Opens ? MediaBrowserCompat.MediaItem.FlagBrowsable : MediaBrowserCompat.MediaItem.FlagPlayable);
    }

    // not copy: drawable names, which IconStudio writes (GlyphDrawables)
    private static string? Mark(CarMark mark) => mark switch
    {
        CarMark.Playing => "glyph_play_circle",
        CarMark.Music => "glyph_note",
        CarMark.Podcasts => "glyph_microphone",
        CarMark.Artists => "glyph_figure",
        CarMark.Albums => "glyph_card_stack",
        CarMark.Genres => "glyph_list",
        _ => null,
    };

    // ---- What is playing ----

    private CarNow Now => CarLink.Player?.Now() is { Holds: true } now ? now : waiting ?? CarNow.Nothing;

    // A player says several things at once; the car is told once.
    private void Redraw()
    {
        if (queued)
        {
            return;
        }
        queued = true;
        handler?.Post(() =>
        {
            queued = false;
            Draw();
        });
    }

    private void Draw()
    {
        if (session is null)
        {
            return;
        }

        var now = Now;
        if (now.MediaId != shownId)
        {
            shownId = now.MediaId;
            trouble = null;
            cover = null;
            coverKey = now.Holds ? now.FeedId is { } feed ? CarArt.Show(feed) : CarArt.Song(now.MediaId) : null;
            ReadCover(coverKey);
            ReadShelf(); // what follows has moved on
        }

        session.SetMetadata(now.Holds ? Words(now) : null);
        session.SetPlaybackState(State(now));
    }

    private MediaMetadataCompat Words(CarNow now)
    {
        var words = new MediaMetadataCompat.Builder()
            .PutString(MediaMetadataCompat.MetadataKeyMediaId, now.MediaId)!
            .PutString(MediaMetadataCompat.MetadataKeyTitle, now.Title)!
            .PutString(MediaMetadataCompat.MetadataKeyArtist, now.FeedId is { } feed ? shelf?.ShowName(feed) : now.Artist)!
            .PutString(MediaMetadataCompat.MetadataKeyAlbum, now.Album)!
            .PutLong(MediaMetadataCompat.MetadataKeyDuration, now.Duration > TimeSpan.Zero ? (long)now.Duration.TotalMilliseconds : -1)!;
        if (coverKey is { } key)
        {
            words.PutString(MediaMetadataCompat.MetadataKeyAlbumArtUri, CarArtProvider.For(this, key).ToString());
        }
        if (cover is not null)
        {
            words.PutBitmap(MediaMetadataCompat.MetadataKeyAlbumArt, cover);
        }
        return words.Build()!;
    }

    private PlaybackStateCompat State(CarNow now)
    {
        var said = trouble ?? (now.Failed ? DidNotPlay : null);
        var state = new PlaybackStateCompat.Builder()
            .SetActions(now.Side == CarSide.Music ? Actions | SongActions : Actions)!
            .SetState(
                said is not null && (now.Failed || !now.Holds) ? PlaybackStateCompat.StateError
                : now.Playing ? PlaybackStateCompat.StatePlaying
                : now.Loading ? PlaybackStateCompat.StateBuffering
                : PlaybackStateCompat.StatePaused,
                (long)now.Position.TotalMilliseconds,
                now.Playing ? now.Speed : 0f)!;
        if (said is not null) // beside a run that goes on, the car shows it in passing
        {
            state.SetErrorMessage(PlaybackStateCompat.ErrorCodeAppError, said);
        }
        if (now.Holds)
        {
            var other = now.Side == CarSide.Music ? CarSide.Podcasts : CarSide.Music;
            foreach (var button in CarControls.For(now.Side, shelf?.Queue(other).Count > 0, now.Shuffles, now.Shuffled, now.Speed))
            {
                state.AddCustomAction(new PlaybackStateCompat.CustomAction.Builder(button.Act.ToString(), button.Words, Icon(button.Act, now)).Build());
            }
        }
        return state.Build()!;
    }

    // Media3's own player marks, which Score's package carries, and the two tab glyphs for the way across.
    private static int Icon(CarAct act, CarNow now) => act switch
    {
        CarAct.ToPodcasts => Resource.Drawable.glyph_microphone,
        CarAct.ToMusic => Resource.Drawable.glyph_note,
        _ => CommandButton.GetIconResIdForIconConstant(act switch
        {
            CarAct.Back => CommandButton.IconSkipBack15,
            CarAct.Forward => CommandButton.IconSkipForward30,
            CarAct.Shuffle => now.Shuffled ? CommandButton.IconShuffleOn : CommandButton.IconShuffleOff,
            CarAct.Radio => CommandButton.IconRadio,
            _ => now.Speed switch
            {
                1.0f => CommandButton.IconPlaybackSpeed10,
                1.2f => CommandButton.IconPlaybackSpeed12,
                1.5f => CommandButton.IconPlaybackSpeed15,
                2.0f => CommandButton.IconPlaybackSpeed20,
                _ => CommandButton.IconPlaybackSpeed,
            },
        }),
    };

    private void ReadCover(string? key)
    {
        if (key is null)
        {
            return;
        }
        Task.Run(() =>
        {
            var picture = CarPictures.Find(this, key) is { } path ? BitmapFactory.DecodeFile(path) : null;
            handler?.Post(() =>
            {
                if (picture is not null && key == coverKey)
                {
                    cover = picture;
                    Redraw();
                }
            });
        });
    }

    // The shelf as it is now: what waits to be picked up, and Now Playing's page, which follows the run.
    private void ReadShelf() => Task.Run(() =>
    {
        try
        {
            var read = CarReads.Shelf(this);
            var last = CarStarts.Resume(read, DateTimeOffset.Now);
            handler?.Post(() =>
            {
                shelf = read;
                waiting = last is null ? null : Waiting(read, last);
                NotifyChildrenChanged(CarIds.NowPlaying);
                Redraw();
            });
        }
        catch (Exception e)
        {
            HeadLog.Quiet(Tag, "CAR the shelf wouldn’t read", e);
        }
    });

    private static CarNow Waiting(CarShelf shelf, CarStart last)
    {
        var id = last.Ids[last.Index];
        return last.Side == CarSide.Music && shelf.Song(id) is { } song
            ? CarNow.Nothing with { MediaId = id, Title = song.DisplayTitle, Artist = song.DisplayArtist, Album = song.DisplayAlbum, Position = last.From, Duration = song.Duration }
            : shelf.Episode(id) is { } episode
            ? CarNow.Nothing with { MediaId = id, Title = episode.Title, FeedId = episode.FeedId, Position = last.From, Duration = episode.Duration ?? TimeSpan.Zero }
            : CarNow.Nothing;
    }

    // ---- Starting something ----

    private async void Start(Func<CarShelf, CarStart?> choose, string how, string none)
    {
        try
        {
            trouble = null;
            var (outcome, read) = await CarStarter.RunAsync(this, choose, how);
            shelf = read ?? shelf;
            if (outcome != CarOutcome.Started)
            {
                Say(outcome == CarOutcome.Nothing ? none : DidNotStart);
                return;
            }
            Redraw();
        }
        catch (Exception e)
        {
            HeadLog.Quiet(Tag, "CAR a start stopped", e);
            Say(DidNotStart);
        }
    }

    private void Say(string words)
    {
        trouble = words;
        Redraw();
        handler?.PostDelayed(() =>
        {
            if (trouble == words)
            {
                trouble = null;
                Redraw();
            }
        }, (long)TroubleStays.TotalMilliseconds);
    }

    private async void Act(PlayerAct act, TimeSpan position = default)
    {
        try
        {
            await ScorePlayers.ActAsync(new ActOnPlayer(act, Position: position), StartWait);
        }
        catch (Exception e)
        {
            HeadLog.Quiet(Tag, "CAR a control stopped", e);
        }
    }

    private void PickUp(CarSide? side, string how) => Start(held => CarStarts.Resume(held, DateTimeOffset.Now, side), how, NothingToPlay);

    private void Play()
    {
        if (CarLink.Player?.Now() is { Holds: true, Failed: false })
        {
            trouble = null;
            Act(PlayerAct.Play);
            return;
        }
        PickUp(null, "Play");
    }

    private void Jump(TimeSpan by)
    {
        var now = Now;
        Act(PlayerAct.Seek, CarControls.Jump(now.Position, now.Duration, by));
    }

    // An episode's skips are its jumps, on the steering wheel too.
    private void Skip(bool ahead)
    {
        if (Now.Side == CarSide.Podcasts)
        {
            Jump(ahead ? CarControls.ForwardBy : -CarControls.BackBy);
        }
        else
        {
            Act(ahead ? PlayerAct.Next : PlayerAct.Previous);
        }
    }

    private void Press(string action)
    {
        if (!Enum.TryParse<CarAct>(action, out var act) || CarLink.Player is not { } player)
        {
            return;
        }

        var now = Now;
        switch (act)
        {
            case CarAct.Back:
                Jump(-CarControls.BackBy);
                break;
            case CarAct.Forward:
                Jump(CarControls.ForwardBy);
                break;
            case CarAct.ToMusic:
                PickUp(CarSide.Music, "the switch");
                break;
            case CarAct.ToPodcasts:
                PickUp(CarSide.Podcasts, "the switch");
                break;
            case CarAct.Shuffle:
                player.SetShuffle(!now.Shuffled);
                break;
            case CarAct.Radio:
                // The song plays on from where it is, with songs like it behind it.
                Start(
                    held => CarStarts.Radio(held, now.MediaId, TasteProfile.Empty, Random.Shared) is { } radio ? radio with { From = now.Position } : null,
                    "Radio", NothingFound);
                break;
            case CarAct.Speed when now.FeedId is { } feed:
                var speed = CarControls.NextSpeed(now.Speed);
                player.SetSpeed(speed);
                Task.Run(() => CarReads.KeepSpeed(this, feed, speed));
                break;
        }
    }

    private sealed class Controls(CarService car) : MediaSessionCompat.Callback
    {
        public override void OnPlay() => car.Play();

        public override void OnPause() => car.Act(PlayerAct.Pause);

        public override void OnStop() => car.Act(PlayerAct.Pause);

        public override void OnSeekTo(long pos) => car.Act(PlayerAct.Seek, TimeSpan.FromMilliseconds(pos));

        public override void OnSkipToNext() => car.Skip(ahead: true);

        public override void OnSkipToPrevious() => car.Skip(ahead: false);

        public override void OnPlayFromMediaId(string? mediaId, Bundle? extras)
        {
            if (mediaId is not null)
            {
                car.Start(held => CarStarts.For(held, mediaId, DateTimeOffset.Now, Random.Shared), "a tap", DidNotStart);
            }
        }

        public override void OnPlayFromSearch(string? query, Bundle? extras)
        {
            var ask = CarStarter.Heard(query, extras);
            car.Start(held => CarStarts.Asked(held, ask, DateTimeOffset.Now, Random.Shared), "a spoken ask", ask.IsEmpty ? NothingToPlay : NothingFound);
        }

        public override void OnCustomAction(string? action, Bundle? extras) => car.Press(action ?? string.Empty);

        // The platform drops a skip key the state doesn't offer, and an episode offers none: its jumps sit there instead.
        public override bool OnMediaButtonEvent(Intent? mediaButtonEvent)
        {
#pragma warning disable CA1422, CS0618 // the typed overload binds the same value
            var key = mediaButtonEvent?.GetParcelableExtra(Intent.ExtraKeyEvent) as KeyEvent;
#pragma warning restore CA1422, CS0618
            if (key is null || key.KeyCode is not (Keycode.MediaNext or Keycode.MediaPrevious))
            {
                return base.OnMediaButtonEvent(mediaButtonEvent);
            }
            if (key.Action == KeyEventActions.Down && key.RepeatCount == 0)
            {
                car.Skip(ahead: key.KeyCode == Keycode.MediaNext);
            }
            return true;
        }
    }
}
