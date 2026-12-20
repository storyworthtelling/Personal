using Xunit;

namespace Foreword.Tests.Guard;

/// <summary>
/// The rotations editor is the only way a standing list reaches the prayer page, and it was reachable only inside
/// Settings' folded Prayer group. Today opens it in one tap from its bar (the wall calendar's approved mock-up);
/// this fails if that button or its wiring goes.
/// </summary>
public class PrayerListsAreReachableTests
{
    [Fact]
    public void TodayHasAButtonThatOpensThePrayerLists()
    {
        var pages = Path.Combine(RepoRoot(), "Foreword", "Foreword.Android", "Pages");
        var code = File.ReadAllText(Path.Combine(pages, "MainPage.xaml.cs"));

        Assert.Contains("prayerLists.Clicked += OnPrayerListsClicked;", code, StringComparison.Ordinal);
        Assert.Contains("SetBar(prayerLists, deliverNow);", code, StringComparison.Ordinal);
        Assert.Matches(@"OnPrayerListsClicked\(object sender, EventArgs e\)\s*=>\s*await Navigation\.PushAsync\(\s*IPlatformApplication\.Current!\.Services\.GetRequiredService<RotationsPage>\(\)\)", code);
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
