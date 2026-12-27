using Android.Content;
using AndroidX.AppCompat.App;
using AndroidX.Camera.Core;
using AndroidX.Camera.Core.ResolutionSelector;
using AndroidX.Camera.Lifecycle;
using AndroidX.Camera.Video;
using AndroidX.Camera.View;
using AndroidX.Core.Content;
using Codex.Domain.Books;
using Codex.Domain.Plate;
using Codex.Ui;

namespace Plate;

/// <summary>
/// The one thing in Plate that holds the camera open, and the one place that knows which
/// lens, ratio and flash are in force.
///
/// <para>Two areas want the sensor — the Camera area for its preview and shutter, the Scan
/// area for the single frame a code read needs — and it cannot be bound twice. So neither
/// area owns it: the shell does, and an area asks for a preview when it becomes the one
/// showing and lets go when it stops. Holding it open behind another tab drains the battery
/// and locks out every other app that wants a camera, which on this phone includes the
/// document scanner one tab across.</para>
///
/// <para><b>Ratio is a capture setting, not a display one.</b> It is set on the use cases
/// through a ResolutionSelector so the sensor really is reading out at that shape — the
/// window is then measured to match (<see cref="RatioFrame"/>) rather than the picture being
/// cropped to fit a window someone chose for its looks.</para>
/// </summary>
public sealed class PlateCamera(AppCompatActivity host)
{
    private ProcessCameraProvider? provider;
    private PreviewView? boundTo;
    private Preview? preview;
    private CameraSetup? bound;

    /// <summary>The capture use case, or null when nothing is bound.</summary>
    public ImageCapture? Capture { get; private set; }

    /// <summary>The video use case, or null when nothing is bound.</summary>
    public VideoCapture? Video { get; private set; }

    public CaptureRatio Ratio { get; private set; } = CaptureFormat.Default;

    public Lens Lens { get; private set; } = Lens.Back;

    public Flash Flash { get; private set; } = Flash.Off;

    /// <summary>Whether a recording is running. Owned here because the use case is.</summary>
    public Recording? Recording { get; set; }

    public bool IsRecording => Recording is not null;

    /// <summary>
    /// Binds a preview into <paramref name="into"/> alongside the shutter. Safe to call
    /// again: a new lens or ratio drops the previous binding first, which is what lets a second
    /// area take the camera over, and the same setup only hands the live camera the new window
    /// (<see cref="CameraBinding.Decide"/>), so a redraw never ends a recording.
    /// </summary>
    public void BindPreview(PreviewView into, Action? onReady = null)
    {
        if (host.CheckSelfPermission(Android.Manifest.Permission.Camera)
            != Android.Content.PM.Permission.Granted)
        {
            return;
        }

        boundTo = into;
        var wanted = new CameraSetup(Lens, Ratio, Flash);
        var step = preview is null || bookFrames is not null ? BindStep.Bind : CameraBinding.Decide(bound, wanted, IsRecording);
        if (step != BindStep.Bind)
        {
            preview!.SurfaceProvider = into.SurfaceProvider;
            if (step == BindStep.SetFlash && Capture is not null)
            {
                Capture.FlashMode = FlashModeFor(Flash);
                bound = wanted;
            }
            onReady?.Invoke();
            return;
        }

        var providerFuture = ProcessCameraProvider.GetInstance(host);
        providerFuture.AddListener(new Java.Lang.Runnable(() =>
        {
            provider = providerFuture.Get() as ProcessCameraProvider;
            if (provider is null || boundTo is null)
            {
                return;
            }

            var selector = new ResolutionSelector.Builder()
                .SetAspectRatioStrategy(Ratio == CaptureRatio.ThreeFour
                    ? AspectRatioStrategy.Ratio43FallbackAutoStrategy!
                    : AspectRatioStrategy.Ratio169FallbackAutoStrategy!)
                .Build();

            var shown = new Preview.Builder().SetResolutionSelector(selector).Build()!;
            shown.SurfaceProvider = boundTo.SurfaceProvider;

            var capture = new ImageCapture.Builder().SetResolutionSelector(selector).Build()!;
            capture.FlashMode = FlashModeFor(Flash);

            // The recorder picks its own resolution from the quality selector; forcing the
            // photo ratio onto it is how a video ends up letterboxed in its own file.
            var video = VideoCapture.WithOutput(new Recorder.Builder().Build())!;

            provider.UnbindAll();
            provider.BindToLifecycle(host, SelectorFor(Lens), shown, capture, video);
            bookFrames = null;
            preview = shown;
            bound = wanted;
            Capture = capture;
            Video = video;
            onReady?.Invoke();
        }), ContextCompat.GetMainExecutor(host));
    }

