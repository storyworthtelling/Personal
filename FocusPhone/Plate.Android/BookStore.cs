using Android.App;
using Android.Content;
using Android.Graphics;
using Codex.Domain.Books;
using Codex.Ui;
using File = System.IO.File;
using Path = System.IO.Path;

namespace Plate;

/// <summary>
/// The books being scanned, each in a folder of its own in Plate's private files: what it is, its pages' photos and
/// readings, and any photo not read yet. Everything is written as it happens, so a book can take a week.
/// </summary>
internal sealed class BookStore
{
    public static BookStore Shared { get; } = new();

    private const string BookFile = "book.json";
    private const string MakingFile = "making.json";
    private const string ShotEnding = ".shot.jpg";
    private const string Preferences = "books";
    private const string WayKey = "way";
    private const string OverKey = "over";

    private readonly Lock gate = new();
    private readonly Dictionary<string, BookMaking> makings = [];
    private Dictionary<string, HeldBook>? books;

    private static ISharedPreferences Prefs => Application.Context.GetSharedPreferences(Preferences, FileCreationMode.Private)!;

    /// <summary>How the owner last took pages.</summary>
    public static TakingWay Way
    {
        get => Enum.TryParse<TakingWay>(Prefs.GetString(WayKey, null), out var way) ? way : TakingWay.HandsFree;
        set => Prefs.Edit()!.PutString(WayKey, value.ToString())!.Apply();
    }

    /// <summary>Whether the last page came out only once it was turned over, so the next is tried that way first.</summary>
    public static bool Over
    {
        get => Prefs.GetBoolean(OverKey, false);
        set => Prefs.Edit()!.PutBoolean(OverKey, value)!.Apply();
    }

    private static string Root => Path.Combine(Application.Context.FilesDir!.AbsolutePath, "books");

    /// <summary>Every book started, the last begun first.</summary>
    public IReadOnlyList<HeldBook> Books
    {
        get
        {
            lock (gate)
            {
                return [.. Loaded().Values.OrderByDescending(book => book.StartedAt)];
            }
        }
    }

    public HeldBook? Find(string id)
    {
        lock (gate)
        {
            return Loaded().GetValueOrDefault(id);
        }
    }

    private Dictionary<string, HeldBook> Loaded()
    {
        if (books is not null)
        {
            return books;
        }

        books = [];
        foreach (var folder in Directory.Exists(Root) ? Directory.GetDirectories(Root) : [])
        {
            var file = Path.Combine(folder, BookFile);
            if (File.Exists(file) && HeldBookCodec.Read(File.ReadAllText(file)) is { } book)
            {
                books[book.Id] = book;
            }
            else
            {
                HeadLog.Warn("Plate", "BOOK a held book’s own file couldn’t be read; its pages are still in their folder");
            }
        }
        return books;
    }

    public HeldBook Start(DateTime now)
    {
        var book = new HeldBook(now.ToString("yyyyMMddHHmmss", System.Globalization.CultureInfo.InvariantCulture), now, BookCard.Empty, []);
        Save(book);
        return book;
    }

    public void Save(HeldBook book)
    {
        lock (gate)
        {
            Loaded()[book.Id] = book;
            Directory.CreateDirectory(Folder(book.Id));
            // Beside it and then over it, so a phone that dies while writing leaves the last whole one.
            var fresh = PathOf(book.Id, BookFile + ".new");
            File.WriteAllText(fresh, HeldBookCodec.Write(book));
            File.Move(fresh, PathOf(book.Id, BookFile), overwrite: true);
        }
    }

    public HeldBook? Change(string id, Func<HeldBook, HeldBook> change)
    {
        HeldBook? changed;
        lock (gate)
        {
            if (!Loaded().TryGetValue(id, out var book))
            {
                return null;
            }
            changed = change(book);
            // An epub made from other pages is no longer this book.
            if (!ReferenceEquals(changed.Pages, book.Pages) && Making(id) is { Made: true } or { Going: true })
            {
                ChangeMaking(id, making => making with { Made = false, Going = false });
            }
            Save(changed);
        }
        return changed;
    }

