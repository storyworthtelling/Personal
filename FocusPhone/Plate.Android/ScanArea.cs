using Storyworthtelling.Diagnostics;
using Codex.Domain.Diagnostics;
using Android.App;
using Android.Content;
using Android.Net.Wifi;
using Android.Views;
using Android.Widget;
using AndroidX.Camera.Core;
using AndroidX.Camera.View;
using AndroidX.Core.Content;
using Codex.Domain.Design;
using Codex.Domain.Plate;
using Codex.Domain.Policy;
using Storyworthtelling.Time;
using Codex.Ui;
using Google.MLKit.Vision.Documentscanner;
using Storyworthtelling.Paper;
using Xamarin.Google.MLKit.Vision.BarCode;
using Xamarin.Google.MLKit.Vision.Barcode.Common;
using Xamarin.Google.MLKit.Vision.Common;
using Storyworthtelling.Materials;

namespace Plate;

/// <summary>
/// Scanning: three destinations chosen before the scanner opens, and a fourth door for a
/// code, which belongs to no other app and acts rather than files.
///
/// <para><b>Plate assembles the document; Google only scans a page.</b> ML Kit's scanner
/// caps a run at <see cref="ScanTray.PagesPerScannerRun"/> pages and the owner wants longer,
/// so the finished PDF it offers is refused and the per-page rasters are taken instead,
/// gathered across as many runs as it takes and composed here with the shared
/// <see cref="PdfVolumeComposer"/>.</para>
/// </summary>
public sealed class ScanArea(PlateActivity host) : PlateArea(host)
{
    public const int DocumentScanRequest = 1;

    // Google's scanner returns page rasters at roughly letter width; declaring them at 200
    // DPI puts a scanned page on paper at about the size it was scanned from, rather than
    // PdfSharp's default 96 DPI, which would print it half again too large.
    private const int ScanDpi = 200;

    private readonly PlateActivity shell = host;

    private BookScan? books;

    // A book has the whole tab while it is open.
    private BookScan Books => books ??= new BookScan(shell, () => Overlay, Invalidate, ShowOwedNotice);

    public override string Title => Books.IsOpen ? Books.Title : base.Title;

    public override BinderArea Tab =>
        new("Scan", TabGlyphs.ScanFrame, PaperTheme.ReferenceMark, PaperTheme.ReferenceFill);

    /// <summary>Which of the area's three faces is showing.</summary>
    private enum Face
    {
        /// <summary>The doors: pick where this is going before the scanner opens.</summary>
        Doors,

        /// <summary>The page tray: what has been gathered, in the order it will bind.</summary>
        Tray,

        /// <summary>A live frame, waiting for a code to appear in it.</summary>
        Code,
    }

    private Face face = Face.Doors;
    // The tray is written down on every change and read back when the screen is rebuilt, so pages gathered over
    // several trips through the scanner survive Android killing Plate while the scanner is in front
    // (error-handling §8).
    private const string TrayPrefs = "scan-tray";
    private const string TrayKey = "tray";
    private ScanTray? heldTray;
    private bool trayRead;

    private ScanTray? Tray
    {
        get
        {
            if (!trayRead)
            {
                heldTray = ScanTrayCodec.Read(TrayPreferences().GetString(TrayKey, null));
                trayRead = true;
            }
            return heldTray;
        }
        set
        {
            heldTray = value;
            trayRead = true;
            var edit = TrayPreferences().Edit()!;
            // Kept with its door even before a page is in it: an empty tray is exactly what Android kills behind the
            // scanner, and losing it brought the scan back through the Drive door (Phase 2, release 1).
            if (value is not null)
            {
                edit.PutString(TrayKey, ScanTrayCodec.Write(value));
            }
            else
            {
                edit.Remove(TrayKey);
            }
            edit.Commit();
        }
    }

