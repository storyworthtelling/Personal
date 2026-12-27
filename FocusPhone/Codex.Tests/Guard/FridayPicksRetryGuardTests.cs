using Xunit;

namespace Codex.Tests.Guard;

/// <summary>
/// The recommender's failure came back as "nothing to recommend", so the weekly run called itself done and Friday's pile was
/// lost, with the workout's request that had already been cleared (log loop, week of 2026-12-27).
/// </summary>
public class FridayPicksRetryGuardTests
{
    private static readonly string Worker = LogLoopSource.File("FocusPhone/Score.Android/FridayPicksWorker.cs");

    [Fact]
    public void AFailedAskIsTriedAgain()
    {
        var asked = Worker.IndexOf("taste.WeeklyDiscoveriesAsync(", StringComparison.Ordinal);
        var retry = Worker.IndexOf("Result.InvokeRetry()", StringComparison.Ordinal);

        Assert.True(asked >= 0 && retry > asked, "A failed ask doesn't ask WorkManager for another run.");
        Assert.Contains("Task<IReadOnlyList<Recommendation>?> WeeklyDiscoveriesAsync(", LogLoopSource.File("FocusPhone/Score.Android/Google/MusicTasteService.cs"), StringComparison.Ordinal);
    }

    [Fact]
    public void NothingIsSpentBeforeTheAnswerIsIn()
    {
        var retry = Worker.IndexOf("Result.InvokeRetry()", StringComparison.Ordinal);

        Assert.True(Worker.IndexOf("MusicSettingsStore.TempoGap = null", StringComparison.Ordinal) > retry, "The workout's request is cleared before the answer is in.");
        Assert.True(Worker.IndexOf("store.History = ", StringComparison.Ordinal) > retry, "The crate joins the history before the answer is in.");
    }
}
