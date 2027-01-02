using Codex.Tablet;
using Android.App;
using Codex.Domain.Diagnostics;
using Codex.Domain.Plate;
using Codex.Infrastructure.Plate;
using Codex.Ui;
using Codex.Ui.Voice;
using Storyworthtelling.Remarkable;
using Storyworthtelling.Time;
using Storyworthtelling.Voice.Health;

namespace Plate;

/// <summary>
/// Takes each filed scan to the places it is owed (<see cref="ScanErrands"/>; Phase 2, release 1): the reMarkable's
/// root and Plate's Scans folder in Drive. Runs when a scan is sent, whenever Plate comes back to the front, and on
/// the dog-ear's Try again; one run at a time, one place at a time.
///
/// <para>The PDF is read from its own file under Documents on every try and streamed with its length, never held whole
/// in memory: a long scan held as bytes beside its pages is how a send ran the phone out of memory. The book is a small
/// file of its own, written whole under one lock; the words read off each scan's pages wait beside it until Drive has
/// them.</para>
/// </summary>
public static class ScanCourier
{
    private static readonly SemaphoreSlim OneRun = new(1, 1);
    private static readonly object BookLock = new();

    private static string Folder => Application.Context.FilesDir!.AbsolutePath;

    private static string BookPath => Path.Combine(Folder, "scan-errands.json");

    /// <summary>Told off the UI thread how far a scan has come on its way to Drive.</summary>
    public static Action<TransferState>? Sending { get; set; }

    // Where Drive is taking each scan, so an upload Android cut short goes on.
    private static string SessionPath(string id) => Path.Combine(Folder, "scan-upload", id + ".txt");

    private static string TextPath(string id) => Path.Combine(Folder, "scan-text", id + ".txt");

    /// <summary>The book as it stands. One that does not read is said in the log and started again: the scans themselves are under Documents.</summary>
    public static ScanErrands Load()
    {
        lock (BookLock)
        {
            var text = File.Exists(BookPath) ? File.ReadAllText(BookPath) : null;
            if (ScanErrandsCodec.Read(text) is { } errands)
            {
                return errands;
            }

            HeadLog.Warn("Plate", "The scan errands file didn’t read; starting it again");
            return ScanErrands.Empty;
        }
    }

    // A scanned book's tablet copy waits here once its own folder is gone.
    private static string Books => Path.Combine(Folder, "tablet-books");

    /// <summary>Takes over a scanned book's tablet copy and owes it to the reMarkable.</summary>
    public static void OweBook(string book, string pdf, string title)
    {
        // Under the one lock, so no run finds the file before it is owed and clears it away.
        lock (BookLock)
        {
            Directory.CreateDirectory(Books);
            var kept = Path.Combine(Books, $"{book}.pdf");
            File.Move(pdf, kept, overwrite: true);
            Update(errands => errands.OweBook(book, Android.Net.Uri.FromFile(new Java.IO.File(kept))!.ToString()!, title, DateTime.Now));
        }
    }

    // A copy that landed, or that the owner has let go of, is no use to anyone.
    private static void ClearBooks()
    {
        lock (BookLock)
        {
            if (!Directory.Exists(Books))
            {
                return;
            }
            var owed = Load().Owed.Select(o => Android.Net.Uri.Parse(o.Document)?.Path).ToHashSet();
            foreach (var file in Directory.GetFiles(Books).Where(file => !owed.Contains(file)))
            {
                File.Delete(file);
            }
        }
    }

    /// <summary>Changes the book and writes it whole, through a temporary file so a cut write leaves the old one.</summary>
    public static ScanErrands Update(Func<ScanErrands, ScanErrands> change)
    {
        lock (BookLock)
        {
            var next = change(Load());
            var temporary = BookPath + ".new";
            File.WriteAllText(temporary, ScanErrandsCodec.Write(next));
            File.Move(temporary, BookPath, overwrite: true);
            return next;
        }
    }

    /// <summary>Keeps the words read off a scan's pages until Drive has them.</summary>
    public static void KeepText(string id, string? text)
    {
        if (text is null)
        {
            return;
        }
        Directory.CreateDirectory(Path.GetDirectoryName(TextPath(id))!);
        File.WriteAllText(TextPath(id), text);
    }