    private static ISharedPreferences TrayPreferences() =>
        Application.Context.GetSharedPreferences(TrayPrefs, FileCreationMode.Private)!;
    private TextView? statusLine;
    // What the status line says, kept so it survives the screen being rebuilt.
    private string? status;
    private PreviewView? codePreview;
    private QrReading reading;

    public override View BuildView()
    {
        if (Books.IsOpen)
        {
            return Books.BuildView();
        }

        var column = new LinearLayout(Host) { Orientation = Orientation.Vertical };
        var gap = PaperTheme.Dp(Host, DesignTokens.Space.X3);

        // A tray that survived the process being killed behind the scanner opens where it was left.
        if (face == Face.Doors && Tray is not null)
        {
            face = Face.Tray;
        }

        switch (face)
        {
            case Face.Tray:
                BuildTray(column);
                break;
            case Face.Code:
                BuildCode(column, gap);
                break;
            default:
                BuildDoors(column);
                break;
        }

        statusLine = PaperUi.Secondary(Host, status ?? "");
        statusLine.Visibility = status is null ? ViewStates.Gone : ViewStates.Visible;
        statusLine.SetPadding(0, gap, 0, gap);
        column.AddView(statusLine);
        return column;
    }

    private void BuildDoors(LinearLayout column)
    {
        Books.AddDoors(column, (title, detail, open) => Door(title, detail, open));
        column.AddView(Door("Scan to Drive", "Found again by the words on its pages", ScanDestination.Drive));
        column.AddView(Door("Scan to Post", "Attached to a new message", ScanDestination.Post));
        column.AddView(Door("Scan to the reMarkable", "Straight to the tablet, with a copy in Drive",
            ScanDestination.Remarkable));

        // Set apart from the three, because a code belongs to no other app and it acts
        // rather than files.
        var rule = PaperUi.Secondary(Host, "— — —");
        rule.Gravity = GravityFlags.CenterHorizontal;
        column.AddView(rule);
        column.AddView(Door("Read a QR code", "Opens it, or shows you what it says", destination: null));
    }

    private void BuildTray(LinearLayout column)
    {
        var held = Tray!;
        column.AddView(PaperUi.Secondary(Host,
            $"{DestinationSentence(held.Destination)} · {PagesSoFar(held.Count)}"));

        for (var i = 0; i < held.Pages.Count; i++)
        {
            column.AddView(PageRow(i, held.Pages[i]));
        }

        column.AddView(PaperUi.Secondary(Host,
            "Long-press a page to move or remove it."));
    }

    private View PageRow(int index, ScanPage page)
    {
        var row = new LinearLayout(Host) { Orientation = Orientation.Vertical };
        row.SetMinimumHeight(PaperTheme.Dp(Host, DesignTokens.Shape.ListRowMinHeightDp));
        row.AddView(PaperUi.Body(Host, $"Page {index + 1}"));
        row.AddView(PaperUi.Secondary(Host, $"scanned {TimeFormats.Clock12(page.ScannedAt)}"));
        row.LongClickable = true;
        row.LongClick += (_, _) => ShowPageActions(index);
        PaperUi.NameLongPress(row, "Actions for this page");
        return row;
    }

    // §7: a long-press opens a Paper action card, never a system dialog. Move rather than
    // drag — the same result with a target big enough to hit, and no gesture to discover.
    private void ShowPageActions(int index)
    {
        var held = Tray!;
        var actions = new List<CardAction>();
        if (index > 0)
        {
            actions.Add(new CardAction("Move earlier",
                () => { Tray = held.Move(index, index - 1); Invalidate(); }));
        }
        if (index < held.Pages.Count - 1)
        {
            actions.Add(new CardAction("Move later",
                () => { Tray = held.Move(index, index + 1); Invalidate(); }));
        }
        // Undo-first like every removal (§7): the page goes at once and comes back from the corner.
        actions.Add(new CardAction("Remove this page", () =>
        {
            Tray = held.RemoveAt(index);
            Invalidate();
            DogEar.Show(Host, Overlay, $"Removed page {index + 1}.", onUndo: () =>
            {
                Tray = held;
                Invalidate();
            });
        }));

        ActionCard.Show(Host, Overlay, $"Page {index + 1}",
            $"scanned {TimeFormats.Clock12(held.Pages[index].ScannedAt)}", [.. actions]);
    }

