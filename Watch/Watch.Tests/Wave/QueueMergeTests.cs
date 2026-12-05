using Watch.Domain.Wave;
using static Watch.Tests.Wave.WaveFixtures;

namespace Watch.Tests.Wave;

/// <summary>
/// One queue shared by both devices (A18, P14 W-6.1.4): either edits it, each keeps its own copy while apart, and once they
/// hear each other both hold the same queue, whichever merged and in whatever order. A reorder is one revision past what
/// its side had heard; a resume point is no revision at all, so a player's ticks never undo the other's reorder.
/// </summary>
public class QueueMergeTests
{
    private static readonly string[] Three = [FieldNotes, LowTide, HarborLights];

    private const string Added = "t3333333333333333";

    private static WaveQueue Start(WaveSide by = WaveSide.Phone) => QueueMerge.Edit(QueueMerge.Empty(WaveMedium.Music), Three, by, T0);

    private static IReadOnlyList<string> Order(WaveQueue queue) => [.. queue.Items.Select(item => item.Id)];

    private static TimeSpan ResumeOf(WaveQueue queue, string id) => queue.Items.Single(item => item.Id == id).Resume;

    [Fact]
    public void AnEmptyQueueIsRevisionZero()
    {
        var empty = QueueMerge.Empty(WaveMedium.Podcast);

        Assert.Equal(WaveMedium.Podcast, empty.Medium);
        Assert.Empty(empty.Items);
        Assert.Equal(0, empty.Revision);
    }

    [Fact]
    public void AnEditIsOnePastWhatItHeard()
    {
        var first = Start();
        var second = QueueMerge.Edit(first, [LowTide, FieldNotes], WaveSide.Watch, T0.AddMinutes(1));

        Assert.Equal(1, first.Revision);
        Assert.Equal(2, second.Revision);
        Assert.Equal(WaveSide.Watch, second.By);
        Assert.Equal(T0.AddMinutes(1), second.At);
        Assert.Equal([LowTide, FieldNotes], Order(second));
    }

    [Fact]
    public void AnEditKeepsEachIdOnce()
    {
        var queue = QueueMerge.Edit(QueueMerge.Empty(WaveMedium.Music), [FieldNotes, LowTide, FieldNotes, HarborLights, LowTide], WaveSide.Phone, T0);

        Assert.Equal(Three, Order(queue));
    }

    [Fact]
    public void AnEditIsCutToTheLimit()
    {
        var order = Enumerable.Range(0, WaveLimits.QueueItems + 10).Select(index => $"t{index:x16}").ToList();

        var queue = QueueMerge.Edit(QueueMerge.Empty(WaveMedium.Music), order, WaveSide.Phone, T0);

        Assert.Equal(order.Take(WaveLimits.QueueItems), Order(queue));
    }

    [Fact]
    public void AnEditKeepsTheResumePointsOfWhatItKeeps()
    {
        var played = QueueMerge.Resumed(Start(), FieldNotes, TimeSpan.FromSeconds(80), T0.AddMinutes(2));

        var reordered = QueueMerge.Edit(played, [HarborLights, FieldNotes, Added], WaveSide.Watch, T0.AddMinutes(3));

        Assert.Equal(TimeSpan.FromSeconds(80), ResumeOf(reordered, FieldNotes));
        Assert.Equal(T0.AddMinutes(2), reordered.Items.Single(item => item.Id == FieldNotes).ResumeAt);
        Assert.Equal(TimeSpan.Zero, ResumeOf(reordered, Added));
        Assert.Equal(DateTimeOffset.UnixEpoch, reordered.Items.Single(item => item.Id == Added).ResumeAt);
    }

    [Fact]
    public void AnEditKeepsOnlyItsMediumsItems()
    {
        // A music queue holds tracks and a podcast queue episodes, as the codec reads them.
        var queue = QueueMerge.Edit(QueueMerge.Empty(WaveMedium.Music), [FieldNotes, Bread, "not an id", LowTide], WaveSide.Phone, T0);

        Assert.Equal([FieldNotes, LowTide], Order(queue));
    }

    [Fact]
    public void AResumePointNeverMakesARevision()
    {
        var queue = Start();

        var played = QueueMerge.Resumed(queue, LowTide, TimeSpan.FromSeconds(40), T0.AddMinutes(1));

        Assert.Equal(queue.Revision, played.Revision);
        Assert.Equal(queue.By, played.By);
        Assert.Equal(queue.At, played.At);
        Assert.Equal(TimeSpan.FromSeconds(40), ResumeOf(played, LowTide));
    }

