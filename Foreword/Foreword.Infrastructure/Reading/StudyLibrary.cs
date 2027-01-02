using System.Text.Json;
using Codex.Domain.Books;
using Foreword.Domain.Reading;
using Google.Apis.Download;
using Google.Apis.Drive.v3;
using Microsoft.Extensions.Logging;
using Storyworthtelling.Voice;

namespace Foreword.Infrastructure.Reading;

/// <summary>A book in Drive's Library folder.</summary>
/// <param name="Stamp">Changes when the file does.</param>
public sealed record LibraryFile(string Id, string Name, string Genre, string Shelf, string Stamp);

/// <summary>The Library Plate fills in the owner's Drive, read only.</summary>
public interface ILibraryBooks
{
    Task<IReadOnlyList<LibraryFile>> ListAsync(CancellationToken cancellationToken);

    Task DownloadAsync(string id, Stream to, CancellationToken cancellationToken);
}

/// <summary>
/// Walks the Library's folders, wherever the owner keeps them: genre, then shelf, then books. Books moved out of them are
/// found by the property Plate puts on each (<see cref="LibraryShelf.BookKey"/>).
/// </summary>
public sealed class DriveLibraryBooks(Func<CancellationToken, Task<DriveService>> service) : ILibraryBooks
{
    // not copy: media types and a file ending
    private const string Epub = "application/epub+zip";
    private const string Ending = ".epub";
    private const int FoldersAtOnce = 25;

    private sealed record Folder(string Id, string Genre, string Shelf);

    public async Task<IReadOnlyList<LibraryFile>> ListAsync(CancellationToken cancellationToken)
    {
        using var drive = await service(cancellationToken);
        var home = await DriveFolders.FindAsync(drive, new DriveFolder(LibraryShelf.Folder, LibraryShelf.FolderMark, NameIsOurs: false), cancellationToken);
        var level = home is null ? [] : new List<Folder> { new(home, "", "") };
        var books = new List<LibraryFile>();
        for (var depth = 0; depth < 3 && level.Count > 0; depth++)
        {
            var next = new List<Folder>();
            foreach (var some in level.Chunk(FoldersAtOnce))
            {
                var inside = $"({string.Join(" or ", some.Select(folder => DriveQuery.ParentIs(folder.Id)))})"; // not copy: a query
                var kinds = $"({DriveQuery.FoldersOnly} or {DriveQuery.MimeTypeIs(Epub)})"; // not copy: a query
                foreach (var file in await DrivePaging.ListFilesAsync(drive, DriveQuery.And(inside, kinds, "trashed=false"), "id,name,mimeType,parents,md5Checksum", 200, cancellationToken)) // not copy: a query
                {
                    if (some.FirstOrDefault(folder => file.Parents?.Contains(folder.Id) == true) is not { } parent)
                    {
                        continue;
                    }

                    if (file.MimeType == Epub)
                    {
                        books.Add(Book(file, parent.Genre, parent.Shelf));
                    }
                    else
                    {
                        next.Add(parent.Genre.Length == 0 ? new Folder(file.Id, file.Name, "") : new Folder(file.Id, parent.Genre, file.Name));
                    }
                }
            }

            level = next;
        }

        // A book the owner moved out of the Library is still one of its books.
        var held = books.Select(book => book.Id).ToHashSet(StringComparer.Ordinal);
        var marked = DriveQuery.And(DriveQuery.PropertyIs(LibraryShelf.BookKey, LibraryShelf.BookMark), DriveQuery.Mine, "trashed=false"); // not copy: a query
        foreach (var file in await DrivePaging.ListFilesAsync(drive, marked, "id,name,md5Checksum,properties", 200, cancellationToken)) // not copy: a field mask
        {
            if (held.Add(file.Id))
            {
                books.Add(Book(file, Property(file, LibraryShelf.GenreKey), Property(file, LibraryShelf.ShelfKey)));
            }
        }

        return books;
    }

    private static LibraryFile Book(global::Google.Apis.Drive.v3.Data.File file, string genre, string shelf) =>
        new(file.Id, file.Name.EndsWith(Ending, StringComparison.OrdinalIgnoreCase) ? file.Name[..^Ending.Length] : file.Name, genre, shelf, file.Md5Checksum ?? "");

    private static string Property(global::Google.Apis.Drive.v3.Data.File file, string key) =>
        file.Properties is { } given && given.TryGetValue(key, out var value) ? value : "";