    private void BuildCode(LinearLayout column, int gap)
    {
        codePreview = new PreviewView(Host);
        var window = new FrameLayout(Host)
        {
            Background = PaperUi.Outline(Host, PaperTheme.PaperShade, PaperTheme.Ink, 0),
        };
        window.AddView(codePreview, new FrameLayout.LayoutParams(
            ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.MatchParent));
        column.AddView(window, new LinearLayout.LayoutParams(
            ViewGroup.LayoutParams.MatchParent, 0) { Weight = 1 });

        if (reading.Action != QrAction.Nothing)
        {
            var label = PaperUi.Label(Host, "The code says");
            label.SetPadding(0, gap, 0, 0);
            column.AddView(label);
            // Cascadia, because the value is a literal: a serial number or a URL read back
            // in a proportional face is a value the owner cannot check character by character.
            column.AddView(PaperUi.Mono(Host, reading.Value));
            column.AddView(PaperUi.Secondary(Host,
                "A web address opens in the phone’s browser. A Wi-Fi network offers to join "
                + "it. Anything else stays here."));
        }

        shell.Camera.BindPreview(codePreview);
    }

    public override View? BuildBottomBar() => Books.IsOpen ? Books.BuildBar() : face switch
    {
        Face.Tray => PaperUi.BottomBar(Host,
            Tray!.HasPages
                ? PaperUi.PrimaryButton(Host, PagesLabel(Tray!.Count), SaveScan)
                : PaperUi.PrimaryButton(Host, "Scan pages", StartDocumentScan),
            PaperUi.SecondaryButton(Host, "Add a page", StartDocumentScan),
            PaperUi.QuietButton(Host, "Discard", Discard)),
        Face.Code => PaperUi.BottomBar(Host,
            reading.Action switch
            {
                QrAction.OpenInBrowser => PaperUi.PrimaryButton(Host, "Open it", OpenReading),
                QrAction.JoinWifi => PaperUi.PrimaryButton(Host, "Join this network", JoinWifiNetwork),
                _ => PaperUi.PrimaryButton(Host, "Read the code", TakeCodeFrame),
            },
            PaperUi.SecondaryButton(Host, "Scan another", TakeCodeFrame),
            PaperUi.QuietButton(Host, "Done", Discard)),
        _ => null,
    };

    /// <summary>Back leaves the tray rather than the app, which is a level to come up from.</summary>
    public override bool GoBack()
    {
        if (Books.IsOpen)
        {
            return Books.GoBack();
        }
        if (face == Face.Doors)
        {
            return false;
        }
        Discard();
        return true;
    }

    private View Door(string title, string detail, ScanDestination? destination) => Door(title, detail, () =>
    {
        if (destination is { } door)
        {
            Tray = ScanTray.For(door);
            face = Face.Tray;
            Invalidate();
            StartDocumentScan();
        }
        else
        {
            reading = default;
            face = Face.Code;
            Invalidate();
        }
    });

    private View Door(string title, string detail, Action open)
    {
        var card = PaperUi.HairlineCard(Host);
        card.AddView(PaperUi.Body(Host, title));
        card.AddView(PaperUi.Secondary(Host, detail));
        card.Clickable = true;
        card.Click += (_, _) => open();
        var gap = PaperTheme.Dp(Host, DesignTokens.Space.X2);
        var layout = new LinearLayout.LayoutParams(
            ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.WrapContent);
        layout.SetMargins(0, gap, 0, gap);
        card.LayoutParameters = layout;
        return card;
    }

    private static string DestinationSentence(ScanDestination destination) => destination switch
    {
        ScanDestination.Drive => "This one is going to Drive.",
        ScanDestination.Post => "This one is going to Post, with a copy in Drive.",
        _ => "This one is going to the reMarkable.",
    };

