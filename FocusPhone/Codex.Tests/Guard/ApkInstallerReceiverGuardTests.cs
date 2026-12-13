using Xunit;

namespace Codex.Tests.Guard;

/// <summary>
/// "Install from GitHub now" hands the settings screen to the installer, which registered its result receiver on that
/// screen. When the screen went away during the install, Android dropped the receiver with it, and the unregister in
/// the installer's finally threw "Receiver not registered", hiding the install's real outcome. The receiver lives on
/// the application's context, which outlives any screen. The installer cannot run here, so this reads the source.
/// </summary>
public class ApkInstallerReceiverGuardTests
{
    [Fact]
    public void TheResultReceiverIsRegisteredOnTheApplicationContext()
    {
        var source = File.ReadAllText(Path.Combine(
            RepoRoot(), "FocusPhone", "Codex.Ui.Android", "ApkInstaller.cs"));

        Assert.DoesNotContain("context.RegisterReceiver(", source);
        Assert.DoesNotContain("context.UnregisterReceiver(", source);
        Assert.Contains("context.ApplicationContext", source);
    }

    private static string RepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "CLAUDE.md")))
        {
            dir = dir.Parent;
        }
        return dir?.FullName ?? throw new InvalidOperationException("Repository root not found.");
    }
}
