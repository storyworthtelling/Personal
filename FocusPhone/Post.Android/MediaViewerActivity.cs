using Android.App;
using Android.Content;
using Android.Graphics;
using Android.OS;
using Android.Provider;
using Android.Views;
using Android.Widget;
using Codex.Domain.Design;
using Codex.Domain.Plate;
using Codex.Domain.Policy;
using Codex.Domain.Post;
using Codex.Domain.Timeline;
using Codex.Ui;
using Storyworthtelling.Diagnostics;
using Storyworthtelling.Time;

namespace Post;

/// <summary>
/// A picture or clip from a text, seen full size inside Post (Phase 2, release 1), with what can be done with it in the
/// bar: share it, save it (to Google Photos, Plate's darkroom, Drive or this phone), or forward it to someone chosen in the Rolodex. What
/// the bar offers is <see cref="MediaActs"/>; the bytes are fetched once into the cache, as an opened attachment always
/// was, and nothing is kept beside the timeline.
/// </summary>
[Activity(
    Label = "Post",
    Exported = false,
    Theme = "@style/Theme.FocusPhone.Paper")]
public class MediaViewerActivity : Activity
{
    public const string ExtraSourceId = "sourceId";
    public const string ExtraAttachmentId = "attachmentId";

    private const int PlateRequest = 7401;

    private TimelineItem item = null!;
    private AttachmentRef attachment = null!;
    private FrameLayout stage = null!;
    private FrameLayout statusSlot = null!;
    private FrameLayout overlay = null!;
    private Android.Net.Uri? fetched;
    private readonly List<(MediaAct Act, Button Button)> buttons = [];
    private MediaActs.Installed installed = new(false, false, false);
    private VideoView? video;

    protected override void OnCreate(Bundle? savedInstanceState)
    {
        base.OnCreate(savedInstanceState);
        TapWatch.Attach(this);
        PaperTransitions.Apply(this);

        if (Load() is not { } found)
        {
            Finish();
            return;
        }
        (item, attachment) = found;

        var page = new LinearLayout(this) { Orientation = Orientation.Vertical };
        var from = PaperUi.Secondary(this,
            $"{ContactNameResolver.DisplayName(this, item.ContactKey)} · {RelativeTime.Format(item.TimestampUtc.LocalDateTime, DateTime.Now)}");
        from.SetPadding(0, 0, 0, PaperTheme.Dp(this, DesignTokens.Space.X2));
        page.AddView(from);

        statusSlot = new FrameLayout(this);
        statusSlot.AddView(PaperUi.StatusLine(this, MediaActs.IsVideo(attachment) ? "Opening the video." : "Opening the picture."));
        page.AddView(statusSlot);

        stage = new FrameLayout(this);
        page.AddView(stage, new LinearLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, 0) { Weight = 1 });

        var framed = BinderFrame.Wrap(
            this, MediaActs.Title(attachment), PaperTheme.PostMark, page,
            PostShellAreas.All, PostShellAreas.Mailbox, SwitchArea);
        BinderFrame.SetBar(framed, Bar());

