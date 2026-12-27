using System.Diagnostics;
using Android.App;
using Android.Graphics;
using Codex.BookPaper;
using Codex.Domain.Books;
using Codex.Domain.Diagnostics;
using Codex.Infrastructure.Plate;
using Codex.Tablet;
using Codex.Ui;
using Codex.Ui.Http;
using Codex.Ui.Voice;
using File = System.IO.File;
using Path = System.IO.Path;

namespace Plate;

/// <summary>A book that has reached the Library.</summary>
/// <param name="Id">Its file in Drive.</param>
/// <param name="Book">What it was held under here.</param>
/// <param name="Epub">A copy on the phone, to open.</param>
/// <param name="ForTablet">Whether a copy went on its way to the reMarkable.</param>
internal sealed record LandedBook(string Id, string Book, BookCard Card, int Pages, string Epub, string? Cover, DateTime At, IReadOnlyList<ShelvedBook> Library, bool ForTablet);

/// <summary>Where making a book has got to.</summary>
/// <param name="Doing">What is going on now, or null when nothing is.</param>
/// <param name="Problem">Why it stopped, when it did.</param>
/// <param name="ToCheck">Whether it stopped for the owner to look at some pages.</param>
internal sealed record MakingNews(string Book, string? Doing, string? Problem = null, bool ToCheck = false, LandedBook? Landed = null);

/// <summary>
/// Turns a held book's pages into an epub in the Library: Claude settles what the phone couldn't, the owner sees what is
/// left, the epub is bound and sent, and only then do the page photos go. It runs outside every screen, and what it has done
/// is written down as it goes, so a book Android cut short goes on when Plate next opens.
/// </summary>
internal static class BookMakingJob
{
    private const int LongSide = 1568;
    private const int AskQuality = 85;
    private const int BookQuality = 82;
    private const int CoverSide = 1400;
    private const int TabletSide = 1000;
    private static readonly TimeSpan WorthSaying = TimeSpan.FromSeconds(3);

    private static readonly SemaphoreSlim One = new(1, 1);
    private static readonly System.Threading.Lock Gate = new();
    private static readonly Dictionary<string, MakingNews> Latest = [];
    private static (string Book, BookMemory Memory)? last;

    /// <summary>Something has changed. Told off the UI thread.</summary>
    public static Action<MakingNews>? News { get; set; }

    /// <summary>A book's copy for the reMarkable has been tried, whether it landed or not. Told off the UI thread.</summary>
    public static Action? OnTablet { get; set; }

    public static MakingNews? For(string book)
    {
        lock (Gate)
        {
            return Latest.GetValueOrDefault(book);
        }
    }

    /// <summary>Forgets why it stopped, as the owner tries again or goes elsewhere.</summary>
    public static void Clear(string book)
    {
        lock (Gate)
        {
            if (Latest.GetValueOrDefault(book) is { Doing: null })
            {
                Latest.Remove(book);
            }
        }
    }

    private static void Tell(MakingNews news)
    {
        lock (Gate)
        {
            Latest[news.Book] = news;
        }
        News?.Invoke(news);
    }

    /// <summary>The book as its pages stand, put together. Slow, so never on the UI thread.</summary>
    public static BookDraft? Draft(string book)
    {
        if (BookStore.Shared.Find(book) is not { } held)
        {
            return null;
        }
        var took = Stopwatch.StartNew();
        var draft = BookDraft.Of([.. held.Pages.Select(page => page.Id)], Pages(held), BookStore.Shared.Making(book), MemoryOf(book));
        if (took.Elapsed > WorthSaying)
        {
            HeadLog.Info("Plate", PlateLogLines.BookTogether(draft.Pages.Count, draft.Doubts.Count, System.Environment.WorkingSet, took.Elapsed));
        }
        return draft;
    }

