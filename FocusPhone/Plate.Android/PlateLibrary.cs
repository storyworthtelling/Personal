using System.Text;
using Codex.Domain.Books;
using Codex.Ui.Voice;
using Google.Apis.Drive.v3;
using Storyworthtelling.Google.Android;
using Storyworthtelling.Voice;
using DriveFile = Google.Apis.Drive.v3.Data.File;

namespace Plate;

/// <summary>
/// The Library in My Drive: every book Plate has made, by genre and then by series or author (<see cref="LibraryShelf"/>).
/// A book carries its scan's id, so sending it twice leaves one copy.
/// </summary>
internal sealed class PlateLibrary(VoiceGoogleAccount account)
{
    private const string Epub = "application/epub+zip";

    private static readonly DriveFolder Home = new(LibraryShelf.Folder, LibraryShelf.FolderMark, NameIsOurs: false);

    // not copy: app property keys on the Drive file
    private const string BookKey = "plateBook";
    private const string KindKey = "plateLibrary";
    private const string Kind = "epub";
    private const string GenreKey = "genre";
    private const string ShelfKey = "shelf";

    // Drive holds a property's name and value to this many bytes together.
    private const int MostBytes = 124;

    /// <returns>The file's id in Drive. Throws on any failure.</returns>
    public async Task<string> SendAsync(string book, BookCard card, string file, CancellationToken cancellationToken)
    {
        using var service = await ServiceAsync();
        using var content = File.OpenRead(file);
        var held = await DrivePaging.ListFilesAsync(service, DriveQuery.And(DriveQuery.AppPropertyIs(BookKey, book), "trashed=false"), "id", 1, cancellationToken);
        if (held.Count > 0)
        {
            var again = service.Files.Update(new DriveFile { Name = NameOf(card) }, held[0].Id, content, Epub);
            Check((await again.UploadAsync(cancellationToken)).Exception);
            return held[0].Id;
        }

        var folder = await DriveFolders.EnsureAsync(service, Home, cancellationToken);
        var path = LibraryShelf.Folders(card);
        for (var depth = 1; depth < path.Count; depth++)
        {
            var mark = DriveFolders.MarkOf(LibraryShelf.FolderMark, [.. path.Take(depth + 1).Skip(1)]);
            folder = await DriveFolders.EnsureInsideAsync(service, folder, path[depth], mark, cancellationToken);
        }
        var genre = card.Genre.Length > 0 ? card.Genre : LibraryShelf.Unsorted;
        var upload = service.Files.Create(new DriveFile
        {
            Name = NameOf(card),
            Parents = [folder],
            AppProperties = new Dictionary<string, string>
            {
                [BookKey] = book,
                [KindKey] = Kind,
                [GenreKey] = Fitted(GenreKey, genre),
                [ShelfKey] = Fitted(ShelfKey, LibraryShelf.ShelfOf(card)),
            },
            Properties = new Dictionary<string, string>
            {
                [LibraryShelf.BookKey] = LibraryShelf.BookMark,
                [LibraryShelf.GenreKey] = Fitted(LibraryShelf.GenreKey, genre),
                [LibraryShelf.ShelfKey] = Fitted(LibraryShelf.ShelfKey, LibraryShelf.ShelfOf(card)),
            },
        }, content, Epub);
        upload.Fields = "id";
        Check((await upload.UploadAsync(cancellationToken)).Exception);
        return upload.ResponseBody.Id;
    }

    /// <summary>Every book Plate has put in the Library.</summary>
    public async Task<IReadOnlyList<ShelvedBook>> ListAsync(CancellationToken cancellationToken)
    {
        using var service = await ServiceAsync();
        var files = await DrivePaging.ListFilesAsync(service, DriveQuery.And(DriveQuery.AppPropertyIs(KindKey, Kind), "trashed=false"), "id,name,appProperties", 200, cancellationToken);
        return [.. files.Select(file => new ShelvedBook(file.Id, file.Name.EndsWith(Ending, StringComparison.OrdinalIgnoreCase) ? file.Name[..^Ending.Length] : file.Name,
            Property(file, GenreKey) ?? LibraryShelf.Unsorted, Property(file, ShelfKey) ?? ""))];
    }

    private const string Ending = ".epub"; // not copy: a file ending

    private static string? Property(DriveFile file, string key) => file.AppProperties is { } held && held.TryGetValue(key, out var value) ? value : null;

    private static string NameOf(BookCard card) => LibraryShelf.NameOf(card) + Ending;

    private async Task<DriveService> ServiceAsync() => GoogleDrive.Service(await account.GetAccessToken(), "Plate");

    private static void Check(Exception? failure)
    {
        if (failure is not null)
        {
            throw new IOException("Drive did not take the book.", failure);
        }
    }

    private static string Fitted(string key, string value)
    {
        while (Encoding.UTF8.GetByteCount(key + value) > MostBytes)
        {
            value = value[..^(char.IsLowSurrogate(value[^1]) ? 2 : 1)];
        }
        return value;
    }
}
