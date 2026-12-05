using Android.App;
using Android.Content;
using AndroidX.Concurrent.Futures;
using AndroidX.Wear.Tiles;
using Google.Common.Util.Concurrent;
using Watch.Domain;
using Watch.Domain.Design;
using Watch.Domain.Wave;
using Watch.Ui.Wear;

namespace Wave.Wear;

/// <summary>
/// The Now playing tile (P14 C5, W-6.1.7, A72; mock: Tile: Now playing), reached by swiping from the face (A35). When the system
/// asks for it, it reads what Wave holds and asks Score what the phone plays, as Now playing does, within the link's own bounds,
/// and answers with one picture: the wave bright as far as it played, as tall as the volume, flat when paused, the title under
/// it and where it plays (<see cref="NowPlayingTile"/>). A tap on the wave pauses or plays, as Now playing's own tap does, acted
/// on once by the tap's id; a tap anywhere else opens Now playing. It holds nothing of its own but the last few pictures, in
/// memory, for the system to read by their version; the player asks it to be drawn again (<see cref="Refresh"/>).
///
/// <para>Built with the Tiles library's own layout builders, as Dash's People waiting tile is: Microsoft's binding of
/// ProtoLayout has no <c>DimensionBuilders</c>, so none of its elements can be given a size.</para>
/// </summary>
// The Tiles library's own layout builders are marked obsolete in favour of ProtoLayout's, which this binding can't size (above):
// the choice is deliberate, so the warning is set aside here and nowhere else.
#pragma warning disable CS0618
[Service(Name = WatchIdentity.WaveTileName, Exported = true, Permission = "com.google.android.wearable.permission.BIND_TILE_PROVIDER", Label = WaveWords.NowPlaying, Icon = "@mipmap/ic_launcher")] // not copy: the platform's permission
[IntentFilter([TileService.ActionBindTileProvider])]
[MetaData("androidx.wear.tiles.PREVIEW", Resource = "@mipmap/ic_launcher")] // not copy: the Tiles library's own preview key
public sealed class NowPlayingTileService : TileService
{
    private const string PictureId = "wave"; // not copy: the tile's one picture, by its resource id
    private const int Kept = 4;

    private static readonly object Gate = new();
    private static readonly LinkedList<(string Version, byte[] Png, int Width, int Height)> Pictures = new();
    private static string? handled;

    /// <summary>Asks the system to draw the tile again; the system decides when, and may wait a moment.</summary>
    public static void Refresh(Context context)
    {
        try
        {
            TileService.GetUpdater(context)!.RequestUpdate(Java.Lang.Class.FromType(typeof(NowPlayingTileService)));
        }
        catch (Java.Lang.Exception failure)
        {
            WaveLog.Quiet("WAVE the tile couldn’t be asked to draw again", failure);
        }
    }

    protected override IListenableFuture OnTileRequest(RequestBuilders.TileRequest? p0)
    {
        var device = p0?.DeviceConfiguration;
        var widthDp = device?.ScreenWidthDp ?? 0;
        var heightDp = device?.ScreenHeightDp ?? 0;
        var density = device?.ScreenDensity ?? 1;
        var clicked = p0?.CurrentState?.LastClickableId;
        var context = ApplicationContext ?? this;
        return Answer(completer => Task.Run(async () =>
        {
            if (Claim(clicked))
            {
                var (before, shown) = await SceneAsync(context);
                await CarryAsync(context, NowPlayingTile.Toggle(before, shown, WaveSession.NewAct()));
            }
            var (scene, face) = await SceneAsync(context);
            // A tap that would start the player while it is down opens Now playing instead: Android refuses a service started
            // from a tile with nothing in front (the release C fix round, finding 6).
            var opens = NowPlayingTile.TapOpens(NowPlayingTile.Toggle(scene, face, WaveSession.NewAct()), WavePlayerService.Current is not null);
            return (Face: NowPlayingTile.Of(face), Opens: opens);
        }).ContinueWith(asked =>
        {
            try
            {
                completer.Set(Tile(context, asked.Result.Face, asked.Result.Opens, widthDp, heightDp, density));
            }
            catch (Exception failure)
            {
                WaveLog.Quiet("WAVE the tile couldn’t be drawn", failure);
                completer.SetException(new Java.Lang.IllegalStateException("The Now playing tile couldn’t be drawn.")); // not copy: for the platform's log
            }
        }, TaskScheduler.Default));
    }

