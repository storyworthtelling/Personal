using Storyworthtelling.Voice.Tests.Support;

namespace Storyworthtelling.Voice.Tests;

/// <summary>The owner may move or rename any folder an app made in Drive, and the app goes on using it (owner's ruling).</summary>
public class DriveFoldersTests
{
    private static readonly DriveFolder Charts = new("Score charts", "score.charts", NameIsOurs: true);
    private static readonly DriveFolder Scans = new("Scans", "plate.scans", NameIsOurs: false);

    private readonly FakeDriveHandler drive = new();

    private Task<string> Ensure(DriveFolder folder) => DriveFolders.EnsureAsync(drive.Service(), folder, CancellationToken.None);

    private Task<string?> Find(DriveFolder folder) => DriveFolders.FindAsync(drive.Service(), folder, CancellationToken.None);

    private FakeDriveHandler.FakeFile Folder(string name, string? parent, string created)
    {
        var folder = drive.Add(name, parent, mimeType: DriveQuery.FolderMimeType);
        folder.Created = created;
        return folder;
    }

    private FakeDriveHandler.FakeFile Ours(string name, string parent, string content)
    {
        var file = drive.Add(name, parent, content);
        file.AppProperties["ours"] = name;
        return file;
    }

    [Fact]
    public async Task AFolderMovedAndRenamedIsStillTheOneUsed()
    {
        var made = await Ensure(Charts);
        var folder = drive.Files.Single();
        folder.Parent = "apps";
        drive.Files[0] = folder with { Name = "Sheet music" };

        Assert.Equal(made, await Ensure(Charts));
        Assert.Equal(made, await Find(Charts));
        Assert.Single(drive.Files);
    }

    [Fact]
    public async Task OneInTheTrashIsMadeAgain()
    {
        var made = await Ensure(Charts);
        drive.Files.Single().Trashed = true;

        Assert.NotEqual(made, await Ensure(Charts));
    }

    [Fact]
    public async Task LookingMakesAndMarksNothing()
    {
        Assert.Null(await Find(Charts));
        var old = Folder("Score charts", "apps", "2026-12-27T00:00:00Z");

        Assert.Equal(old.Id, await Find(Charts));
        Assert.Empty(old.Properties);
    }

    [Fact]
    public async Task TheFolderTheOwnerMovedIsTakenUpAndWhatWasSavedSinceComesToIt()
    {
        var moved = Folder("Score charts", "apps", "2026-12-27T00:00:00Z");
        Ours("Same.json", moved.Id, "a");
        Ours("Changed.json", moved.Id, "old");
        var again = Folder("Score charts", null, "2026-12-31T00:00:00Z");
        var same = Ours("Same.json", again.Id, "a");
        var changed = Ours("Changed.json", again.Id, "new");
        var theirs = drive.Add("The owner's own.txt", again.Id);

        Assert.Equal(moved.Id, await Ensure(Charts));

        Assert.Equal("score.charts", moved.Properties[DriveFolders.MarkKey]);
        Assert.Equal(moved.Id, changed.Parent);
        Assert.Equal(again.Id, same.Parent);
        Assert.Equal(again.Id, theirs.Parent);
        Assert.DoesNotContain(drive.Files, file => file.Trashed);
    }

    [Fact]
    public async Task APlainNameAwayFromTheTopIsOursOnlyWithOurFilesInIt()
    {
        var theirs = Folder("Scans", "papers", "2020-01-01T00:00:00Z");
        drive.Add("Deed.pdf", theirs.Id);

        var made = await Ensure(Scans);

        Assert.NotEqual(theirs.Id, made);
        Assert.Empty(theirs.Properties);
    }

    [Fact]
    public async Task APlainNameWithOurFilesInItIsTakenUpWhereverItIs()
    {
        var moved = Folder("Scans", "papers", "2026-12-31T00:00:00Z");
        Ours("Scan.pdf", moved.Id, "a");

        Assert.Equal(moved.Id, await Ensure(Scans));
    }

    [Fact]
    public async Task AFolderSharedWithThisAccountIsNotItsOwn()
    {
        var hers = drive.Add("Score charts", null, ownedByMe: false, mimeType: DriveQuery.FolderMimeType);
        hers.Properties[DriveFolders.MarkKey] = "score.charts";

        Assert.NotEqual(hers.Id, await Ensure(Charts));
    }

    [Fact]
    public async Task AFolderInsideAnotherIsFoundAfterItIsMovedOut()
    {
        var library = await Ensure(new DriveFolder("Library", "plate.library", NameIsOurs: false));
        var mark = DriveFolders.MarkOf("plate.library", "History");
        var made = await DriveFolders.EnsureInsideAsync(drive.Service(), library, "History", mark, CancellationToken.None);
        drive.Files.Single(file => file.Id == made).Parent = null;

        Assert.Equal(made, await DriveFolders.EnsureInsideAsync(drive.Service(), library, "History", mark, CancellationToken.None));
    }

    [Fact]
    public void AMarkFitsDriveHoweverLongTheWords()
    {
        var mark = DriveFolders.MarkOf("plate.library", new string('é', 300));

        Assert.True(DriveFolders.MarkKey.Length + mark.Length <= 124);
        Assert.NotEqual(DriveFolders.MarkOf("k", "ab", "c"), DriveFolders.MarkOf("k", "a", "bc"));
    }
}