    private static string PagesLabel(int pages) => pages == 1 ? "Send 1 page" : $"Send {pages} pages";

    private static string PagesSoFar(int pages) =>
        pages == 1 ? "1 page so far" : $"{pages} pages so far";

    private void Discard()
    {
        Tray = null;
        reading = default;
        face = Face.Doors;
        shell.Camera.Release();
        HideStatus();
        Invalidate();
    }

    private void StartDocumentScan()
    {
        // JPEG only. Plate no longer takes the scanner's finished PDF: that PDF is capped at
        // one run's worth of pages, and the owner wants to scan much more than that. The page
        // rasters are asked for one run at a time and gathered in the tray until the document
        // is whole; PdfVolumeComposer makes the PDF at the end.
        var options = new GmsDocumentScannerOptions.Builder()
            .SetGalleryImportAllowed(false)
            .SetPageLimit(ScanTray.PagesPerScannerRun)
            .SetResultFormats(GmsDocumentScannerOptions.ResultFormatJpeg)
            .SetScannerMode(GmsDocumentScannerOptions.ScannerModeFull)
            .Build();
        var opening = TapWatch.Action(PlateKeyActions.Scan, TimeSpan.FromSeconds(15));
        var scanner = GmsDocumentScanning.GetClient(options);
        scanner.GetStartScanIntent(Host)
            .AddOnSuccessListener(new IntentSenderListener(this, opening))
            .AddOnFailureListener(new FailureListener(this, "The scanner isn’t available", opening));
    }

    public override void OnActivityResult(int requestCode, Result resultCode, Intent? data)
    {
        if (requestCode != DocumentScanRequest || resultCode != Result.Ok)
        {
            return;
        }

        var result = GmsDocumentScanningResult.FromActivityResultIntent(data);
        var gathered = (Tray ?? ScanTray.For(ScanDestination.Drive)).Add(PageUris(result));
        Tray = gathered;
        ShowStatus(gathered.Count == 1 ? "1 page held." : $"{gathered.Count} pages held.");
        Invalidate();
    }

    // ML Kit hands back a nullable list of nullable pages; a cancelled run is the ordinary
    // way to see it. The tray takes null for "no pages" so this can stay a straight read.
    private static IEnumerable<string>? PageUris(GmsDocumentScanningResult? result)
    {
        var pages = result?.Pages;
        if (pages is null)
        {
            return null;
        }

        var uris = new List<string>();
        foreach (var page in pages)
        {
            if (page?.ImageUri is not null)
            {
                uris.Add(page.ImageUri.ToString()!);
            }
        }
        return uris;
    }

    private async void SaveScan()
    {
        if (Tray is not { HasPages: true } held)
        {
            StartDocumentScan();
            return;
        }

        // §8: loading is a status sentence, not a spinner. Composing a long document takes
        // long enough to notice, and the sentence is what says so. The work is off the UI
        // thread: every page plus the PDF are in memory at once, and a long document on the
        // main thread froze the screen or took the app down with it (error-handling §8).
        ShowStatus($"Reading and putting together {Storyworthtelling.Time.Quantities.Count(held.Count, "page")}…");

        FiledScan? filed;
        try
        {
            filed = await Task.Run(() => ComposeAndFile(held));
        }
        catch (Exception e)
        {
            // The pages are still held, so nothing is lost by saying so and stopping here.
            HeadLog.Warn("Plate", "A scan could not be composed", e);
            ShowStatus(e is OutOfMemoryException || e.GetType().Name.Contains("OutOfMemory", StringComparison.Ordinal)
                ? "That scan is too large to put together at once. The pages are still here; remove some and try again."
                : "That scan couldn’t be put together. The pages are still here; try again.");
            return;
        }

        if (filed is null)
        {
            ShowStatus("Couldn’t file that scan.");
            return;
        }

        Hand(held.Destination, filed);
    }