    // A whole Bible is too much to hold, so a page is read from its file each time it is wanted.
    private static PagesAsAsked Pages(HeldBook book) => new(book.Pages.Count, at =>
    {
        var file = BookStore.Reading(book.Id, book.Pages[at].Id);
        if (File.Exists(file) && HeldBookCodec.ReadPage(File.ReadAllText(file)) is { } reading)
        {
            return reading;
        }
        HeadLog.Warn("Plate", "BOOK a page’s reading is lost; it is asked about like a page with nothing on it");
        return new ReadPage(1, 1, []);
    });

    // Only the last book's is kept.
    private static BookMemory MemoryOf(string book)
    {
        lock (Gate)
        {
            if (last is not { } held || held.Book != book)
            {
                last = held = (book, new BookMemory());
            }
            return held.Memory;
        }
    }

    /// <summary>Makes the book, or goes on from wherever it stopped.</summary>
    /// <param name="asItIs">Whether to leave what is still in doubt, rather than stop for the owner.</param>
    public static async Task RunAsync(string book, VoiceGoogleAccount account, bool asItIs)
    {
        if (For(book) is { Doing: not null })
        {
            return;
        }
        Tell(new MakingNews(book, BookMakingWords.PuttingTogether));
        await One.WaitAsync();
        try
        {
            await Task.Run(async () =>
            {
                if (!BookStore.Shared.Making(book).Made)
                {
                    BookStore.Shared.ChangeMaking(book, making => making with { Going = true });
                    if (!asItIs && !await SettleAsync(book, account))
                    {
                        return;
                    }
                    Tell(new MakingNews(book, BookMakingWords.Binding));
                    Bind(book);
                    BookStore.Shared.ChangeMaking(book, making => making with { Going = false, Made = true });
                }
                Tell(new MakingNews(book, BookMakingWords.Sending));
                await SendAsync(book, account);
            });
        }
        catch (Exception e)
        {
            // By its shape only: a message could hold the book's words or its name.
            HeadLog.Quiet("Plate", "A scanned book couldn’t be made", e);
            BookStore.Shared.ChangeMaking(book, making => making with { Going = false });
            // A book deleted meanwhile has nothing left to say.
            Tell(new MakingNews(book, null, BookStore.Shared.Find(book) is null ? null : BookMakingWords.NotMade));
        }
        finally
        {
            One.Release();
        }
    }

    // Whether the book can go on to be bound.
    private static async Task<bool> SettleAsync(string book, VoiceGoogleAccount account)
    {
        var took = Stopwatch.StartNew();
        if (Draft(book) is not { } draft)
        {
            return false;
        }

        var outcome = SettleOutcome.Done;
        if (draft.NotAsked(BookAsks.Models).Count > 0)
        {
            Tell(new MakingNews(book, BookMakingWords.Asking));
            var options = VoiceOptionsAccess.ForHead(account.GetAccessToken, "Plate");
            await options.RefreshAsync(CancellationToken.None);
            var settler = new BookSettler(HeadHttp.WithTimeout(TimeSpan.FromMinutes(4)), options, HeadCredentialHealth.Store(), said => HeadLog.Warn("Plate", said));
            var run = await settler.RunAsync(draft.Ids, Pages(BookStore.Shared.Find(book)!), BookStore.Shared.Making(book),
                place => Cut(BookStore.Photo(book, draft.Ids[place.Page]), place.Strip, LongSide, AskQuality) ?? throw new IOException("A page’s photo can’t be opened."),
                making => BookStore.Shared.ChangeMaking(book, held => held with { Fixes = making.Fixes, Asked = making.Asked }), CancellationToken.None, MemoryOf(book));
            outcome = run.Outcome;
            HeadLog.Info("Plate", PlateLogLines.BookSettled($"{run.Outcome}", run.Doubts, run.Left, run.Requests, run.TokensRead, run.TokensWritten, took.Elapsed));
            draft = Draft(book);
        }

        if (outcome is SettleOutcome.Unreachable or SettleOutcome.Refused)
        {
            BookStore.Shared.ChangeMaking(book, making => making with { Going = false });
            Tell(new MakingNews(book, null, outcome == SettleOutcome.Refused ? BookMakingWords.Refused : BookMakingWords.Unreachable));
            return false;
        }
        if (draft is null || draft.ToCheck.Count > 0)
        {
            BookStore.Shared.ChangeMaking(book, making => making with { Going = false });
            Tell(new MakingNews(book, null, ToCheck: draft is not null));
            return false;
        }
        return true;
    }