    /// <summary>
    /// Binds the back camera for a book: a preview, the sharpest still it can take, and a small frame a few times a second
    /// to find the pages in. A redraw only hands the live camera the new window.
    /// </summary>
    /// <param name="frame">Told each frame off the UI thread, turned as the screen shows it.</param>
    public void BindBook(PreviewView into, Action<GreyPhoto> frame)
    {
        if (host.CheckSelfPermission(Android.Manifest.Permission.Camera) != Android.Content.PM.Permission.Granted || IsRecording)
        {
            return;
        }

        boundTo = into;
        if (bookFrames is not null && preview is not null)
        {
            preview.SurfaceProvider = into.SurfaceProvider;
            return;
        }

        var providerFuture = ProcessCameraProvider.GetInstance(host);
        providerFuture.AddListener(new Java.Lang.Runnable(() =>
        {
            provider = providerFuture.Get() as ProcessCameraProvider;
            if (provider is null || boundTo is null)
            {
                return;
            }

            // The whole sensor in every one of them, so what is found in the small frame lies where the preview shows it.
            var whole = new ResolutionSelector.Builder().SetAspectRatioStrategy(AspectRatioStrategy.Ratio43FallbackAutoStrategy!).Build();
            var shown = new Preview.Builder().SetResolutionSelector(whole).Build()!;
            shown.SurfaceProvider = boundTo.SurfaceProvider;
            var capture = new ImageCapture.Builder().SetResolutionSelector(whole)
                .SetCaptureMode(ImageCapture.CaptureModeMaximizeQuality).Build()!;
            var frames = new ImageAnalysis.Builder()
                .SetResolutionSelector(whole)
                .SetBackpressureStrategy(ImageAnalysis.StrategyKeepOnlyLatest).Build()!;
            lookers ??= Java.Util.Concurrent.Executors.NewSingleThreadExecutor()!;
            frames.SetAnalyzer(lookers, new FrameLooker(frame));

            provider.UnbindAll();
            provider.BindToLifecycle(host, CameraSelector.DefaultBackCamera!, shown, capture, frames);
            preview = shown;
            bookFrames = frames;
            bound = null;
            Capture = capture;
            Video = null;
        }), ContextCompat.GetMainExecutor(host));
    }

    private ImageAnalysis? bookFrames;
    private Java.Util.Concurrent.IExecutorService? lookers;

    private sealed class FrameLooker(Action<GreyPhoto> frame) : Java.Lang.Object, ImageAnalysis.IAnalyzer
    {
        // About five looks a second: enough to see a page turn, and gentle on a phone that stands there for an hour.
        private static readonly TimeSpan Between = TimeSpan.FromMilliseconds(180);
        private const int LongSide = 440;

        private readonly System.Diagnostics.Stopwatch since = System.Diagnostics.Stopwatch.StartNew();
        private bool first = true;

        public void Analyze(IImageProxy? image)
        {
            if (image is null)
            {
                return;
            }

            try
            {
                if (!first && since.Elapsed < Between)
                {
                    return;
                }
                first = false;
                since.Restart();
                var plane = image.GetPlanes()![0];
                var light = new byte[plane.Buffer!.Remaining()];
                plane.Buffer.Get(light);
                // The last row carries no padding, so it is made up here rather than read past the end.
                var needed = plane.RowStride * image.Height;
                if (light.Length < needed)
                {
                    Array.Resize(ref light, needed);
                }
                frame(GreyPhoto.FromFrame(light, image.Width, image.Height, plane.RowStride,
                    Math.Max(1, Math.Max(image.Width, image.Height) / LongSide), image.ImageInfo!.RotationDegrees));
            }
            catch (Exception e)
            {
                HeadLog.Quiet("Plate", "A frame of a book couldn’t be looked at", e);
            }
            finally
            {
                image.Close();
            }
        }
    }

    /// <summary>Re-binds with a new lens, ratio or flash. A no-op when nothing is bound, or while a recording runs.</summary>
    public void Rebind(CaptureRatio? ratio = null, Lens? lens = null, Flash? flash = null)
    {
        // Binding again would end the recording; the Camera page hides these controls while one runs.
        if (IsRecording)
        {
            return;
        }

        Ratio = ratio ?? Ratio;
        Lens = lens ?? Lens;
        Flash = flash ?? Flash;

        // A lens with no flash cannot be left holding one, or turning the phone around would
        // silently arm a flash that fires when you turn it back.
        if (!CaptureFormat.HasFlash(Lens))
        {
            Flash = Flash.Off;
        }

        if (boundTo is not null)
        {
            BindPreview(boundTo);
        }
    }

    /// <summary>Lets the sensor go. Idempotent — an area that was never showing may call it.</summary>
    public void Release()
    {
        Recording?.Stop();
        Recording = null;
        bookFrames?.ClearAnalyzer();
        bookFrames = null;
        provider?.UnbindAll();
        preview = null;
        bound = null;
        Capture = null;
        Video = null;
        boundTo = null;
    }

    private static CameraSelector SelectorFor(Lens lens) => lens == Lens.Front
        ? CameraSelector.DefaultFrontCamera!
        : CameraSelector.DefaultBackCamera!;

    private static int FlashModeFor(Flash flash) => flash switch
    {
        Flash.On => ImageCapture.FlashModeOn,
        Flash.Auto => ImageCapture.FlashModeAuto,
        _ => ImageCapture.FlashModeOff,
    };
}