    private sealed record FiledScan(string Id, Android.Net.Uri Document, string Title, string? SearchText);

    // Off the UI thread. The MediaStore row is inserted pending, so a write that fails part way leaves no empty
    // "Scan" document behind, and is deleted if the write does not finish. The PDF goes no further than its file:
    // every place it is owed reads it from there (ScanCourier), so a long scan is not held twice over in memory.
    private FiledScan? ComposeAndFile(ScanTray held)
    {
        var pageImages = new List<byte[]>(held.Count);
        var words = new List<string?>(held.Count);
        foreach (var page in held.Pages)
        {
            var uri = Android.Net.Uri.Parse(page.Reference)!;
            using var input = Host.ContentResolver!.OpenInputStream(uri)
                ?? throw new FileNotFoundException("A scanned page is no longer on the phone.");
            using var buffer = new MemoryStream();
            input.CopyTo(buffer);
            pageImages.Add(buffer.ToArray());
            words.Add(ReadWords(uri));
        }

        var pdf = new PdfVolumeComposer().Compose(pageImages, ScanDpi);
        pageImages.Clear();

        // The other half of the live bug: this used to write into MediaStore.Downloads,
        // which the owner reported as "scans vanish into Downloads". A scan is a document
        // and files with documents. Documents/ is not a legal RELATIVE_PATH for the
        // Downloads collection (that one must sit under Download/), so the insert goes to
        // the Files collection instead.
        var entry = CaptureFiling.Scan("Scan", DateTime.Now);
        var values = new ContentValues();
        values.Put(Android.Provider.MediaStore.IMediaColumns.DisplayName, entry.DisplayName);
        values.Put(Android.Provider.MediaStore.IMediaColumns.MimeType, entry.MimeType);
        values.Put(Android.Provider.MediaStore.IMediaColumns.RelativePath, entry.RelativePath);
        values.Put(IsPendingColumn, 1);
        var target = Host.ContentResolver!.Insert(Android.Provider.MediaStore.Files.GetContentUri("external")!, values);
        if (target is null)
        {
            return null;
        }

        try
        {
            using (var output = Host.ContentResolver.OpenOutputStream(target)
                ?? throw new IOException("The new document could not be opened for writing."))
            {
                output.Write(pdf, 0, pdf.Length);
            }

            var done = new ContentValues();
            done.Put(IsPendingColumn, 0);
            Host.ContentResolver.Update(target, done, null, null);
        }
        catch
        {
            Host.ContentResolver.Delete(target, null, null);
            throw;
        }

        return new FiledScan(Guid.NewGuid().ToString("N"), target, entry.DisplayName, ScanSearchText.Join(words));
    }

    // The words on one page, read on the phone by ML Kit, for Drive's search (Phase 2, release 1). Off the UI thread,
    // so the recognizer's task is waited for here; a page that won't read gives no words and the scan still files.
    private string? ReadWords(Android.Net.Uri page)
    {
        try
        {
            var image = InputImage.FromFilePath(Host, page);
            var recognizer = Xamarin.Google.MLKit.Vision.Text.TextRecognition.GetClient(
                Xamarin.Google.MLKit.Vision.Text.Latin.TextRecognizerOptions.DefaultOptions!);
            var read = Android.Gms.Tasks.TasksClass.Await(
                recognizer.Process(image), 30, Java.Util.Concurrent.TimeUnit.Seconds!) as Xamarin.Google.MLKit.Vision.Text.Text;
            var lines = new List<string>();
            foreach (var block in read?.TextBlocks ?? [])
            {
                foreach (var line in block?.Lines ?? [])
                {
                    if (!string.IsNullOrWhiteSpace(line?.Text))
                    {
                        lines.Add(line.Text!);
                    }
                }
            }
            return string.Join('\n', lines);
        }
        catch (Exception e)
        {
            // Kept by its shape, never its message: the message could carry the page's words.
            HeadLog.Quiet("Plate", "A scanned page’s words couldn’t be read", e);
            return null;
        }
    }

