using System.Text.RegularExpressions;

namespace RepoGuards.Tests;

/// <summary>
/// The owner may move anything an app makes in Drive, and the app still finds it (owner's ruling, Jan 2027). Four folders were
/// looked for by name at the top of My Drive, so moving one made the app start another.
/// </summary>
public class DriveFoldersAreFoundAnywhereTests
{
    // The log folder is looked for by name anywhere in Drive, and on the partner's phone is one shared with it.
    private static readonly string[] Makers = ["Storyworthtelling.Voice/DriveFolders.cs", "Storyworthtelling.Voice/Logs/DriveLogFolder.cs"];

    [Theory]
    [InlineData(@"\bMimeType\s*=\s*(DriveQuery\.)?Folder\w*")]
    [InlineData(@"\bMimeType\s*=\s*""application/vnd\.google-apps\.folder""")]
    [InlineData(@"InFolder\(""root""\)|ParentIs\(""root""\)|Parents\s*=\s*\[""root""\]")]
    public void OnlyDriveFoldersMakesAFolderOrLooksAtTheTopOfDrive(string pattern)
    {
        var found = GuardScan.Files(GuardScan.RepoRoot())
            .Where(file => file.EndsWith(".cs", StringComparison.Ordinal))
            .Where(file => Regex.IsMatch(File.ReadAllText(file), pattern))
            .Select(file => Path.GetRelativePath(GuardScan.RepoRoot(), file).Replace('\\', '/'))
            .Where(file => !file.Contains(".Tests/", StringComparison.Ordinal) && !Makers.Contains(file))
            .ToList();

        Assert.True(found.Count == 0, "Find or make a Drive folder with Storyworthtelling.Voice.DriveFolders:\n" + string.Join("\n", found));
    }
}
