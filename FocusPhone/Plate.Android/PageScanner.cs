using Android.App;
using Android.Content;
using Codex.Domain.Plate;
using Codex.Ui;
using Google.MLKit.Vision.Documentscanner;
using Storyworthtelling.Diagnostics;

namespace Plate;

/// <summary>
/// Google's page scanner, for a document and for a book. It finds the page, takes it and straightens it; Plate takes the
/// pages as pictures, up to <see cref="ScanTray.PagesPerScannerRun"/> a run.
/// </summary>
internal static class PageScanner
{
    /// <param name="request">The code the pages come back under.</param>
    /// <param name="refused">Told why when it won't open.</param>
    public static void Open(Activity host, int request, KeyAction? opening, Action<string> refused)
    {
        // JPEG only. Plate doesn't take the scanner's finished PDF: that is capped at one run's worth of pages.
        var options = new GmsDocumentScannerOptions.Builder()
            .SetGalleryImportAllowed(false)
            .SetPageLimit(ScanTray.PagesPerScannerRun)
            .SetResultFormats(GmsDocumentScannerOptions.ResultFormatJpeg)
            .SetScannerMode(GmsDocumentScannerOptions.ScannerModeFull)
            .Build();
        GmsDocumentScanning.GetClient(options).GetStartScanIntent(host)
            .AddOnSuccessListener(new Ready(host, request, opening))
            .AddOnFailureListener(new Refused(host, opening, refused));
    }

    /// <summary>The pages of one run, in order. Empty for a run that was cancelled.</summary>
    public static IReadOnlyList<string> Pages(Result result, Intent? data) => result != Result.Ok ? []
        : [.. (GmsDocumentScanningResult.FromActivityResultIntent(data)?.Pages ?? []).Select(page => page?.ImageUri?.ToString()).OfType<string>()];

    private sealed class Ready(Activity host, int request, KeyAction? opening) : Java.Lang.Object, Android.Gms.Tasks.IOnSuccessListener
    {
        public void OnSuccess(Java.Lang.Object? result)
        {
            if (result is IntentSender sender)
            {
                host.StartIntentSenderForResult(sender, request, null, 0, 0, 0);
                opening?.Succeeded();
            }
            else
            {
                opening?.Failed("the scanner returned no intent");
            }
        }
    }

    private sealed class Refused(Activity host, KeyAction? opening, Action<string> refused) : Java.Lang.Object, Android.Gms.Tasks.IOnFailureListener
    {
        public void OnFailure(Java.Lang.Exception e)
        {
            opening?.Failed($"{e.GetType().Name}: {e.Message}");
            HeadLog.Warn("Plate", "The scanner isn’t available", e);
            host.RunOnUiThread(() => refused($"The scanner isn’t available: {PlainError.Describe(e)}"));
        }
    }
}