    // MediaStore.MediaColumns.IS_PENDING, by its value: the row is hidden from other apps until it is complete.
    private const string IsPendingColumn = "is_pending";

    // Post is handed the document as a share; everything else is owed and sent by ScanCourier, which can say whether
    // it arrived. Every scan is owed Drive too (ScanDelivery.Legs). Which applies is decided in Codex.Domain.
    private void Hand(ScanDestination destination, FiledScan filed)
    {
        if (ScanDelivery.RouteFor(destination) == DeliveryRoute.ShareIntent)
        {
            ShareToPost(destination, filed);
        }

        ScanCourier.KeepText(filed.Id, filed.SearchText);
        ScanCourier.Update(errands => errands.Owe(
            filed.Id, filed.Document.ToString()!, filed.Title, ScanDelivery.Legs(destination), DateTime.Now));
        Tray = null;
        face = Face.Doors;
        if (destination != ScanDestination.Post)
        {
            // §8: loading is a status sentence, not a spinner.
            ShowStatus(destination == ScanDestination.Remarkable ? "Sending to the reMarkable…" : "Sending to Drive…");
        }
        Invalidate();
        SendOwed(TapWatch.Action(PlateKeyActions.Deliver, TimeSpan.FromMinutes(2)), destination);
    }

    private void ShareToPost(ScanDestination destination, FiledScan filed)
    {
        var share = new Intent(Intent.ActionSend);
        share.SetType("application/pdf");
        share.PutExtra(Intent.ExtraStream, filed.Document);
        share.PutExtra(Intent.ExtraSubject, filed.Title);
        share.AddFlags(ActivityFlags.GrantReadUriPermission);
        // Aimed at one app rather than a chooser: a chooser on a locked phone offers
        // whatever survived the lockdown instead of the door the owner picked.
        share.SetPackage(ScanDelivery.TargetPackageFor(destination));

        try
        {
            Host.StartActivity(share);
            HeadLog.Info("Plate", PlateLogLines.Delivered(destination, true, null));
            ShowStatus($"Handed to Post · {TimeFormats.Clock12(DateTime.Now)}. A copy is going to Drive.");
        }
        catch (ActivityNotFoundException)
        {
            HeadLog.Info("Plate", PlateLogLines.Delivered(destination, false, "that app isn’t installed"));
            ShowStatus($"Saved to Documents · {TimeFormats.Clock12(DateTime.Now)}. Post isn’t installed; a copy is going to Drive.");
        }
    }

    // Takes every owed scan where it is going, then says what landed and shows what hasn't on the dog-ear. The tap
    // that sent a scan succeeds once the place the owner picked took it.
    private async void SendOwed(KeyAction? delivering = null, ScanDestination? sent = null)
    {
        var landed = await Task.Run(() => ScanCourier.RunAsync(shell.Account, shell.Remarkable));
        var picked = sent is ScanDestination.Remarkable ? ScanLeg.Remarkable : ScanLeg.Drive;
        var quiet = sent is null or ScanDestination.Post;
        if (landed.Contains(picked))
        {
            if (!quiet)
            {
                ShowStatus($"{ScanSendWords.Landed(picked)} · {TimeFormats.Clock12(DateTime.Now)}");
            }
            delivering?.Succeeded();
        }
        else
        {
            if (!quiet)
            {
                HideStatus();
            }
            delivering?.Failed("still owed");
        }
        ShowOwedNotice();
    }

