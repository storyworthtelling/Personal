using System.Security.Cryptography;
using System.Text;
using Google.Apis.Drive.v3;
using DriveData = Google.Apis.Drive.v3.Data;

namespace Storyworthtelling.Voice;

/// <summary>A folder an app keeps in Drive.</summary>
/// <param name="Name">What it is called when it is made. The owner may rename it.</param>
/// <param name="Mark">What it is known by for good, wherever it is and whatever it is called. Frozen once shipped.</param>
/// <param name="NameIsOurs">Whether the name alone says a folder is the app's. False for a plain word such as "Scans",
/// which the owner may well use for a folder of their own.</param>
public sealed record DriveFolder(string Name, string Mark, bool NameIsOurs);

/// <summary>
/// The one way an app finds or makes a folder in Drive (owner's ruling, Jan 2027): the owner may move or rename any folder an
/// app made, and the app goes on using it. Folders used to be looked for by name at the top of My Drive only, so one moved
/// away was made again, empty.
///
/// <para>A folder carries its mark as a Drive property, which moves with it and which every app can read. One made before
/// there were marks is taken up by name, and marked: the one the owner moved somewhere before the one made again at the top,
/// whose files are then moved into it. Nothing is ever deleted.</para>
/// </summary>
public static class DriveFolders
{
    /// <summary>The Drive property every app folder carries.</summary>
    public const string MarkKey = "swtFolder";

    private const string Top = "root";
    private const string FolderFields = "id,createdTime,properties";

    /// <summary>The folder's id, or null when there is none. Changes nothing in Drive.</summary>
    public static async Task<string?> FindAsync(DriveService drive, DriveFolder folder, CancellationToken cancellationToken) =>
        await MarkedAsync(drive, folder.Mark, cancellationToken)
        ?? (await UnmarkedAsync(drive, folder, cancellationToken)).FirstOrDefault()?.Id;

    /// <summary>The folder's id, made when there is none.</summary>
    public static async Task<string> EnsureAsync(DriveService drive, DriveFolder folder, CancellationToken cancellationToken)
    {
        if (await MarkedAsync(drive, folder.Mark, cancellationToken) is { } marked)
        {
            return marked;
        }

        var unmarked = await UnmarkedAsync(drive, folder, cancellationToken);
        if (unmarked.Count == 0)
        {
            return await MakeAsync(drive, Top, folder.Name, folder.Mark, cancellationToken);
        }

        var home = unmarked[0].Id;
        foreach (var again in unmarked.Skip(1).Where(other => other.AtTop))
        {
            await GatherAsync(drive, again.Id, home, cancellationToken);
        }

        // Marked last, so a pass cut short gathers the rest the next time.
        await MarkAsync(drive, home, folder.Mark, cancellationToken);
        return home;
    }

    /// <summary>A folder made inside another one. Once made it is found by its mark, wherever it goes.</summary>
    public static async Task<string> EnsureInsideAsync(DriveService drive, string parentId, string name, string mark, CancellationToken cancellationToken)
    {
        if (await MarkedAsync(drive, mark, cancellationToken) is { } marked)
        {
            return marked;
        }

        var found = await ListAsync(drive, DriveQuery.And(DriveQuery.InFolder(parentId), DriveQuery.FoldersOnly, DriveQuery.NameIs(name)), cancellationToken);
        // One marked as something else isn't taken from it.
        if (found.FirstOrDefault(Unclaimed) is not { } held)
        {
            return await MakeAsync(drive, parentId, name, mark, cancellationToken);
        }

        await MarkAsync(drive, held.Id, mark, cancellationToken);
        return held.Id;
    }

    /// <summary>A mark for something named by words of any length, which Drive would refuse as a property.</summary>
    public static string MarkOf(string kind, params string[] parts) =>
        $"{kind}.{Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(string.Join('\n', parts))))[..24]}";

    private sealed record Unmarked(string Id, bool AtTop);

    private static async Task<string?> MarkedAsync(DriveService drive, string mark, CancellationToken cancellationToken) =>
        (await ListAsync(drive, DriveQuery.And(DriveQuery.PropertyIs(MarkKey, mark), DriveQuery.FoldersOnly, DriveQuery.Mine, "trashed=false"), cancellationToken))
            .FirstOrDefault()?.Id;