    public async Task DownloadAsync(string id, Stream to, CancellationToken cancellationToken)
    {
        using var drive = await service(cancellationToken);
        // The downloader reports a failure in what it returns rather than throwing.
        var progress = await drive.Files.Get(id).DownloadAsync(to, cancellationToken);
        if (progress.Status != global::Google.Apis.Download.DownloadStatus.Completed)
        {
            throw new IOException("Drive couldn’t send a book from the Library.", progress.Exception);
        }
    }
}

/// <summary>What is known of the Library: the Bible to read from, and every commentary with what it is about.</summary>
public sealed record StudyShelf(StudyBook? Bible, IReadOnlyList<StudyBook> Commentaries);

/// <summary>
/// Finds the Bible and the commentaries in the Library by themselves (they are never pointed at), and opens one when it is
/// read from. A book comes down from Drive once and is kept on the phone while its part of the Bible is being read.
/// </summary>
public sealed class StudyLibrary(ILibraryBooks books, Func<OwnReadingState> state, string folder, ILogger<StudyLibrary> logger)
{
    private const string IndexName = "library.json"; // not copy: a file on the phone

    // The Bible the owner reads (owner's ruling), ahead of any other that is scanned.
    private const string ReadFrom = "Fire Bible"; // not copy: a title

    private const int FrontMatter = 6;

    private readonly SemaphoreSlim gate = new(1, 1);
    private Index? held;

    /// <param name="Bible">Whether it turned out to be one.</param>
    /// <param name="Unread">It isn't a book Plate made, so it is passed over.</param>
    private sealed record Known(LibraryFile File, string Title, string Author, CommentaryKind? Kind, bool Bible, IReadOnlyList<int> Covers, int? Written = null, bool Opened = false, bool Unread = false);

    private sealed record Index(IReadOnlyList<Known> Books);