    // §13: a scan that hasn't arrived is a notice behind the fold, where it stays until it lands or the owner
    // dismisses what Plate stopped trying — never a passing status line.
    private void ShowOwedNotice()
    {
        if (Overlay is null)
        {
            return;
        }

        var notice = ScanSendWords.Notice(ScanCourier.Load());
        DogEar.SetNotice(Host, Overlay, OwedNoticeKey, notice is null ? null : new DogEar.Notice(
            notice.Headline,
            notice.Detail,
            notice.Action == ScanNoticeAction.Dismiss ? DogEar.Hues.Problem : DogEar.Hues.Caution,
            notice.Action == ScanNoticeAction.Dismiss ? "Dismiss" : "Try again",
            () =>
            {
                if (notice.Action == ScanNoticeAction.Dismiss)
                {
                    ScanCourier.Update(errands => errands.Forget());
                    ShowOwedNotice();
                }
                else
                {
                    ScanCourier.Update(errands => errands.TryNow(DateTime.Now));
                    SendOwed();
                }
            }));
    }

    private const string OwedNoticeKey = "scans-owed"; // not copy: a dog-ear key

    /// <summary>Plate came back to the front: anything owed and due is tried again, and the fold says what waits.</summary>
    public override void Resume()
    {
        Books.Resume();
        SendOwed();
    }

    // These bindings expose the ML Kit barcode *processing* API (not the turnkey GMS
    // code-scanner UI), so QR scanning captures a still frame and decodes it.
    private void TakeCodeFrame()
    {
        if (shell.Camera.Capture is not { } capture)
        {
            ShowStatus("The camera isn’t ready yet.");
            return;
        }

        var file = new Java.IO.File(Host.CacheDir, "qr-scan.jpg");
        var options = new ImageCapture.OutputFileOptions.Builder(file).Build();
        capture.TakePicture(options, ContextCompat.GetMainExecutor(Host),
            new QrCaptureCallback(this, file));
    }

    // The owner opens it, rather than the code opening itself. A QR sticker anyone can
    // print should not be able to navigate the phone the instant it enters the frame.
    private void OpenReading()
    {
        if (reading.Action != QrAction.OpenInBrowser)
        {
            return;
        }

        // Targeted explicitly at RestrictedBrowserActivity rather than left to the
        // device-owner persistent-preferred-activity pin, which a host's verified Android
        // App Links can outrank. Only http and https ever reach here — see QrScan.
        var uri = Android.Net.Uri.Parse(reading.Value);
        var intent = new Intent(Intent.ActionView, uri);
        intent.SetComponent(new ComponentName(RestrictedBrowserHandoff.Package, RestrictedBrowserHandoff.Activity));
        try
        {
            Host.StartActivity(intent);
        }
        catch (ActivityNotFoundException)
        {
            Host.StartActivity(new Intent(Intent.ActionView, uri));
        }
    }

    // The modern, non-privileged route: a normal app cannot touch the Wi-Fi config directly
    // on recent Android, so this hands one suggestion to the system, which shows the owner
    // its own add/join dialog rather than joining silently on the code's say-so.
    private void JoinWifiNetwork()
    {
        if (reading.Action != QrAction.JoinWifi || reading.Network is not { } network)
        {
            return;
        }

        var builder = new WifiNetworkSuggestion.Builder()
            .SetSsid(network.Ssid)
            .SetIsHiddenSsid(network.Hidden);
        if (!string.IsNullOrEmpty(network.Password))
        {
            switch (network.Security)
            {
                case WifiSecurity.Wpa2:
                    builder.SetWpa2Passphrase(network.Password);
                    break;
                case WifiSecurity.Wpa3:
                    builder.SetWpa3Passphrase(network.Password);
                    break;
            }
            // WifiSecurity.Open and WifiSecurity.Wep never reach here: Open sets no
            // passphrase at all, and QrScan never emits QrAction.JoinWifi for Wep.
        }

        var suggestions = new List<Android.OS.IParcelable> { builder.Build() };
        var intent = new Intent(Android.Provider.Settings.ActionWifiAddNetworks);
        intent.PutParcelableArrayListExtra(Android.Provider.Settings.ExtraWifiNetworkList, suggestions);
        try
        {
            Host.StartActivity(intent);
        }
        catch (ActivityNotFoundException)
        {
            ShowStatus("This phone can’t add a Wi-Fi network from here.");
        }
    }