    private static void Bind(string book)
    {
        var took = Stopwatch.StartNew();
        var held = BookStore.Shared.Find(book) ?? throw new IOException("The book is gone.");
        var draft = Draft(book) ?? throw new IOException("The book is gone.");
        var card = held.Card;
        var cover = File.Exists(BookStore.Cover(book)) ? Cut(BookStore.Cover(book), null, CoverSide, BookQuality) : null;
        var pictures = 0;
        var outline = new BookOutline();
        var fresh = BookStore.Epub(book) + ".new";
        using (var to = File.Create(fresh))
        {
            EpubWriter.Write(to, outline.Noting(draft.Chapters(asItIs: true)), new EpubDetails(EpubDetails.IdOf(book), NameOf(card), card.Author, new DateTimeOffset(held.StartedAt), "en",
                    card.Series.Length > 0 ? card.Series : null, card.Volume, cover),
                place =>
                {
                    pictures++;
                    return Cut(BookStore.Photo(book, draft.Ids[place.Page]), place.Box, LongSide, BookQuality);
                });
        }
        var bytes = new FileInfo(fresh).Length;
        File.Move(fresh, BookStore.Epub(book), overwrite: true);
        HeadLog.Info("Plate", PlateLogLines.BookMade(draft.Pages.Count, draft.Contents.Chapters, draft.Contents.Footnotes + draft.Contents.Endnotes, pictures, draft.ToCheck.Count, bytes, took.Elapsed));
        SetForTablet(held, draft, outline, cover);
    }

    // The epub keeps no margin on the reMarkable, so it has set pages of its own. A book that can't be set is still a book.
    private static void SetForTablet(HeldBook book, BookDraft draft, BookOutline outline, byte[]? cover)
    {
        var pdf = BookStore.ForTablet(book.Id);
        File.Delete(pdf);
        if (!book.Card.ToTablet)
        {
            return;
        }
        Tell(new MakingNews(book.Id, BookMakingWords.SettingForTablet));
        var took = Stopwatch.StartNew();
        var fresh = pdf + ".new";
        try
        {
            int pages;
            using (var to = File.Create(fresh))
            {
                pages = BookDocument.Write(to, draft.Chapters(asItIs: true), outline, new TabletBook(NameOf(book.Card), book.Card.Author, cover),
                    new BookPictures(place => Cut(BookStore.Photo(book.Id, draft.Ids[place.Page]), place.Box, TabletSide, BookQuality), page => draft.Pages[page].Width));
            }
            File.Move(fresh, pdf);
            HeadLog.Info("Plate", PlateLogLines.BookSet(pages, new FileInfo(pdf).Length, took.Elapsed));
        }
        catch (Exception e)
        {
            HeadLog.Quiet("Plate", "A scanned book couldn’t be set for the reMarkable", e);
            File.Delete(fresh);
        }
    }

    private static string NameOf(BookCard card) => card.Title.Length > 0 ? card.Title : "A scanned book";

