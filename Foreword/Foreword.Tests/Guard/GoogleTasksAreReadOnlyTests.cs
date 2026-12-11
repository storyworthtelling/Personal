using System.Text.RegularExpressions;
using Foreword.Domain.Interfaces;
using Xunit;

namespace Foreword.Tests.Guard;

/// <summary>
/// Foreword owns its tasks; Google Tasks is read once and absorbed, never written. Once the owner
/// has lived in Foreword for a while the Google list can be deleted, and nothing here may have
/// quietly put anything back in it before then.
/// </summary>
public class GoogleTasksAreReadOnlyTests
{
    [Fact]
    public void TheClientCanOnlyRead()
    {
        var members = typeof(IGoogleTasksClient).GetMethods().Select(method => method.Name).ToList();

        Assert.Equal(["GetMyTasks"], members);
    }

    [Fact]
    public void NoSourceFileCallsAGoogleTasksWrite()
    {
        var write = new Regex(@"\.Tasks\s*\.\s*(Insert|Patch|Update|Delete|Clear|Move)\b", RegexOptions.Compiled);
        var root = RepoRoot();
        var offenders = Directory.EnumerateFiles(Path.Combine(root, "Foreword"), "*.cs", SearchOption.AllDirectories)
            .Where(file => !file.Contains("/obj/") && !file.Contains("/bin/") && !file.Contains("Foreword.Tests"))
            .Where(file => write.IsMatch(File.ReadAllText(file)))
            .Select(file => Path.GetRelativePath(root, file))
            .ToList();

        Assert.Empty(offenders);
    }

    private static string RepoRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "global.json")))
        {
            directory = directory.Parent;
        }

        return directory?.FullName ?? throw new InvalidOperationException("no repo root");
    }
}