    protected override IListenableFuture OnTileResourcesRequest(RequestBuilders.ResourcesRequest? requestParams) =>
        Answer(completer => completer.Set(PictureFor(requestParams?.Version ?? string.Empty)));

    // A tap on the wave not yet acted on, claimed so a request that brings it again doesn't act twice.
    private static bool Claim(string? clicked)
    {
        lock (Gate)
        {
            if (!NowPlayingTile.IsToggle(clicked, handled))
            {
                return false;
            }
            handled = clicked;
            return true;
        }
    }

    // What Now playing would show now: the watch's player read on the main thread, the phone asked when the watch isn't playing.
    private static async Task<(WaveScene Scene, NowPlayingFace Face)> SceneAsync(Context context)
    {
        NowPlaying? watch = null;
        await WristStarter.OnMainAsync(() => watch = WavePlayerService.Current?.Now());
        var reach = await WaveSession.Link.ReachAsync(context);
        if (reach.Reachable)
        {
            foreach (var medium in new[] { WaveMedium.Music, WaveMedium.Podcast })
            {
                if ((await WaveSession.Link.AskAsync(context, new QueueAsk(medium))).Answer is WaveQueue queue)
                {
                    WaveSession.Playback.Heard(queue);
                }
            }
            if (watch is not { Playing: true } && (await WaveSession.Link.AskAsync(context, new PositionAsk())).Answer is WavePosition report)
            {
                WaveSession.Playback.Heard(report, DateTimeOffset.UtcNow);
            }
            await WaveLogRelay.Paced(context, reach);
        }
        var phone = WaveSession.Playback.Phone(DateTimeOffset.UtcNow);
        var scene = new WaveScene(
            watch, phone.Now, phone.HeardAgo, WaveSession.Playback.Queue(WaveMedium.Music), WaveSession.Playback.Queue(WaveMedium.Podcast),
            WaveSession.Library, reach.Near, reach.Reachable, WatchAudio.Headphones(context), WatchAudio.Level(context), false, WaveSession.Said);
        return (scene, NowPlayingScreen.Of(scene));
    }

    // A tap on the wave, carried as Now playing carries it: the watch's own player, the phone's, or a start; or a sentence.
    private static async Task CarryAsync(Context context, WaveAct? act)
    {
        switch (act)
        {
            case ActHere here:
                WaveSession.Said = null;
                await WristStarter.OnMainAsync(() => WavePlayerService.Current?.Act(here.Command));
                break;
            case TellPhone tell:
                WaveSession.Said = null;
                await WaveSession.Link.AskAsync(context, tell.Remote);
                break;
            case StartHere start:
                WaveSession.Said = await WristStarter.StartAsync(context, start);
                break;
            case SayWhy say:
                WaveSession.Said = say.Sentence;
                break;
        }
    }

    // The picture the system asks for by the version the tile named; one let go meanwhile is no picture, and the system asks again.
    private static ResourceBuilders.Resources PictureFor(string version)
    {
        var resources = new ResourceBuilders.Resources.Builder().SetVersion(version)!;
        if (Held(version) is { } picture)
        {
            var image = new ResourceBuilders.InlineImageResource.Builder()
                .SetData(picture.Png)!
                .SetWidthPx(picture.Width)!
                .SetHeightPx(picture.Height)!
                .SetFormat(ResourceBuilders.ImageFormatUndefined)!
                .Build()!;
            resources.AddIdToImageMapping(PictureId, new ResourceBuilders.ImageResource.Builder().SetInlineResource(image)!.Build()!);
        }
        return resources.Build()!;
    }

    // A future the system waits on, settled by the androidx.concurrent.futures adapter, the library's public way to make one.
    private static IListenableFuture Answer(Action<CallbackToFutureAdapter.Completer> settle) =>
        CallbackToFutureAdapter.GetFuture(new Settling(settle))!;

    private sealed class Settling(Action<CallbackToFutureAdapter.Completer> settle) : Java.Lang.Object, CallbackToFutureAdapter.IResolver
    {
        public Java.Lang.Object? AttachCompleter(CallbackToFutureAdapter.Completer? p0)
        {
            if (p0 is not null)
            {
                settle(p0);
            }
            return new Java.Lang.String("Now playing tile"); // not copy: the future's name in the platform's own reports
        }
    }