    [Fact]
    public void AnOlderResumePointChangesNothing()
    {
        var played = QueueMerge.Resumed(Start(), LowTide, TimeSpan.FromSeconds(40), T0.AddMinutes(2));

        var stale = QueueMerge.Resumed(played, LowTide, TimeSpan.FromSeconds(5), T0.AddMinutes(1));

        Assert.True(QueueMerge.Same(played, stale));
    }

    [Fact]
    public void AResumePointForAnItemNotQueuedChangesNothing()
    {
        var queue = Start();

        Assert.True(QueueMerge.Same(queue, QueueMerge.Resumed(queue, Bread, TimeSpan.FromMinutes(3), T0.AddMinutes(1))));
    }

    [Fact]
    public void AResumePointIsNeverPastTheLongest()
    {
        var played = QueueMerge.Resumed(Start(), LowTide, TimeSpan.FromDays(3), T0.AddMinutes(1));

        Assert.Equal(WaveLimits.Length, ResumeOf(played, LowTide));
    }

    [Fact]
    public void TheLaterEditWins()
    {
        var phone = Start();
        var watch = QueueMerge.Edit(phone, [HarborLights], WaveSide.Watch, T0.AddMinutes(1));

        Assert.Equal([HarborLights], Order(QueueMerge.Merge(phone, watch)));
        Assert.Equal([HarborLights], Order(QueueMerge.Merge(watch, phone)));
        Assert.True(QueueMerge.IsLater(watch, phone));
        Assert.False(QueueMerge.IsLater(phone, watch));
    }

    [Fact]
    public void AnEditMadeAfterHearingWinsWhateverTheClocks()
    {
        // The watch's clock is five minutes behind, but it heard revision 1 and edited after it, so its edit is revision 2.
        var phone = Start();
        var watch = QueueMerge.Edit(phone, [LowTide], WaveSide.Watch, T0.AddMinutes(-5));

        Assert.Equal([LowTide], Order(QueueMerge.Merge(phone, watch)));
    }

    [Fact]
    public void EditsMadeApartAgreeOnBothSides()
    {
        // Both edited revision 1 while apart: the later moment's order wins, on both, whole.
        var start = Start();
        var phone = QueueMerge.Edit(start, [LowTide, FieldNotes], WaveSide.Phone, T0.AddMinutes(4));
        var watch = QueueMerge.Edit(start, [HarborLights], WaveSide.Watch, T0.AddMinutes(6));

        Assert.Equal([HarborLights], Order(QueueMerge.Merge(phone, watch)));
        Assert.True(QueueMerge.Same(QueueMerge.Merge(phone, watch), QueueMerge.Merge(watch, phone)));
    }

    [Fact]
    public void AtTheSameMomentThePhonesEditWins()
    {
        var start = Start();
        var phone = QueueMerge.Edit(start, [LowTide], WaveSide.Phone, T0.AddMinutes(4));
        var watch = QueueMerge.Edit(start, [HarborLights], WaveSide.Watch, T0.AddMinutes(4));

        Assert.Equal([LowTide], Order(QueueMerge.Merge(phone, watch)));
        Assert.Equal([LowTide], Order(QueueMerge.Merge(watch, phone)));
    }

    [Fact]
    public void ATickNeverUndoesTheOthersReorder()
    {
        // The phone plays Field Notes and keeps its place; meanwhile the watch reorders. Both survive the merge.
        var start = Start();
        var phone = QueueMerge.Resumed(start, FieldNotes, TimeSpan.FromSeconds(150), T0.AddMinutes(3));
        var watch = QueueMerge.Edit(start, [LowTide, FieldNotes], WaveSide.Watch, T0.AddMinutes(2));

        var merged = QueueMerge.Merge(phone, watch);

        Assert.Equal([LowTide, FieldNotes], Order(merged));
        Assert.Equal(TimeSpan.FromSeconds(150), ResumeOf(merged, FieldNotes));
    }

    [Fact]
    public void TheLaterResumePointWinsEitherWay()
    {
        var start = Start();
        var phone = QueueMerge.Resumed(start, LowTide, TimeSpan.FromSeconds(30), T0.AddMinutes(1));
        var watch = QueueMerge.Resumed(start, LowTide, TimeSpan.FromSeconds(90), T0.AddMinutes(2));

        Assert.Equal(TimeSpan.FromSeconds(90), ResumeOf(QueueMerge.Merge(phone, watch), LowTide));
        Assert.Equal(TimeSpan.FromSeconds(90), ResumeOf(QueueMerge.Merge(watch, phone), LowTide));
    }

