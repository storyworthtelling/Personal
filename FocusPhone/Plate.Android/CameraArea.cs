using Storyworthtelling.Diagnostics;
using Codex.Domain.Diagnostics;
using Android.Content;
using Android.Views;
using Android.Widget;
using AndroidX.Camera.Core;
using AndroidX.Camera.Video;
using AndroidX.Camera.View;
using AndroidX.Core.Content;
using Codex.Domain.Design;
using Codex.Domain.Plate;
using Storyworthtelling.Time;
using Codex.Ui;
using Storyworthtelling.Materials;

namespace Plate;

/// <summary>
/// The camera: a live preview and a shutter, and nothing else on the page.
///
/// <para>The preview is a <b>framed window on paper</b> (§12) rather than a full-bleed
/// viewfinder — a picture belongs inside a frame in this suite, and a preview bled to the
/// screen edge would be the one surface pretending the phone is not made of paper. The
/// window always carries the ratio the sensor is actually capturing: never letterboxed
/// inside itself, never stretched, never cropped to fill the well, because the alternative
/// is a preview that lies about the frame being composed.</para>
/// </summary>
public sealed class CameraArea(PlateActivity host) : PlateArea(host)
{
    private readonly PlateActivity shell = host;

    public override BinderArea Tab =>
        new("Camera", TabGlyphs.Camera, PaperTheme.PlateMark, PaperTheme.PlateFill);

    private PreviewView? previewView;
    private TextView? statusLine;
    private bool showing;

    public override View BuildView()
    {
        var column = new LinearLayout(Host) { Orientation = Orientation.Vertical };

        previewView = new PreviewView(Host);
        // Measured to the ratio the sensor is reading out, never to the space left over.
        var window = new RatioFrame(Host)
        {
            Background = PaperUi.Outline(Host, PaperTheme.PaperShade, PaperTheme.Ink, 0),
        };
        window.SetRatio(shell.Camera.Ratio);
        window.AddView(previewView, new FrameLayout.LayoutParams(
            ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.MatchParent));
        column.AddView(window, new LinearLayout.LayoutParams(
            ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.WrapContent));

        // A new lens, ratio or flash would bind the camera again and end the recording, so they wait until it stops.
        if (!shell.Camera.IsRecording)
        {
            column.AddView(QuietControls());
        }

        // Quiet inline status. §7 bans success toasts, so the shutter's only answer is this
        // line appearing under the window.
        statusLine = PaperUi.Secondary(Host, "");
        statusLine.Visibility = ViewStates.Gone;
        var gap = PaperTheme.Dp(Host, DesignTokens.Space.X3);
        statusLine.SetPadding(0, gap, 0, gap);
        column.AddView(statusLine);

        if (shell.Camera.IsRecording)
        {
            ShowStatus(CameraWords.Recording);
        }

        if (showing)
        {
            shell.Camera.BindPreview(previewView);
        }
        return column;
    }

    // §7 keeps one primary action per screen, so the settings that change what the shutter
    // does are a quiet row under the window rather than four more buttons in the bar.
    //
    // Ratio and flash are §8 <see cref="PaperUi.Segmented"/> switches rather than the old
    // tap-to-cycle button: a single label showing only the current state ("Flash off") gave
    // no hint that a tap would move to "on" and not "auto", and cycling meant overshooting
    // back around. A segmented control shows every state and the current one at once, and
    // tapping a state jumps straight to it.
    private View QuietControls()
    {
        var row = new LinearLayout(Host) { Orientation = Orientation.Horizontal };
        var camera = shell.Camera;
        var gap = PaperTheme.Dp(Host, DesignTokens.Space.X2);

        var ratio = PaperUi.Segmented(Host, ["9:16", "3:4"],
            index => { camera.Rebind(ratio: index == 0 ? CaptureRatio.NineSixteen : CaptureRatio.ThreeFour); Invalidate(); },
            camera.Ratio == CaptureRatio.ThreeFour ? 1 : 0);
        row.AddView(ratio, new LinearLayout.LayoutParams(
            0, ViewGroup.LayoutParams.WrapContent) { Weight = 1 });

        row.AddView(PaperUi.QuietButton(Host,
            camera.Lens == Lens.Front ? "Front" : "Back",
            () => { camera.Rebind(lens: CaptureFormat.NextLens(camera.Lens)); Invalidate(); }),
            new LinearLayout.LayoutParams(
                ViewGroup.LayoutParams.WrapContent, ViewGroup.LayoutParams.WrapContent)
            { MarginStart = gap, MarginEnd = gap });

        // Absent rather than disabled on the front lens: this phone has no front-facing
        // flash, and a control offering states that do nothing is worse than one that is
        // not there.
        if (CaptureFormat.HasFlash(camera.Lens))
        {
            var flash = PaperUi.Segmented(Host, ["Off", "On", "Auto"],
                index => { camera.Rebind(flash: (Flash)index); Invalidate(); },
                (int)camera.Flash);
            row.AddView(flash, new LinearLayout.LayoutParams(
                0, ViewGroup.LayoutParams.WrapContent) { Weight = 1 });
        }

        return row;
    }