    /// <summary>The app's folders from before there were marks, the one to use first.</summary>
    private static async Task<IReadOnlyList<Unmarked>> UnmarkedAsync(DriveService drive, DriveFolder folder, CancellationToken cancellationToken)
    {
        var named = (await ListAsync(drive, DriveQuery.And(DriveQuery.Name(folder.Name), DriveQuery.FoldersOnly, DriveQuery.Mine), cancellationToken))
            .Where(Unclaimed).ToList();
        if (named.Count == 0)
        {
            return [];
        }

        var top = (await ListAsync(drive, DriveQuery.And(DriveQuery.InFolder(Top), DriveQuery.FoldersOnly, DriveQuery.NameIs(folder.Name)), cancellationToken))
            .Select(file => file.Id).ToHashSet(StringComparer.Ordinal);
        var ours = new List<Unmarked>();
        foreach (var file in named)
        {
            if (folder.NameIsOurs || top.Contains(file.Id) || (await OurFilesAsync(drive, file.Id, cancellationToken)).Count > 0)
            {
                ours.Add(new Unmarked(file.Id, top.Contains(file.Id)));
            }
        }

        return [.. ours.OrderBy(one => one.AtTop)];
    }

    private static bool Unclaimed(DriveData.File file) => file.Properties?.ContainsKey(MarkKey) != true;

    /// <summary>The files in a folder that this app put there: Drive shows an app's own properties to that app alone.</summary>
    private static async Task<IReadOnlyList<DriveData.File>> OurFilesAsync(DriveService drive, string folderId, CancellationToken cancellationToken) =>
        [.. (await DrivePaging.ListFilesAsync(drive, DriveQuery.InFolder(folderId), "id,name,md5Checksum,appProperties", 200, cancellationToken))
            .Where(file => file.AppProperties is { Count: > 0 })];

    /// <summary>Moves this app's files from a folder made again into the one it was made in place of, but for exact copies.</summary>
    private static async Task GatherAsync(DriveService drive, string from, string to, CancellationToken cancellationToken)
    {
        var held = (await OurFilesAsync(drive, to, cancellationToken)).Select(file => (file.Name, file.Md5Checksum)).ToHashSet();
        foreach (var file in await OurFilesAsync(drive, from, cancellationToken))
        {
            if (held.Contains((file.Name, file.Md5Checksum)))
            {
                continue;
            }

            var move = drive.Files.Update(new DriveData.File(), file.Id);
            move.AddParents = to;
            move.RemoveParents = from;
            await move.ExecuteAsync(cancellationToken);
        }
    }

    private static Task MarkAsync(DriveService drive, string id, string mark, CancellationToken cancellationToken) =>
        drive.Files.Update(new DriveData.File { Properties = Marks(mark) }, id).ExecuteAsync(cancellationToken);

    private static async Task<string> MakeAsync(DriveService drive, string parentId, string name, string mark, CancellationToken cancellationToken)
    {
        var make = drive.Files.Create(new DriveData.File
        {
            Name = name,
            MimeType = DriveQuery.FolderMimeType,
            Parents = [parentId],
            Properties = Marks(mark),
        });
        make.Fields = "id";
        return (await make.ExecuteAsync(cancellationToken)).Id ?? throw new IOException("Drive made a folder but returned no id for it.");
    }

    private static Dictionary<string, string> Marks(string mark) => new() { [MarkKey] = mark };

    /// <summary>Oldest first, so the answer never depends on the order Drive lists them in.</summary>
    private static async Task<IReadOnlyList<DriveData.File>> ListAsync(DriveService drive, string query, CancellationToken cancellationToken) =>
        [.. (await DrivePaging.ListFilesAsync(drive, query, FolderFields, 100, cancellationToken))
            .OrderBy(file => file.CreatedTimeDateTimeOffset ?? DateTimeOffset.MaxValue)
            .ThenBy(file => file.Id, StringComparer.Ordinal)];
}
