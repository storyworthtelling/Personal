using System.Diagnostics;
using Android.App;
using Android.Graphics;
using Codex.Domain.Books;
using Codex.Domain.Diagnostics;
using Codex.Ui;
using File = System.IO.File;

namespace Plate;

/// <summary>What became of one photo of a book.</summary>
/// <param name="Numbers">The printed numbers of the new pages it gave, in order; empty when it gave none.</param>
/// <param name="Problem">What to say when the photo is no use.</param>
internal sealed record ShotRead(string Book, IReadOnlyList<int?> Numbers, string? Problem);

/// <summary>
/// Reads a book's photos one at a time behind the camera, so taking pages never waits for reading them. A photo stays in
/// the book's folder until its pages are kept, so one that Android cut short is read the next time Plate opens.
/// </summary>
internal static class BookReading
{
    private const int PhotoQuality = 78;
    private const int SmallQuality = 70;
    private const int SmallWidth = 220;

    private static readonly SemaphoreSlim One = new(1, 1);

    /// <summary>A photo has been read. Told off the UI thread.</summary>
    public static Action<ShotRead>? Read { get; set; }

    /// <summary>Whether photos of this book are still being read.</summary>
    public static bool Waiting(string book) => BookStore.Shots(book).Count > 0;

    /// <summary>Reads whatever is waiting for this book, in order.</summary>
    public static async Task RunAsync(string book)
    {
        await One.WaitAsync();
        try
        {
            // Asked again after each one, because more are taken meanwhile.
            while (BookStore.Shared.Find(book) is not null && BookStore.Shots(book) is [var shot, ..])
            {
                var read = await Task.Run(() => ReadOne(book, shot.File, shot.Way));
                // The book may have been deleted, folder and all, while this was read.
                if (File.Exists(shot.File))
                {
                    File.Delete(shot.File);
                }
                Read?.Invoke(read);
            }
        }
        finally
        {
            One.Release();
        }
    }

    private static ShotRead ReadOne(string book, string file, TakingWay way)
    {
        var took = Stopwatch.StartNew();
        try
        {
            if (BookPageReader.Read(Application.Context, file, two: way != TakingWay.OnePage) is not { } pages)
            {
                HeadLog.Info("Plate", PlateLogLines.BookPagesFailed(way, "no paper found"));
                return new ShotRead(book, [], BookWords.NoPages);
            }

            // Print this small is misread, so it is asked for again rather than kept: a page held is one the book never asks for.
            if (pages.Any(page => Print.TooSmall(page.Page)))
            {
                HeadLog.Info("Plate", PlateLogLines.BookPagesFailed(way, "letters too small"));
                pages.ToList().ForEach(page => page.Dispose());
                return new ShotRead(book, [], BookWords.MoveCloser);
            }

            var takenAt = File.GetLastWriteTime(file);
            var held = new List<HeldPage>();
            foreach (var page in pages)
            {
                var id = $"{takenAt:yyyyMMddHHmmssfff}-{held.Count + 1}";
                BookStore.WriteJpeg(page.Picture, BookStore.Photo(book, id), PhotoQuality);
                using (var small = Bitmap.CreateScaledBitmap(page.Picture, SmallWidth, Math.Max(1, SmallWidth * page.Picture.Height / page.Picture.Width), true)!)
                {
                    BookStore.WriteJpeg(small, BookStore.Small(book, id), SmallQuality);
                }
                File.WriteAllText(BookStore.Reading(book, id), HeldBookCodec.WritePage(page.Page));
                held.Add(new HeldPage(id, takenAt, page.Numbers, page.Crisp));
            }

            var before = BookStore.Shared.Find(book);
            var after = BookStore.Shared.Change(book, now => now.With(held));
            // Pages that weren't wanted, and the one just replaced, leave no files behind.
            foreach (var gone in held.Concat(before?.Pages ?? []).Except(after?.Pages ?? []))
            {
                BookStore.Shared.ForgetPage(book, gone.Id);
            }

            HeadLog.Info("Plate", PlateLogLines.BookPages(way, pages.Count, pages.Sum(page => page.Page.Lines.Sum(line => line.Words.Count)),
                pages.Max(page => page.Page.Lines.Count == 0 ? 0 : page.Page.Lines.Average(line => line.Size)),
                pages.Max(page => page.Crisp), pages.Any(page => page.Numbers.Count > 0), took.Elapsed));
            pages.ToList().ForEach(page => page.Dispose());
            var kept = held.Where(page => after?.Pages.Contains(page) == true).ToList();
            return new ShotRead(book, Numbers(after, kept), null);
        }
        catch (Exception e)
        {
            // By its shape only: a message could hold the page's words.
            HeadLog.Quiet("Plate", "A photo of a book couldn’t be read", e);
            return new ShotRead(book, [], BookWords.NotRead);
        }
    }

    private static List<int?> Numbers(HeldBook? book, List<HeldPage> held) =>
        [.. held.Select(page => book?.Pages.ToList().IndexOf(page) is >= 0 and var at ? book.Count.Numbers[at] : null)];
}