    public override View BuildBottomBar() => shell.Camera.IsRecording
        ? PaperUi.BottomBar(Host,
            PaperUi.SecondaryButton(Host, "Stop", StopVideo))
        : PaperUi.BottomBar(Host,
            HoldForBurst(PaperUi.PrimaryButton(Host, "Capture", TakePhoto)),
            PaperUi.SecondaryButton(Host, "Video", StartVideo),
            PaperUi.SecondaryButton(Host, "Photos", OpenGooglePhotos));

    public override void OnShown(bool nowShowing)
    {
        showing = nowShowing;
        if (nowShowing && previewView is not null)
        {
            shell.Camera.BindPreview(previewView);
        }
        else if (!nowShowing)
        {
            StopBurst();
            shell.Camera.Release();
        }
    }

    public override void Pause()
    {
        StopBurst();
        shell.Camera.Release();
    }

    public override void OnPermissionsResult()
    {
        if (showing && previewView is not null)
        {
            shell.Camera.BindPreview(previewView);
        }
    }

    private void TakePhoto()
    {
        if (shell.Camera.Capture is not { } capture)
        {
            // A refused permission is not "not ready": say which it is, and ask again while the phone still will
            // (audit 11 §23).
            var access = CameraWords.Access(
                Host.CheckSelfPermission(Android.Manifest.Permission.Camera) == Android.Content.PM.Permission.Granted,
                PlateActivity.CameraRefusedForGood);
            ShowStatus(CameraWords.ForShutter(access));
            if (CameraWords.ShouldAsk(access))
            {
                Host.RequestPermissions([Android.Manifest.Permission.Camera], 0);
            }
            return;
        }

        // The reversed spine. A capture does NOT go to the camera roll here: it goes to
        // Plate's own private folder and waits in the Darkroom until the owner chooses it.
        // Writing it into MediaStore at the shutter would put it straight into Google Photos
        // and leave nothing to choose between, which is the whole point of the room.
        //
        // The Photos fix has not been abandoned, only moved — the DCIM/Camera insert now
        // happens at send time, in DarkroomArea.
        var shooting = TapWatch.Action(PlateKeyActions.Shutter, TimeSpan.FromSeconds(10));
        var file = shell.DarkroomFiles.NewFile("jpg");
        var options = new ImageCapture.OutputFileOptions.Builder(file).Build();
        capture.TakePicture(options, ContextCompat.GetMainExecutor(Host),
            new CaptureCallback(this, file, shooting));
    }

    // A burst (the Plate card's approved board 5): held, Capture takes pictures one after another until it is let go,
    // up to BurstRun.Most, the count under the switches; a tap still takes one. The frames go to the private folder like
    // any capture, and the burst waits in the Darkroom as one thing.
    private string? burstId;
    private BurstRun burstRun;
    private readonly List<string> burstFrames = [];
    private bool bursting;
    private bool frameInFlight;
    private KeyAction? burstShooting;
    private Java.Lang.Runnable? holdStarts;

