using Xunit;

namespace Foreword.Tests.Guard;

/// <summary>
/// The rotations editor is the only way a standing list reaches the prayer page, and it was reachable only inside
/// Settings' folded Prayer group. Today's bar opens Reading, which holds it (the reading plan's approved mock-up);
/// this fails if either button or its wiring goes.
/// </summary>
public class PrayerListsAreReachableTests
{
    [Fact]
    public void TodayOpensReadingAndReadingOpensThePrayerLists()
    {
        var pages = Path.Combine(RepoRoot(), "Foreword", "Foreword.Android", "Pages");
        var code = File.ReadAllText(Path.Combine(pages, "MainPage.xaml.cs"));

        Assert.Contains("reading.Clicked += OnReadingClicked;", code, StringComparison.Ordinal);
        Assert.Contains("SetBar(reading, deliverNow);", code, StringComparison.Ordinal);
        Assert.Contains("OnReadingClicked(object sender, EventArgs e) => await Navigation.PushAsync(new ReadingPage());", code, StringComparison.Ordinal);

        var reading = File.ReadAllText(Path.Combine(pages, "ReadingPage.cs"));
        Assert.Contains("Row(\"Prayer lists\", \"\", Act(\"Open\", \"QuietButton\", OpenListsAsync))", reading, StringComparison.Ordinal);
        Assert.Matches(@"OpenListsAsync\(\)\s*=>\s*await Navigation\.PushAsync\(IPlatformApplication\.Current!\.Services\.GetRequiredService<RotationsPage>\(\)\)", reading);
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