    // One picture filling the round screen, its version a digest of what it shows; over it, three taps in a column: above the
    // wave opens Now playing, the wave's band pauses or plays, and below it opens Now playing.
    private static TileBuilders.Tile Tile(Context context, WaveTileFace face, bool opens, int widthDp, int heightDp, float density)
    {
        var width = Math.Max(1, (int)Math.Round(widthDp * density));
        var height = Math.Max(1, (int)Math.Round(heightDp * density));
        var now = WatchPaints.Now();
        var glass = Srgb.Argb(WatchPaints.Glass(WatchApp.Wave, now), 1);
        var version = NowPlayingTile.Version(face, glass, width, height);
        Hold(version, WaveTilePicture.Draw(context, face, width, height, now), width, height);

        var radiusDp = Math.Min(widthDp, heightDp) / 2f;
        var topDp = (float)(WaveLayout.TileBandTop * radiusDp);
        var bandDp = (float)((WaveLayout.TileBandBottom - WaveLayout.TileBandTop) * radiusDp);

        var nowPlaying = new ActionBuilders.AndroidActivity.Builder()
            .SetPackageName(WatchIdentity.WavePackage)!
            .SetClassName(WatchIdentity.WaveNowPlayingName)!
            .Build()!;
        var open = new ActionBuilders.LaunchAction.Builder().SetAndroidActivity(nowPlaying)!.Build()!;
        var toggle = new ActionBuilders.LoadAction.Builder().Build()!;

        var picture = new LayoutElementBuilders.Image.Builder()
            .SetResourceId(PictureId)!
            .SetWidth(DimensionBuilders.Dp(widthDp)!)!
            .SetHeight(DimensionBuilders.Dp(heightDp)!)!
            .Build()!;
        var taps = new LayoutElementBuilders.Column.Builder()
            .SetWidth(DimensionBuilders.Expand()!)!
            .SetHeight(DimensionBuilders.Expand()!)!
            .AddContent(Tap(DimensionBuilders.Dp(topDp)!, NowPlayingTile.OpenId, open, face.Description))!
            .AddContent(opens
                ? Tap(DimensionBuilders.Dp(bandDp)!, NowPlayingTile.OpenId, open, face.Description)
                : Tap(DimensionBuilders.Dp(bandDp)!, NowPlayingTile.ToggleId(version), toggle, face.Description))!
            .AddContent(Tap(DimensionBuilders.Expand()!, NowPlayingTile.OpenId, open, face.Description))!
            .Build()!;
        var root = new LayoutElementBuilders.Box.Builder()
            .SetWidth(DimensionBuilders.Expand()!)!
            .SetHeight(DimensionBuilders.Expand()!)!
            .AddContent(picture)!
            .AddContent(taps)!
            .Build()!;

        return new TileBuilders.Tile.Builder()
            .SetResourcesVersion(version)!
            .SetFreshnessIntervalMillis((long)NowPlayingTile.Freshness(face).TotalMilliseconds)!
            .SetTimeline(TimelineBuilders.Timeline.FromLayoutElement(root)!)!
            .Build()!;
    }

    // One band of the screen, the full width, that does one thing when tapped and says what the tile shows.
    private static LayoutElementBuilders.ILayoutElement Tap(DimensionBuilders.IContainerDimension height, string id, ActionBuilders.IAction action, string description)
    {
        var modifiers = new ModifiersBuilders.Modifiers.Builder()
            .SetClickable(new ModifiersBuilders.Clickable.Builder().SetId(id)!.SetOnClick(action)!.Build()!)!
            .SetSemantics(new ModifiersBuilders.Semantics.Builder().SetContentDescription(description)!.Build()!)!
            .Build()!;
        return new LayoutElementBuilders.Box.Builder()
            .SetWidth(DimensionBuilders.Expand()!)!
            .SetHeight(height)!
            .SetModifiers(modifiers)!
            .Build()!;
    }

    private static void Hold(string version, byte[] png, int width, int height)
    {
        lock (Gate)
        {
            if (Pictures.Any(picture => picture.Version == version))
            {
                return;
            }
            Pictures.AddLast((version, png, width, height));
            while (Pictures.Count > Kept)
            {
                Pictures.RemoveFirst();
            }
        }
    }

    private static (string Version, byte[] Png, int Width, int Height)? Held(string version)
    {
        lock (Gate)
        {
            foreach (var picture in Pictures)
            {
                if (picture.Version == version)
                {
                    return picture;
                }
            }
            return null;
        }
    }
}
#pragma warning restore CS0618