    [Fact]
    public void AnItemTheLaterEditDroppedTakesItsResumePointWithIt()
    {
        var start = QueueMerge.Resumed(Start(), HarborLights, TimeSpan.FromSeconds(20), T0.AddMinutes(1));
        var watch = QueueMerge.Edit(start, [FieldNotes], WaveSide.Watch, T0.AddMinutes(2));

        var merged = QueueMerge.Merge(start, watch);

        Assert.Equal([FieldNotes], Order(merged));
    }

    [Fact]
    public void MergingIsTheSameEitherWay()
    {
        var start = Start();
        var a = QueueMerge.Resumed(QueueMerge.Edit(start, [LowTide, FieldNotes], WaveSide.Phone, T0.AddMinutes(1)), FieldNotes, TimeSpan.FromSeconds(9), T0.AddMinutes(5));
        var b = QueueMerge.Resumed(QueueMerge.Edit(start, [FieldNotes, HarborLights], WaveSide.Watch, T0.AddMinutes(2)), FieldNotes, TimeSpan.FromSeconds(4), T0.AddMinutes(3));

        Assert.True(QueueMerge.Same(QueueMerge.Merge(a, b), QueueMerge.Merge(b, a)));
    }

    [Fact]
    public void MergingAgainChangesNothing()
    {
        var a = Start();
        var b = QueueMerge.Edit(a, [LowTide], WaveSide.Watch, T0.AddMinutes(1));
        var merged = QueueMerge.Merge(a, b);

        Assert.True(QueueMerge.Same(merged, QueueMerge.Merge(merged, b)));
        Assert.True(QueueMerge.Same(merged, QueueMerge.Merge(merged, merged)));
    }

    [Fact]
    public void ThreeCopiesMergeTheSameInAnyOrder()
    {
        // Associative while every copy keeps every item: a resume point goes only with an item an edit drops (above).
        var start = Start();
        var a = QueueMerge.Edit(start, [LowTide, FieldNotes, HarborLights], WaveSide.Phone, T0.AddMinutes(1));
        var b = QueueMerge.Resumed(start, FieldNotes, TimeSpan.FromSeconds(70), T0.AddMinutes(4));
        var c = QueueMerge.Resumed(QueueMerge.Edit(a, [HarborLights, LowTide, FieldNotes], WaveSide.Watch, T0.AddMinutes(2)), LowTide, TimeSpan.FromSeconds(12), T0.AddMinutes(3));

        var left = QueueMerge.Merge(QueueMerge.Merge(a, b), c);
        var right = QueueMerge.Merge(a, QueueMerge.Merge(b, c));

        Assert.True(QueueMerge.Same(left, right));
        Assert.Equal([HarborLights, LowTide, FieldNotes], Order(left));
        Assert.Equal(TimeSpan.FromSeconds(70), ResumeOf(left, FieldNotes));
        Assert.Equal(TimeSpan.FromSeconds(12), ResumeOf(left, LowTide));
    }

    [Fact]
    public void TwoMediaAreTwoQueues()
    {
        Assert.Throws<ArgumentException>(() => QueueMerge.Merge(MusicQueue, PodcastQueue));
    }

    [Fact]
    public void NextIsTheItemAfter()
    {
        var queue = Start();

        Assert.Equal(LowTide, QueueMerge.Next(queue, FieldNotes));
        Assert.Null(QueueMerge.Next(queue, HarborLights));
        Assert.Equal(FieldNotes, QueueMerge.Next(queue, null));
        Assert.Equal(FieldNotes, QueueMerge.Next(queue, Bread));
        Assert.Null(QueueMerge.Next(QueueMerge.Empty(WaveMedium.Music), null));
    }

    [Fact]
    public void SameSeesEveryDifference()
    {
        var queue = Start();

        Assert.True(QueueMerge.Same(queue, queue with { Items = [.. queue.Items] }));
        Assert.False(QueueMerge.Same(queue, queue with { Revision = 2 }));
        Assert.False(QueueMerge.Same(queue, queue with { By = WaveSide.Watch }));
        Assert.False(QueueMerge.Same(queue, queue with { At = T0.AddSeconds(1) }));
        Assert.False(QueueMerge.Same(queue, QueueMerge.Resumed(queue, LowTide, TimeSpan.FromSeconds(1), T0.AddMinutes(1))));
        Assert.False(QueueMerge.Same(queue, queue with { Items = [.. queue.Items.Reverse()] }));
    }

    [Fact]
    public void AMergedQueueStillReads()
    {
        var merged = QueueMerge.Merge(MusicQueue, QueueMerge.Edit(MusicQueue, [HarborLights, FieldNotes], WaveSide.Phone, T0.AddMinutes(1)));

        Assert.True(WaveCodec.Decode(merged.Path, WaveCodec.Encode(merged)).Accepted);
    }
}