    private Button HoldForBurst(Button capture)
    {
        capture.Touch += (_, args) =>
        {
            args.Handled = false;
            switch (args.Event?.Action)
            {
                case MotionEventActions.Down:
                    holdStarts = new Java.Lang.Runnable(StartBurst);
                    capture.PostDelayed(holdStarts, ViewConfiguration.LongPressTimeout);
                    break;
                case MotionEventActions.Up:
                case MotionEventActions.Cancel:
                    capture.RemoveCallbacks(holdStarts);
                    holdStarts = null;
                    if (burstId is not null)
                    {
                        // Held, not tapped: letting go ends the burst and takes no single picture besides.
                        capture.Pressed = false;
                        args.Handled = true;
                        StopBurst();
                    }
                    break;
            }
        };
        return capture;
    }

    private void StartBurst()
    {
        holdStarts = null;
        if (shell.Camera.Capture is null || burstId is not null)
        {
            return;
        }

        burstId = DarkroomStore.NewBurstId();
        burstRun = BurstRun.Start;
        burstFrames.Clear();
        bursting = true;
        burstShooting = TapWatch.Action(PlateKeyActions.Shutter, TimeSpan.FromSeconds(60));
        ShowStatus(BurstWords.Holding(0));
        TakeFrame();
    }

    private void TakeFrame()
    {
        if (shell.Camera.Capture is not { } capture || burstId is null)
        {
            FinishBurst();
            return;
        }

        var file = shell.DarkroomFiles.BurstFrame(burstId, burstRun.Count);
        frameInFlight = true;
        capture.TakePicture(new ImageCapture.OutputFileOptions.Builder(file).Build(),
            ContextCompat.GetMainExecutor(Host), new FrameCallback(this, file));
    }

    private void FrameDone(Java.IO.File? saved)
    {
        frameInFlight = false;
        if (burstId is null)
        {
            return;
        }

        if (saved is not null)
        {
            burstRun = burstRun.Taken();
            burstFrames.Add(saved.Name!);
            ShowStatus(BurstWords.Holding(burstRun.Count));
        }

        if (bursting && saved is not null && burstRun.MayTakeAnother)
        {
            TakeFrame();
        }
        else if (!bursting || saved is null)
        {
            FinishBurst();
        }
    }

    private void StopBurst()
    {
        if (burstId is null)
        {
            return;
        }

        bursting = false;
        if (!frameInFlight)
        {
            FinishBurst();
        }
    }

    private void FinishBurst()
    {
        if (burstId is not { } id)
        {
            return;
        }

        burstId = null;
        bursting = false;
        var now = DateTime.Now;
        switch (burstFrames.Count)
        {
            case 0:
                burstShooting?.Failed("burst took nothing"); // not copy: a log line
                ShowStatus("That one didn’t save. Take it again.");
                break;
            case 1:
                shell.Kept(DarkroomItem.Photo(burstFrames[0], now));
                burstShooting?.Succeeded();
                ShowStatus($"In the Darkroom · {TimeFormats.Clock12(now)}");
                break;
            default:
                shell.Kept(DarkroomItem.Burst(id, now, [.. burstFrames]));
                burstShooting?.Succeeded();
                ShowStatus(BurstWords.Kept(burstFrames.Count, now));
                break;
        }
        HeadLog.Info("Plate", PlateLogLines.Burst(burstFrames.Count));
        burstFrames.Clear();
        burstShooting = null;
    }

    private sealed class FrameCallback(CameraArea area, Java.IO.File file)
        : Java.Lang.Object, ImageCapture.IOnImageSavedCallback
    {
        public void OnImageSaved(ImageCapture.OutputFileResults? results) =>
            area.Host.RunOnUiThread(() => area.FrameDone(file));

        // A frame that won't save ends the burst with what it has; nothing half-written is left for the sweep.
        public void OnError(ImageCaptureException? exception) =>
            area.Host.RunOnUiThread(() =>
            {
                if (file.Exists())
                {
                    file.Delete();
                }
                HeadLog.Warn("Plate", $"A burst frame didn’t save: {exception?.ImageCaptureError}"); // not copy: a log line
                area.FrameDone(null);
            });
    }

