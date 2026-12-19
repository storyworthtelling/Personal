using Codex.Domain.Audio;
using Xunit;

namespace Codex.Tests.Music;

/// <summary>
/// Playing's switch between the last music queue and the last podcast queue (owner's request, Dec 2026): each queue
/// picks up at the item it was last on, so switching away and back loses nothing.
/// </summary>
public class QueueResumeTests
{
    private static readonly DateTimeOffset Noon = new(2026, 12, 19, 12, 0, 0, TimeSpan.Zero);

    private static PlaybackProgress At(string id, int seconds, int length, int minutesAgo) =>
        new(id, TimeSpan.FromSeconds(seconds), TimeSpan.FromSeconds(length), Noon.AddMinutes(-minutesAgo));

    [Fact]
    public void AQueuePicksUpAtTheItemLastPlayed()
    {
        var resume = QueueResume.Pick(["a", "b", "c"], [At("a", 200, 240, 30), At("b", 61, 300, 5)]);

        Assert.Equal(new QueueResume.Point(1, "b"), resume);
    }

    [Fact]
    public void AFinishedItemMovesOnToTheNext()
    {
        var resume = QueueResume.Pick(["a", "b", "c"], [At("b", 299, 300, 5)]);

        Assert.Equal(new QueueResume.Point(2, "c"), resume);
    }

    [Fact]
    public void AFinishedLastItemStartsItAgain()
    {
        var resume = QueueResume.Pick(["a", "b"], [At("b", 299, 300, 5)]);

        Assert.Equal(new QueueResume.Point(1, "b"), resume);
    }

    [Fact]
    public void ProgressOutsideTheQueueIsIgnored()
    {
        var resume = QueueResume.Pick(["a", "b"], [At("z", 10, 300, 1), At("b", 10, 300, 50)]);

        Assert.Equal(new QueueResume.Point(1, "b"), resume);
    }

    [Fact]
    public void AQueueNeverPlayedStartsAtTheTop() =>
        Assert.Equal(new QueueResume.Point(0, "a"), QueueResume.Pick(["a", "b"], []));

    [Fact]
    public void AnEmptyQueueHasNothingToResume() =>
        Assert.Null(QueueResume.Pick([], [At("a", 10, 300, 1)]));
}
