using System.Collections.Concurrent;
using System.Diagnostics;
using Android.Graphics;
using Codex.Domain.Books;
using Codex.Domain.Diagnostics;
using Codex.Infrastructure.Plate;
using Codex.Ui;
using Codex.Ui.Voice;
using Storyworthtelling.Diagnostics;
using File = System.IO.File;

namespace Plate;

/// <summary>A page of a book has been read, or the reading has stopped.</summary>
/// <param name="Problem">Why it stopped, when it did.</param>
internal sealed record PageTold(string Book, string? Problem = null);

/// <summary>
/// Reads a book's pages one at a time, outside every screen: the ones just scanned, then the ones in a finished scan from
/// Drive. How far it has come is written down after every page, so it goes on where it stopped when Plate next opens.
/// </summary>
internal static class BookReading
{
    private const int PhotoQuality = 78;
    private const int SmallQuality = 70;
    private const int SmallWidth = 220;
    private const int CoverSide = 1400;
    private const int MostFailures = 3;

    private static readonly SemaphoreSlim One = new(1, 1);
    private static readonly ConcurrentDictionary<string, byte> Queued = new();
    private static readonly ConcurrentDictionary<string, TransferState> Arriving = new();

    /// <summary>Told off the UI thread.</summary>
    public static Action<PageTold>? Told { get; set; }

    /// <summary>Told off the UI thread that more of a book's scan is here, or that its connection dropped.</summary>
    public static Action<string>? Arrived { get; set; }

    /// <summary>How the scan is coming on, in words, and how much of it is done.</summary>
    public static (string Words, double? Share) Progress(string book, DriveScan scan)
    {
        var coming = Arriving.TryGetValue(book, out var state) ? ((long Done, long Total, bool Waiting)?)(state.Done, state.Total, state.Waiting) : null;
        return (BookWords.Reading(scan, coming), scan.Pages is { } all ? scan.Done / (double)all
            : coming is { Total: > 0 } here ? here.Done / (double)here.Total : null);
    }

    /// <summary>Whether any page of this book still waits to be read.</summary>
    public static bool IsWaiting(string book) => BookStore.Waiting(book).Count > 0 || BookStore.Shared.Find(book)?.Scan is { Finished: false };

    /// <summary>Reads whatever waits for this book, in order.</summary>
    public static async Task RunAsync(string book, VoiceGoogleAccount account)
    {
        // One more run after the one that is going is enough: it reads whatever is waiting by then.
        if (!IsWaiting(book) || !Queued.TryAdd(book, 0))
        {
            return;
        }
        using var awake = TransferService.Hold();
        await One.WaitAsync();
        Queued.TryRemove(book, out _);
        try
        {
            await Task.Run(() => ReadScanned(book));
            if (BookStore.Shared.Find(book)?.Scan is { Finished: false } scan)
            {
                await FromDriveAsync(book, scan, account);
            }
        }
        catch (Exception e)
        {
            HeadLog.Quiet("Plate", "A book’s pages couldn’t be read", e);
            Told?.Invoke(new PageTold(book, PlainError.Describe(e, "Drive")));
        }
        finally
        {
            One.Release();
        }
    }

    private static void ReadScanned(string book)
    {
        // Asked again after each one, because more may be scanned meanwhile.
        while (BookStore.Shared.Find(book) is not null && BookStore.Waiting(book) is [var scan, ..])
        {
            var file = BookStore.Waiting(book, scan);
            var problem = Keep(book, scan, "the scanner", () => Upright(file)) ? null : BookWords.NotReading;
            // The book may have been deleted, folder and all, while this was read.
            if (File.Exists(file))
            {
                File.Delete(file);
            }
            Told?.Invoke(new PageTold(book, problem));
        }
    }