    private static async Task SendAsync(string book, VoiceGoogleAccount account)
    {
        if (BookStore.Shared.Find(book) is not { } held)
        {
            return;
        }

        string id;
        var library = new PlateLibrary(account);
        try
        {
            id = await library.SendAsync(book, held.Card, BookStore.Epub(book), CancellationToken.None);
        }
        catch (Exception e)
        {
            HeadLog.Warn("Plate", $"BOOK not in Drive yet ({e.GetType().Name})");
            Tell(new MakingNews(book, null, BookMakingWords.Waiting));
            return;
        }

        IReadOnlyList<ShelvedBook> shelves = [new ShelvedBook(id, LibraryShelf.NameOf(held.Card), held.Card.Genre.Length > 0 ? held.Card.Genre : LibraryShelf.Unsorted, LibraryShelf.ShelfOf(held.Card))];
        try
        {
            var listed = await library.ListAsync(CancellationToken.None);
            shelves = listed.Any(shelved => shelved.Id == id) ? listed : [.. listed, .. shelves];
        }
        catch (Exception e)
        {
            // The book is in. Only the rest of the shelves can't be shown.
            HeadLog.Quiet("Plate", "The Library couldn’t be listed", e);
        }

        // A copy to open now; the last book's makes way for it.
        var folder = Path.Combine(Application.Context.CacheDir!.AbsolutePath, OutboxProvider.BooksFolder);
        if (Directory.Exists(folder))
        {
            Directory.Delete(folder, recursive: true);
        }
        Directory.CreateDirectory(folder);
        var epub = Path.Combine(folder, "book.epub");
        File.Copy(BookStore.Epub(book), epub);
        string? cover = null;
        if (File.Exists(BookStore.Cover(book)))
        {
            cover = Path.Combine(folder, "cover.jpg");
            File.Copy(BookStore.Cover(book), cover);
        }

        // Owed before the book's folder goes, and taken back if it doesn't.
        var forTablet = File.Exists(BookStore.ForTablet(book)) && BookStore.Shared.Making(book).Made;
        if (forTablet)
        {
            ScanCourier.OweBook(book, BookStore.ForTablet(book), NameOf(held.Card));
        }
        if (!BookStore.Shared.Finish(book))
        {
            ScanCourier.Update(errands => errands.WithoutBook(book));
            // Its pages changed on the way, so the scan stays and the next copy takes this one's place in Drive.
            Tell(new MakingNews(book, null));
            return;
        }
        lock (Gate)
        {
            last = null;
        }
        HeadLog.Info("Plate", "BOOK in the Library; its page photos are gone");
        Tell(new MakingNews(book, null, Landed: new LandedBook(id, book, held.Card, held.Pages.Count, epub, cover, DateTime.Now, shelves, forTablet)));
        if (forTablet)
        {
            await ScanCourier.RunAsync(account, new TabletPairing(account.GetAccessToken, () => VoiceGoogleAccount.IsSignedIn, "Plate"));
            OnTablet?.Invoke();
        }
    }

    /// <summary>A part of a picture, or the whole of it, no bigger than asked. Null when it can't be opened.</summary>
    public static byte[]? Cut(string file, Box? part, int longSide, int quality)
    {
        using var picture = Part(file, part, longSide);
        if (picture is null)
        {
            return null;
        }
        using var stream = new MemoryStream();
        picture.Compress(Bitmap.CompressFormat.Jpeg!, quality, stream);
        return stream.ToArray();
    }

    public static Bitmap? Part(string file, Box? part, int longSide)
    {
        if (!File.Exists(file))
        {
            return null;
        }
        using var decoder = BitmapRegionDecoder.NewInstance(file);
        if (decoder is null)
        {
            return null;
        }
        var box = part is { } place
            ? new Rect(Math.Max(0, (int)place.Left), Math.Max(0, (int)place.Top), Math.Min(decoder.Width, (int)Math.Ceiling(place.Right)), Math.Min(decoder.Height, (int)Math.Ceiling(place.Bottom)))
            : new Rect(0, 0, decoder.Width, decoder.Height);
        if (box.Width() < 1 || box.Height() < 1)
        {
            return null;
        }
        // Read at half size or less while that is still big enough, then brought to size.
        var sample = 1;
        while (Math.Max(box.Width(), box.Height()) / (sample * 2) >= longSide)
        {
            sample *= 2;
        }
        using var options = new BitmapFactory.Options { InSampleSize = sample };
        var picture = decoder.DecodeRegion(box, options);
        if (picture is null || Math.Max(picture.Width, picture.Height) <= longSide)
        {
            return picture;
        }
        using (picture)
        {
            var scale = longSide / (double)Math.Max(picture.Width, picture.Height);
            return Bitmap.CreateScaledBitmap(picture, Math.Max(1, (int)(picture.Width * scale)), Math.Max(1, (int)(picture.Height * scale)), true);
        }
    }
}
