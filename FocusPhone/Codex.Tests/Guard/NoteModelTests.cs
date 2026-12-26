using System.Security.Cryptography;
using Xunit;

namespace Codex.Tests.Guard;

/// <summary>
/// The note model is the one the chart maker was written against and checked with. Another would answer in another order or
/// another shape, and the charts would be confident nonsense with nothing failing.
/// </summary>
public class NoteModelTests
{
    private static string Assets()
    {
        var folder = new DirectoryInfo(AppContext.BaseDirectory);
        while (!Directory.Exists(Path.Combine(folder.FullName, "FocusPhone", "Score.Android")))
        {
            folder = folder.Parent ?? throw new InvalidOperationException("The repository root was not found.");
        }
        return Path.Combine(folder.FullName, "FocusPhone", "Score.Android", "Assets");
    }

    [Fact]
    public void ItIsTheOneTheChartsWereCheckedWith()
    {
        var hash = Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(Path.Combine(Assets(), "note-model.tflite")))).ToLowerInvariant();
        Assert.StartsWith("3db297d54af8e01c", hash); // the first of it: enough to tell another file
    }

    [Fact]
    public void ItsLicenseTravelsWithIt()
    {
        var license = File.ReadAllText(Path.Combine(Assets(), "note-model-LICENSE.txt"));
        Assert.Contains("Apache License", license);
        Assert.Contains("Spotify", license);
        var project = File.ReadAllText(Path.Combine(Assets(), "..", "Score.Android.csproj"));
        Assert.Contains("note-model.tflite", project);
        Assert.Contains("note-model-LICENSE.txt", project);
    }
}