    private static async Task FromDriveAsync(string book, DriveScan scan, VoiceGoogleAccount account)
    {
        var took = Stopwatch.StartNew();
        var file = BookStore.Pdf(book);
        if (!File.Exists(file))
        {
            using var stop = new CancellationTokenSource();
            try
            {
                await new PlateDrive(account).DownloadAsync(scan.File, file, state =>
                {
                    Arriving[book] = state;
                    // A book deleted meanwhile isn't worth the rest of its scan.
                    if (BookStore.Shared.Find(book) is null)
                    {
                        stop.Cancel();
                    }
                    Arrived?.Invoke(book);
                }, stop.Token);
            }
            catch (System.OperationCanceledException) when (stop.IsCancellationRequested)
            {
                HeadLog.Info("Plate", "BOOK scan from Drive: stopped, the book was deleted");
                return;
            }
            finally
            {
                Arriving.TryRemove(book, out _);
            }
        }
        await Task.Run(() =>
        {
            PdfPages pdf;
            try
            {
                pdf = new PdfPages(file);
            }
            catch (Exception e)
            {
                HeadLog.Quiet("Plate", "A scan of a book couldn’t be opened", e);
                File.Delete(file);
                Told?.Invoke(new PageTold(book, BookWords.NotOpened));
                return;
            }

            using (pdf)
            {
                if (scan.Pages is null)
                {
                    HeadLog.Info("Plate", PlateLogLines.BookScanHere(pdf.Count, new FileInfo(file).Length, took.Elapsed));
                    BookStore.Shared.Change(book, held => held with { Scan = scan with { Pages = pdf.Count } });
                    Told?.Invoke(new PageTold(book));
                }
                for (var failed = 0; BookStore.Shared.Find(book)?.Scan is { Finished: false } now;)
                {
                    failed = Keep(book, new PageScan($"scan-{now.Done + 1:0000}"), "Drive", () => pdf.Picture(now.Done)) ? 0 : failed + 1;
                    if (failed == MostFailures)
                    {
                        // One bad page is a gap the page numbers show. Several in a row is a scan that can't be read.
                        Told?.Invoke(new PageTold(book, BookWords.NotReading));
                        return;
                    }
                    BookStore.Shared.Change(book, held => held with { Scan = held.Scan! with { Done = now.Done + 1 } });
                    Told?.Invoke(new PageTold(book));
                }
            }
            if (File.Exists(file))
            {
                File.Delete(file);
            }
        });
    }

    // Reads one page and puts it where it belongs. False when it couldn't be read.
    private static bool Keep(string book, PageScan scan, string from, Func<Bitmap> picture)
    {
        var took = Stopwatch.StartNew();
        try
        {
            using var page = BookPageReader.Read(picture());
            if (BookStore.Shared.Find(book) is not { } before)
            {
                return true;
            }
            HeadLog.Info("Plate", PlateLogLines.BookPage(from, page.Page.Lines.Sum(line => line.Words.Count),
                LineReader.Median(page.Page.Lines.Select(line => line.Size)), page.Crisp, page.Numbers.Count > 0, page.Flattened, took.Elapsed));

            if (before.Pages.Count == 0 && !File.Exists(BookStore.Cover(book)) && BookFront.IsCover(page.Page))
            {
                using var cover = Scaled(page.Picture, Math.Min(1, CoverSide / (double)Math.Max(page.Picture.Width, page.Picture.Height)));
                BookStore.WriteJpeg(cover, BookStore.Cover(book), 85);
                return true;
            }

            BookStore.WriteJpeg(page.Picture, BookStore.Photo(book, scan.Id), PhotoQuality);
            using (var small = Scaled(page.Picture, SmallWidth / (double)page.Picture.Width))
            {
                BookStore.WriteJpeg(small, BookStore.Small(book, scan.Id), SmallQuality);
            }
            File.WriteAllText(BookStore.Reading(book, scan.Id), HeldBookCodec.WritePage(page.Page));
            var held = new HeldPage(scan.Id, DateTime.Now, page.Numbers, page.Crisp, Print.TooSmall(page.Page));
            BookStore.Shared.Change(book, now => now.With(held, scan));
            if (scan.Over is { } old)
            {
                BookStore.Shared.ForgetPage(book, old);
            }
            return true;
        }
        catch (Exception e)
        {
            // By its shape only: a message could hold the page's words.
            HeadLog.Quiet("Plate", "A page of a book couldn’t be read", e);
            return false;
        }
    }

    private static Bitmap Scaled(Bitmap picture, double by) =>
        Bitmap.CreateScaledBitmap(picture, Math.Max(1, (int)(picture.Width * by)), Math.Max(1, (int)(picture.Height * by)), true)!;

    private static Bitmap Upright(string file)
    {
        var picture = BitmapFactory.DecodeFile(file) ?? throw new IOException("A scanned page can’t be opened.");
        using var exif = new Android.Media.ExifInterface(file);
        var turn = exif.GetAttributeInt(Android.Media.ExifInterface.TagOrientation, 1) switch { 3 => 180, 6 => 90, 8 => 270, _ => 0 };
        if (turn == 0)
        {
            return picture;
        }
        using var matrix = new Matrix();
        matrix.PostRotate(turn);
        using (picture)
        {
            return Bitmap.CreateBitmap(picture, 0, 0, picture.Width, picture.Height, matrix, true)!;
        }
    }
}