    public override void OnShown(bool showing)
    {
        Books.OnShown(showing);
        if (Books.IsOpen)
        {
            return;
        }

        // Only the code face holds the camera, and only while it is the one on screen.
        if (!showing)
        {
            shell.Camera.Release();
        }
        else if (face == Face.Code && codePreview is not null)
        {
            shell.Camera.BindPreview(codePreview);
        }
    }

    public override void Pause()
    {
        Books.OnShown(false);
        shell.Camera.Release();
    }

    private void ShowStatus(string message)
    {
        status = message;
        if (statusLine is null)
        {
            return;
        }
        statusLine.Text = message;
        statusLine.Visibility = ViewStates.Visible;
    }

    private void HideStatus()
    {
        status = null;
        if (statusLine is not null)
        {
            statusLine.Visibility = ViewStates.Gone;
        }
    }

    private sealed class IntentSenderListener(ScanArea area, KeyAction? opening = null)
        : Java.Lang.Object, Android.Gms.Tasks.IOnSuccessListener
    {
        public void OnSuccess(Java.Lang.Object? result)
        {
            if (result is Android.Content.IntentSender sender)
            {
                area.Host.StartIntentSenderForResult(sender, DocumentScanRequest, null, 0, 0, 0);
                opening?.Succeeded();
            }
            else
            {
                opening?.Failed("the scanner returned no intent");
            }
        }
    }

    // Captures a still frame to the cache, then decodes any QR code in it.
    private sealed class QrCaptureCallback(ScanArea area, Java.IO.File file)
        : Java.Lang.Object, ImageCapture.IOnImageSavedCallback
    {
        public void OnImageSaved(ImageCapture.OutputFileResults? results)
        {
            var image = InputImage.FromFilePath(area.Host, Android.Net.Uri.FromFile(file)!);
            var options = new BarcodeScannerOptions.Builder()
                .SetBarcodeFormats(Barcode.FormatQrCode)
                .Build();
            BarcodeScanning.GetClient(options).Process(image)
                .AddOnSuccessListener(new QrResultListener(area))
                .AddOnFailureListener(new FailureListener(area, "Couldn’t read that frame"));
        }

        public void OnError(ImageCaptureException? exception) =>
            area.Host.RunOnUiThread(() => area.ShowStatus(
                "Couldn’t take that frame. Hold steady and try again."));
    }

    private sealed class QrResultListener(ScanArea area)
        : Java.Lang.Object, Android.Gms.Tasks.IOnSuccessListener
    {
        public void OnSuccess(Java.Lang.Object? result)
        {
            string? value = null;
            if (result is System.Collections.IEnumerable barcodes)
            {
                foreach (var item in barcodes)
                {
                    if (item is Barcode barcode && barcode.RawValue is not null)
                    {
                        value = barcode.RawValue;
                        break;
                    }
                }
            }

            // What the code MEANS is decided in Codex.Domain.Plate.QrScan, where it can be
            // tested without a camera. This used to end in an AlertDialog for anything that
            // was not a link, which §7 bans: the value goes on the page instead, with the
            // action it deserves in the pinned bar.
            area.reading = QrScan.Read(value);
            if (area.reading.Action == QrAction.Nothing)
            {
                area.ShowStatus("No code in that frame.");
                return;
            }
            area.Invalidate();
        }
    }

    // §7 again: a failure is a sentence on the page, not a toast the owner cannot re-read.
    private sealed class FailureListener(ScanArea area, string message, KeyAction? opening = null)
        : Java.Lang.Object, Android.Gms.Tasks.IOnFailureListener
    {
        public void OnFailure(Java.Lang.Exception e)
        {
            opening?.Failed($"{e.GetType().Name}: {e.Message}");
            HeadLog.Warn("Plate", message, e);
            area.Host.RunOnUiThread(() => area.ShowStatus($"{message}: {Storyworthtelling.Diagnostics.PlainError.Describe(e)}"));
        }
    }
}