    /// <summary>
    /// Tries everything due. Returns the places that took a scan this run, or nothing when another run is going.
    /// Never throws: each place's failure is settled into the book and said in the log.
    /// </summary>
    public static async Task<IReadOnlyList<ScanLeg>> RunAsync(VoiceGoogleAccount account, TabletPairing remarkable)
    {
        if (!await OneRun.WaitAsync(0))
        {
            return [];
        }

        try
        {
            using var awake = Load().Due(DateTime.Now).Count > 0 ? TransferService.Hold() : null;
            var landed = new List<ScanLeg>();
            int notYet = 0, letGo = 0;
            foreach (var owed in Load().Due(DateTime.Now))
            {
                var (problem, reason) = await TryAsync(owed, account, remarkable);
                var book = Update(errands => errands.Settle(owed.Id, owed.Leg, DateTime.Now, problem, reason));
                var stopped = book.LetGoes.Any(o => o.Id == owed.Id && o.Leg == owed.Leg);
                HeadLog.Info("Plate", PlateLogLines.Leg(owed.Leg, problem, stopped));

                if (problem is null)
                {
                    landed.Add(owed.Leg);
                }
                else if (stopped)
                {
                    letGo++;
                }
                else
                {
                    notYet++;
                }

                if (!book.Waiting.Any(o => o.Id == owed.Id && o.Leg == ScanLeg.Drive))
                {
                    File.Delete(TextPath(owed.Id));
                    new UploadSession(SessionPath(owed.Id)).Forget();
                }
            }

            ClearBooks();
            if (landed.Count + notYet + letGo > 0)
            {
                HeadLog.Info("Plate", PlateLogLines.Errands(landed.Count, notYet, letGo, Load().Waiting.Count));
            }
            return landed;
        }
        catch (Exception e)
        {
            // The book itself would not write. The scans are under Documents; the next run tries again.
            HeadLog.Warn("Plate", "A run over the owed scans didn’t finish", e);
            return [];
        }
        finally
        {
            OneRun.Release();
        }
    }

    private static async Task<(ScanSendProblem? Problem, string? Reason)> TryAsync(
        OwedScan owed, VoiceGoogleAccount account, TabletPairing remarkable)
    {
        if (owed.Leg == ScanLeg.Remarkable && !TabletPairing.IsPaired)
        {
            return (ScanSendProblem.NotPaired, null);
        }
        if (owed.Leg == ScanLeg.Drive && !VoiceGoogleAccount.IsSignedIn)
        {
            return (ScanSendProblem.NotSignedIn, null);
        }

        var document = Android.Net.Uri.Parse(owed.Document)!;
        if (SizeOf(document) is not { } length)
        {
            return (ScanSendProblem.Gone, null);
        }
        if (owed.Leg == ScanLeg.Remarkable && RemarkableLimits.TooLarge(length) is { } tooLarge)
        {
            return (ScanSendProblem.TooLarge, tooLarge.Sentence);
        }

        try
        {
            using var pdf = Open(document);
            if (owed.Leg == ScanLeg.Remarkable)
            {
                await remarkable.DeliverToRoot(ScanDelivery.TabletTitle(owed.Title), pdf, length);
            }
            else
            {
                var text = File.Exists(TextPath(owed.Id)) ? await File.ReadAllTextAsync(TextPath(owed.Id)) : null;
                await new PlateDrive(account).UploadAsync(owed.Id, owed.Title, pdf, text, new UploadSession(SessionPath(owed.Id)),
                    state => Sending?.Invoke(state), CancellationToken.None);
            }
            return (null, null);
        }
        catch (Exception e)
        {
            var problem = e switch
            {
                FileNotFoundException or Java.IO.FileNotFoundException => ScanSendProblem.Gone,
                _ when NetworkFailure.IsOffline(e) => ScanSendProblem.NoNetwork,
                RemarkableRefusedException => ScanSendProblem.TabletRefused,
                DriveRefusedException { IsFull: true } => ScanSendProblem.DriveFull,
                Storyworthtelling.Google.GoogleSignInRequiredException => ScanSendProblem.NotSignedIn,
                _ => ScanSendProblem.Failed,
            };
            HeadLog.Warn("Plate", $"A scan of {length / 1024} KB didn’t reach {owed.Leg} ({problem}), try {owed.Failures + 1}", e);
            if (owed.Leg == ScanLeg.Remarkable && problem == ScanSendProblem.Failed && !RemarkableLimits.WorthAnotherTry(length, owed.Failures + 1))
            {
                return (ScanSendProblem.TabletRefused, $"{Quantities.Size(length)} didn’t go through in two tries");
            }
            return (problem, (e as RemarkableRefusedException)?.Sentence);
        }
    }

    // By its descriptor, because an upload that goes on has to seek and a resolver's own stream may not.
    private static Stream Open(Android.Net.Uri document)
    {
        var file = Application.Context.ContentResolver!.OpenFileDescriptor(document, "r")
            ?? throw new FileNotFoundException("The scan could not be opened.");
        return new FileStream(new Microsoft.Win32.SafeHandles.SafeFileHandle((IntPtr)file.DetachFd(), ownsHandle: true), FileAccess.Read);
    }

    // OpenableColumns.SIZE, by its value.
    private const string SizeColumn = "_size"; // not copy: a provider column name

    // The scan's size from MediaStore, or null when it is no longer there.
    private static long? SizeOf(Android.Net.Uri document)
    {
        if (document is { Scheme: "file", Path: { } path })
        {
            return File.Exists(path) ? new FileInfo(path).Length : null;
        }
        try
        {
            using var cursor = Application.Context.ContentResolver!.Query(document, [SizeColumn], null, null, null);
            if (cursor is null || !cursor.MoveToFirst() || cursor.IsNull(0))
            {
                return null;
            }
            return cursor.GetLong(0);
        }
        catch (Exception e) when (e is Java.Lang.SecurityException or Java.Lang.IllegalArgumentException)
        {
            return null;
        }
    }
}