        // A frame over the page, so the Save card can lie on it.
        overlay = new FrameLayout(this);
        overlay.AddView(framed, new FrameLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.MatchParent));
        SetContentView(overlay);

        Fetch();
    }

    protected override void OnPause()
    {
        base.OnPause();
        video?.Pause();
    }

    // Each act waits, unable to be pressed, until the picture is here: there is nothing to hand on before that.
    private View Bar()
    {
        installed = new MediaActs.Installed(
            Drive: IsInstalled(PolicyContext.DrivePackage),
            Plate: IsInstalled(PolicyContext.PlatePackage),
            Photos: IsInstalled(PolicyContext.PhotosPackage));
        foreach (var act in MediaActs.For(attachment, installed))
        {
            var button = act == MediaAct.Forward
                ? PaperUi.PrimaryButton(this, MediaActs.Label(act), () => Do(act))
                : PaperUi.SecondaryButton(this, MediaActs.Label(act), () => Do(act));
            button.Enabled = false;
            buttons.Add((act, button));
        }
        return PaperUi.BottomBar(this, [.. buttons.Select(pair => (View)pair.Button)]);
    }

    private bool IsInstalled(string package) => PackageManager?.GetLaunchIntentForPackage(package) is not null;

    private void Fetch()
    {
        var isVideo = MediaActs.IsVideo(attachment);
        Task.Run(() =>
        {
            try
            {
                var uri = AttachmentCache.Fetch(this, item, attachment)
                    ?? throw new InvalidOperationException("The attachment could not be fetched.");
                var picture = isVideo ? null : Decode(uri);
                RunOnUiThread(() => Show(uri, picture));
            }
            catch (Exception e)
            {
                PostDiagnostics.LogWarning("MediaViewer", $"Could not open a {(isVideo ? "clip" : "picture")} full size", e);
                RunOnUiThread(() => Problem(PlainError.Describe(e)));
            }
        });
    }

    private Bitmap Decode(Android.Net.Uri uri)
    {
        var bounds = new BitmapFactory.Options { InJustDecodeBounds = true };
        using (var probe = ContentResolver!.OpenInputStream(uri))
        {
            BitmapFactory.DecodeStream(probe, null, bounds);
        }
        var options = new BitmapFactory.Options
        {
            InSampleSize = PictureSampling.SampleFor(bounds.OutWidth, bounds.OutHeight, PictureSampling.MaxSide),
        };
        using var input = ContentResolver!.OpenInputStream(uri);
        return BitmapFactory.DecodeStream(input, null, options)
            ?? throw new InvalidOperationException("The picture could not be decoded.");
    }

    private void Show(Android.Net.Uri uri, Bitmap? picture)
    {
        if (IsFinishing || IsDestroyed)
        {
            return;
        }
        fetched = uri;
        statusSlot.RemoveAllViews();
        var from = ContactNameResolver.DisplayName(this, item.ContactKey);
        if (picture is not null)
        {
            stage.AddView(new ZoomPictureView(this, picture, $"Picture from {from}"),
                new FrameLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.MatchParent));
        }
        else
        {
            video = new VideoView(this) { ContentDescription = $"Video from {from}" };
            var controller = new MediaController(this);
            controller.SetAnchorView(video);
            video.SetMediaController(controller);
            video.Error += (_, e) =>
            {
                PostDiagnostics.LogWarning("MediaViewer", $"The clip would not play: what {e.What}, extra {e.Extra}");
                Problem("This video won’t play on the phone.");
                e.Handled = true;
            };
            video.Prepared += (_, _) => video.Start();
            video.SetVideoURI(uri);
            stage.AddView(video, new FrameLayout.LayoutParams(
                ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.WrapContent, GravityFlags.Center));
        }
        foreach (var (_, button) in buttons)
        {
            button.Enabled = true;
        }
    }

    private void Problem(string words)
    {
        statusSlot.RemoveAllViews();
        statusSlot.AddView(PaperUi.ProblemLine(this, words));
    }

    private void Do(MediaAct act)
    {
        if (fetched is not { } uri)
        {
            return;
        }
        switch (act)
        {
            case MediaAct.Share:
                StartActivity(Intent.CreateChooser(Send(uri), MediaActs.Label(act)));
                break;
            case MediaAct.Save:
                ActionCard.Show(this, overlay, MediaActs.SaveTitle(attachment), null,
                    [.. MediaActs.Places(attachment, installed).Select(place => new CardAction(MediaActs.Label(place), () => Do(place), Detail: MediaActs.Detail(place)))]);
                break;
            case MediaAct.SaveToPhotos:
                HandTo(Send(uri).SetPackage(PolicyContext.PhotosPackage)!, "Google Photos");
                break;
            case MediaAct.SaveToDrive:
                HandTo(Send(uri).SetPackage(PolicyContext.DrivePackage)!, "Drive");
                break;
            case MediaAct.SaveToPhone:
                SaveToPhone(uri);
                break;
            case MediaAct.SendToPlate:
                var toPlate = Send(uri);
                toPlate.SetClassName(PolicyContext.PlatePackage, DarkroomIntake.Activity);
                toPlate.PutExtra(DarkroomIntake.VersionExtra, DarkroomIntake.Version);
                // Who sent it, so the Darkroom can say so; it stays on this phone, in Plate's own listing.
                toPlate.PutExtra(DarkroomIntake.FromExtra, ContactNameResolver.DisplayName(this, item.ContactKey));
                try
                {
                    StartActivityForResult(toPlate, PlateRequest);
                }
                catch (Exception e)
                {
                    PostDiagnostics.LogWarning("MediaViewer", "Plate couldn’t be reached", e);
                    Problem("Plate couldn’t be reached.");
                }
                break;
            case MediaAct.Forward:
                PostActivity.PendingForward = new PendingForward(item.SourceId, attachment.Id, MediaActs.IsVideo(attachment));
                SwitchArea(PostShellAreas.Rolodex);
                break;
        }
    }

    private Intent Send(Android.Net.Uri uri)
    {
        var send = new Intent(Intent.ActionSend);
        send.SetType(attachment.MimeType);
        send.PutExtra(Intent.ExtraStream, uri);
        send.AddFlags(ActivityFlags.GrantReadUriPermission);
        return send;
    }

    private void HandTo(Intent intent, string app)
    {
        try
        {
            StartActivity(intent);
        }
        catch (ActivityNotFoundException e)
        {
            PostDiagnostics.LogWarning("MediaViewer", $"{app} didn’t take a picture from Post", e);
            Problem($"{app} couldn’t take it.");
        }
    }

    // Plate answers once the picture or video is in its darkroom; the button says so, which is the whole of the success.
    protected override void OnActivityResult(int requestCode, Result resultCode, Intent? data)
    {
        base.OnActivityResult(requestCode, resultCode, data);
        if (requestCode != PlateRequest)
        {
            return;
        }
        if (resultCode == Result.Ok)
        {
            PostDiagnostics.LogInfo("MediaViewer", MediaActs.IsVideo(attachment) ? "A video went to Plate’s darkroom" : "A picture went to Plate’s darkroom");
            Saved("In Plate");
            return;
        }
        PostDiagnostics.LogWarning("MediaViewer", "Plate didn’t keep what Post sent");
        Problem(MediaActs.IsVideo(attachment) ? "Plate didn’t keep the video. Try again." : "Plate didn’t keep the picture. Try again.");
    }

    // Into the phone's own pictures or movies, in Post's folder; no permission is needed to add to the shared store.
    private void SaveToPhone(Android.Net.Uri uri)
    {
        var isVideo = MediaActs.IsVideo(attachment);
        var values = new ContentValues();
        values.Put(MediaStore.IMediaColumns.DisplayName, MediaActs.PhoneName(attachment, DateTime.Now));
        values.Put(MediaStore.IMediaColumns.MimeType, attachment.MimeType);
        values.Put(MediaStore.IMediaColumns.RelativePath, MediaActs.PhoneFolder(attachment));
        values.Put(MediaStore.IMediaColumns.IsPending, 1);
        var collection = isVideo
            ? MediaStore.Video.Media.GetContentUri(MediaStore.VolumeExternalPrimary)!
            : MediaStore.Images.Media.GetContentUri(MediaStore.VolumeExternalPrimary)!;
        var resolver = ContentResolver!;
        Task.Run(() =>
        {
            Android.Net.Uri? saved = null;
            try
            {
                saved = resolver.Insert(collection, values)
                    ?? throw new InvalidOperationException("The phone's media store would not take a new file.");
                using (var input = resolver.OpenInputStream(uri) ?? throw new InvalidOperationException("The fetched copy could not be read."))
                using (var output = resolver.OpenOutputStream(saved) ?? throw new InvalidOperationException("The new file could not be written."))
                {
                    input.CopyTo(output);
                }
                var done = new ContentValues();
                done.Put(MediaStore.IMediaColumns.IsPending, 0);
                resolver.Update(saved, done, null, null);
                PostDiagnostics.LogInfo("MediaViewer", $"A {(isVideo ? "clip" : "picture")} was saved to the phone");
                RunOnUiThread(() => Saved(isVideo ? "Video saved to this phone" : "Picture saved to this phone"));
            }
            catch (Exception e)
            {
                if (saved is not null)
                {
                    try
                    {
                        resolver.Delete(saved, null, null);
                    }
                    catch (Exception cleanup)
                    {
                        PostDiagnostics.LogWarning("MediaViewer", "A half-saved file could not be taken back", cleanup);
                    }
                }
                PostDiagnostics.LogWarning("MediaViewer", $"Could not save a {(isVideo ? "clip" : "picture")} to the phone", e);
                RunOnUiThread(() => Problem(PlainError.Describe(e)));
            }
        });
    }

    // Success is the screen changing: the status line says where it went.
    private void Saved(string words)
    {
        statusSlot.RemoveAllViews();
        statusSlot.AddView(PaperUi.StatusLine(this, words));
    }

    private void SwitchArea(int index)
    {
        PostActivity.PendingArea = index;
        var intent = new Intent(this, typeof(PostActivity));
        intent.AddFlags(ActivityFlags.ReorderToFront);
        StartActivity(intent);
        Finish();
    }

    private (TimelineItem, AttachmentRef)? Load()
    {
        var sourceId = Intent?.GetStringExtra(ExtraSourceId);
        var attachmentId = Intent?.GetStringExtra(ExtraAttachmentId);
        if (string.IsNullOrEmpty(sourceId) || string.IsNullOrEmpty(attachmentId))
        {
            return null;
        }
        try
        {
            using var database = TimelineDatabase.Open(this);
            var found = database.Cache.Find(sourceId);
            var media = found?.Attachments.FirstOrDefault(a => a.Id == attachmentId);
            return found is null || media is null ? null : (found, media);
        }
        catch (Exception e)
        {
            PostDiagnostics.LogWarning("MediaViewer", "Could not read the message a picture came in", e);
            return null;
        }
    }
}