    /// <summary>How far the book has come on its way to an epub.</summary>
    public BookMaking Making(string id)
    {
        lock (gate)
        {
            if (!makings.TryGetValue(id, out var making))
            {
                var file = PathOf(id, MakingFile);
                makings[id] = making = BookMaking.Read(File.Exists(file) ? File.ReadAllText(file) : null);
            }
            return making;
        }
    }

    public BookMaking ChangeMaking(string id, Func<BookMaking, BookMaking> change)
    {
        lock (gate)
        {
            var making = change(Making(id));
            makings[id] = making;
            // A book deleted while it was being made has no folder to write in.
            if (Directory.Exists(Folder(id)))
            {
                var fresh = PathOf(id, MakingFile + ".new");
                File.WriteAllText(fresh, making.Write());
                File.Move(fresh, PathOf(id, MakingFile), overwrite: true);
            }
            return making;
        }
    }

    /// <summary>Lets go of a book that has reached Drive, photos and all, unless its pages changed while it was on its way.</summary>
    public bool Finish(string id)
    {
        lock (gate)
        {
            if (!Making(id).Made)
            {
                return false;
            }
            Remove(id);
            makings.Remove(id);
            Forget(id);
            return true;
        }
    }

    /// <summary>Takes a book off the list. Its folder stays until <see cref="Forget"/>, so this can be undone.</summary>
    public void Remove(string id)
    {
        lock (gate)
        {
            Loaded().Remove(id);
        }
    }

    /// <summary>Deletes a removed book's folder, unless it was put back.</summary>
    public void Forget(string id)
    {
        lock (gate)
        {
            if (!Loaded().ContainsKey(id) && Directory.Exists(Folder(id)))
            {
                Directory.Delete(Folder(id), recursive: true);
            }
        }
    }

    /// <summary>Deletes a removed page's files, unless it was put back.</summary>
    public void ForgetPage(string id, string page)
    {
        lock (gate)
        {
            if (Loaded().GetValueOrDefault(id)?.Pages.Any(held => held.Id == page) != true)
            {
                File.Delete(Photo(id, page));
                File.Delete(Small(id, page));
                File.Delete(Reading(id, page));
            }
        }
    }

    private static string Folder(string id) => Path.Combine(Root, id);

    private static string PathOf(string id, string file) => Path.Combine(Folder(id), file);

    public static string Photo(string id, string page) => PathOf(id, page + ".jpg");

    /// <summary>The same page small, for the grid.</summary>
    public static string Small(string id, string page) => PathOf(id, page + ".small.jpg");

    public static string Reading(string id, string page) => PathOf(id, page + ".json");

    /// <summary>The finished epub, until it has reached Drive.</summary>
    public static string Epub(string id) => PathOf(id, "book.epub");

    /// <summary>The copy set for the reMarkable, until the epub has reached Drive. None when it isn't wanted or couldn't be made.</summary>
    public static string ForTablet(string id) => PathOf(id, "tablet.pdf");

    public static string Cover(string id) => PathOf(id, "cover.jpg");

    public static string TitlePage(string id) => PathOf(id, "title.jpg");

    /// <summary>A new photo's file, named for when and how it was taken, so photos are read in order even after a restart.</summary>
    public static string NewShot(string id, DateTime now, TakingWay way) =>
        PathOf(id, $"{now:yyyyMMddHHmmssfff}.{way}{ShotEnding}");

    /// <summary>The photos taken and not read yet, oldest first.</summary>
    public static IReadOnlyList<(string File, TakingWay Way)> Shots(string id) => Directory.Exists(Folder(id))
        ? [.. Directory.GetFiles(Folder(id), "*" + ShotEnding).Order(StringComparer.Ordinal)
            .Select(file => (file, Enum.TryParse<TakingWay>(Path.GetFileName(file).Split('.')[1], out var way) ? way : TakingWay.TwoPages))]
        : [];

    public static void WriteJpeg(Bitmap picture, string file, int quality)
    {
        using var stream = File.Create(file);
        picture.Compress(Bitmap.CompressFormat.Jpeg!, quality, stream);
    }
}