    /// <summary>The Library as it is now. When Drive can't be reached, as it last was.</summary>
    public async Task<StudyShelf> LookAsync(CancellationToken cancellationToken)
    {
        await gate.WaitAsync(cancellationToken);
        try
        {
            var before = held ??= LoadIndex();
            try
            {
                var files = await books.ListAsync(cancellationToken);
                var known = new List<Known>();
                foreach (var file in files)
                {
                    var same = before.Books.FirstOrDefault(book => book.File == file);
                    var named = Name(file);
                    var book = same is not null && same.Kind == named.Kind ? same : named;
                    // One whose name doesn't say what it is about has to be opened to find out.
                    if (book is { Kind: not null, Covers.Count: 0, Opened: false, Unread: false })
                    {
                        book = await Opened(book, cancellationToken);
                    }

                    known.Add(book);
                }

                Keep(new Index(known));
                logger.LogInformation("LIBRARY {Books} books: {Bibles} Bibles, {Commentaries} commentaries, {Unknown} not placed",
                    known.Count, known.Count(book => book.Bible), known.Count(book => book.Kind is not null), known.Count(book => book.Kind is not null && book.Covers.Count == 0));
            }
            catch (Exception ex) when (ex is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
            {
                logger.LogWarning("LIBRARY not looked through ({Kind}); using the last look", ex.GetType().Name);
            }

            return Shelf();
        }
        finally
        {
            gate.Release();
        }
    }

    /// <summary>
    /// Opens a book for reading, bringing it down first when it isn't here. Null when it isn't one Plate made. Throws when it
    /// can't be fetched.
    /// </summary>
    public async Task<T?> ReadAsync<T>(StudyBook book, Func<EpubReader, StudyBook, T> read, CancellationToken cancellationToken)
        where T : class
    {
        await gate.WaitAsync(cancellationToken);
        try
        {
            held ??= LoadIndex();
            if (held.Books.FirstOrDefault(known => known.File.Id == book.Id) is not { Unread: false } known)
            {
                return null;
            }

            if (!known.Opened)
            {
                known = await Opened(known, cancellationToken);
                Keep(new Index([.. held.Books.Select(other => other.File.Id == known.File.Id ? known : other)]));
            }

            if (known.Unread)
            {
                return null;
            }

            using var epub = new EpubReader(await FetchAsync(known.File, cancellationToken));
            return read(epub, Study(known));
        }
        finally
        {
            gate.Release();
        }
    }

    /// <summary>Lets go of the books not read from any more. They come down again when they are wanted.</summary>
    public void KeepOnly(IEnumerable<StudyBook> reading)
    {
        var keep = (held?.Books ?? []).Where(known => reading.Any(book => book.Id == known.File.Id)).Select(known => PathOf(known.File)).ToHashSet();
        try
        {
            foreach (var file in Directory.Exists(folder) ? Directory.EnumerateFiles(folder, "*.epub").Where(file => !keep.Contains(file)).ToList() : [])
            {
                File.Delete(file);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            logger.LogWarning("LIBRARY old copies not cleared ({Kind})", ex.GetType().Name);
        }
    }

    private StudyShelf Shelf()
    {
        var readable = (held?.Books ?? []).Where(book => !book.Unread).ToList();
        var bible = readable.Where(book => book.Bible)
            .OrderByDescending(book => book.Title.Contains(ReadFrom, StringComparison.OrdinalIgnoreCase)).ThenBy(book => book.Title, StringComparer.OrdinalIgnoreCase).FirstOrDefault();
        return new StudyShelf(bible is null ? null : Study(bible), [.. readable.Where(book => book.Kind is not null).Select(Study)]);
    }

    private StudyBook Study(Known book) => new(book.File.Id, book.Title, book.Author, book.Kind,
        state().Named.FirstOrDefault(named => named.Id == book.File.Id)?.Books ?? book.Covers, book.Written);

    private static Known Name(LibraryFile file)
    {
        var name = LibraryName.Of(file.Name, file.Genre, file.Shelf);
        return new Known(file, name.Title, name.Author, name.Kind, name.IsBible, name.Covers);
    }

    // What only the book itself can say: whether it can be read at all, what it is about and when it was written.
    private async Task<Known> Opened(Known book, CancellationToken cancellationToken)
    {
        try
        {
            using var epub = new EpubReader(await FetchAsync(book.File, cancellationToken));
            if (book.Kind is null)
            {
                return book with { Opened = true, Bible = epub.Chapters.Any(chapter => chapter.Scripture is not null) };
            }

            var chapters = epub.Chapters.Select(epub.Read);
            var covers = book.Covers.Count > 0 ? book.Covers
                : epub.Chapters.Any(chapter => chapter.Scripture is not null) ? [.. epub.Chapters.Where(chapter => chapter.Scripture is not null).Select(chapter => chapter.Scripture!.Value.Book).Distinct()]
                : CommentaryCut.Covers(chapters);
            var front = string.Join('\n', chapters.Take(FrontMatter).SelectMany(chapter => chapter.Blocks).Select(block => block.Text));
            return book with { Opened = true, Author = epub.Author.Length > 0 ? epub.Author : book.Author, Covers = covers, Written = CopyrightPage.Year(front) };
        }
        catch (InvalidDataException)
        {
            logger.LogWarning("LIBRARY a book that Plate didn’t make was passed over");
            return book with { Unread = true };
        }
    }

    private string PathOf(LibraryFile file) => Path.Combine(folder, $"{file.Id}-{file.Stamp}.epub");

    private async Task<Stream> FetchAsync(LibraryFile file, CancellationToken cancellationToken)
    {
        var path = PathOf(file);
        if (!File.Exists(path))
        {
            Directory.CreateDirectory(folder);
            var temporary = path + ".tmp";
            await using (var to = File.Create(temporary))
            {
                await books.DownloadAsync(file.Id, to, cancellationToken);
            }

            File.Move(temporary, path, overwrite: true);
        }

        return File.OpenRead(path);
    }

    private Index LoadIndex()
    {
        try
        {
            var path = Path.Combine(folder, IndexName);
            return File.Exists(path) ? JsonSerializer.Deserialize<Index>(File.ReadAllText(path)) ?? new Index([]) : new Index([]);
        }
        catch (Exception ex) when (ex is JsonException or IOException)
        {
            return new Index([]);
        }
    }

    private void Keep(Index index)
    {
        held = index;
        try
        {
            Directory.CreateDirectory(folder);
            var path = Path.Combine(folder, IndexName);
            File.WriteAllText(path + ".tmp", JsonSerializer.Serialize(index));
            File.Move(path + ".tmp", path, overwrite: true);
        }
        catch (IOException ex)
        {
            logger.LogWarning("LIBRARY index not kept ({Kind})", ex.GetType().Name);
        }
    }
}