    private void StartVideo()
    {
        if (shell.Camera.Video is not { } video)
        {
            ShowStatus("The camera isn’t ready yet.");
            return;
        }

        // The reversed spine holds for a video too (owner's ruling, Dec 2026): it records into Plate's private folder
        // and waits in the Darkroom with the pictures, going to the camera roll only when it is sent.
        var file = shell.DarkroomFiles.NewFile("mp4");
        var pending = ((Recorder)video.Output!).PrepareRecording(Host, new FileOutputOptions.Builder(file).Build());
        if (Host.CheckSelfPermission(Android.Manifest.Permission.RecordAudio)
            == Android.Content.PM.Permission.Granted)
        {
            // Sound is the point of most of these. Without the permission the recording
            // still runs, silently, rather than refusing to start.
            pending = pending.WithAudioEnabled();
        }

        shell.Camera.Recording = pending.Start(
            ContextCompat.GetMainExecutor(Host), new RecordListener(this, file));
        HeadLog.Info("Plate", "VIDEO recording started"); // not copy: a log line
        Invalidate();
    }

    private void StopVideo()
    {
        shell.Camera.Recording?.Stop();
        shell.Camera.Recording = null;
        Invalidate();
    }

    private void OpenGooglePhotos()
    {
        var intent = Host.PackageManager!.GetLaunchIntentForPackage("com.google.android.apps.photos");
        if (intent is null)
        {
            ShowStatus("Google Photos isn’t installed.");
            return;
        }
        Host.StartActivity(intent);
    }

    private void ShowStatus(string message)
    {
        if (statusLine is null)
        {
            return;
        }
        statusLine.Text = message;
        statusLine.Visibility = ViewStates.Visible;
    }

    private sealed class RecordListener(CameraArea area, Java.IO.File file)
        : Java.Lang.Object, AndroidX.Core.Util.IConsumer
    {
        public void Accept(Java.Lang.Object? value)
        {
            if (value is not VideoRecordEvent.Finalize finished)
            {
                return;
            }

            var end = ErrandActivity.EndOf(finished);
            var usable = VideoErrand.IsUsable(end) && file.Exists() && file.Length() > 0;
            var length = usable ? ClipLength.Read(file.AbsolutePath!) : TimeSpan.Zero;
            area.Host.RunOnUiThread(() =>
            {
                area.shell.Camera.Recording = null;
                if (usable)
                {
                    area.shell.Kept(DarkroomItem.Video(file.Name!, DateTime.Now, length));
                    area.ShowStatus($"In the Darkroom · {TimeFormats.Clock12(DateTime.Now)}");
                }
                else
                {
                    // Nothing half-written is left in the room's folder for the sweep to bring back as a video.
                    if (file.Exists())
                    {
                        file.Delete();
                    }
                    HeadLog.Warn("Plate", $"A recording didn’t save: {end}"); // not copy: a log line
                    area.ShowStatus(end == VideoRecordingEnd.NothingRecorded
                        ? "Nothing was recorded. Try again."
                        : "That recording didn’t save. Try again.");
                }
                area.Invalidate();
            });
        }
    }

    private sealed class CaptureCallback(CameraArea area, Java.IO.File file, KeyAction shooting)
        : Java.Lang.Object, ImageCapture.IOnImageSavedCallback
    {
        public void OnImageSaved(ImageCapture.OutputFileResults? results) =>
            area.Host.RunOnUiThread(() =>
            {
                area.shell.Kept(DarkroomItem.Photo(file.Name!, DateTime.Now));
                shooting.Succeeded();
                // §7 bans a success toast, so the shutter's only answer is this line. It
                // says where the picture went, and it did NOT go to the camera roll.
                area.ShowStatus($"In the Darkroom · {TimeFormats.Clock12(DateTime.Now)}");
            });

        // §7: a failure surfaces inline, in the same line the success uses. It used to be a
        // toast, which is the one place the owner cannot go back and read.
        public void OnError(ImageCaptureException? exception)
        {
            shooting.Failed($"capture error {exception?.ImageCaptureError}: {exception?.Message}");
            area.Host.RunOnUiThread(() => area.ShowStatus(
                "That one didn’t save. Take it again."));
        }
    }
}
