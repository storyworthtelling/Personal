using Watch.Domain.Wave;
using static Watch.Tests.Wave.WaveFixtures;

namespace Watch.Tests.Wave;

/// <summary>
/// Editing the one queue from the wrist (P14 C4, W-6.1.4, A18): play next, add to the end, play a list, and remove, each one
/// edit of the queue both devices hold (<see cref="QueueMerge.Edit"/>, a revision past the one held), so it travels on
/// <c>wave/queue</c> as any edit does, and every item kept keeps its resume point. A removal can be put back where it was.
/// </summary>
public class QueueEditsTests
{
    private const string NewTrack = "t4444444444444444";
    private static readonly DateTimeOffset At = T0.AddMinutes(5);

    [Fact]
    public void PlayNextGoesAfterWhatPlays()
    {
        var change = QueueEdits.PlayNext(MusicQueue, NewTrack, FieldNotes, WaveSide.Watch, At);

        Assert.Equal(QueueRefusal.None, change.Refusal);
        Assert.Equal([FieldNotes, NewTrack, LowTide, HarborLights], Ids(change.Queue));
        Assert.Equal(MusicQueue.Revision + 1, change.Queue.Revision);
        Assert.Equal(WaveSide.Watch, change.Queue.By);
        Assert.Equal(At, change.Queue.At);
        Assert.Equal(TimeSpan.FromSeconds(90), change.Queue.Items[0].Resume);
    }

    [Fact]
    public void PlayNextMovesOneAlreadyQueued()
    {
        var change = QueueEdits.PlayNext(MusicQueue, HarborLights, FieldNotes, WaveSide.Watch, At);

        Assert.Equal([FieldNotes, HarborLights, LowTide], Ids(change.Queue));
    }

    [Fact]
    public void PlayNextWithNothingPlayingGoesFirst()
    {
        var change = QueueEdits.PlayNext(MusicQueue, NewTrack, null, WaveSide.Watch, At);

        Assert.Equal([NewTrack, FieldNotes, LowTide, HarborLights], Ids(change.Queue));
    }

    [Fact]
    public void AddToEndAppends()
    {
        var change = QueueEdits.AddToEnd(MusicQueue, NewTrack, WaveSide.Watch, At);

        Assert.Equal([FieldNotes, LowTide, HarborLights, NewTrack], Ids(change.Queue));
    }

    [Fact]
    public void AddToEndMovesOneAlreadyQueued()
    {
        var change = QueueEdits.AddToEnd(MusicQueue, FieldNotes, WaveSide.Watch, At);

        Assert.Equal([LowTide, HarborLights, FieldNotes], Ids(change.Queue));
        Assert.Equal(TimeSpan.FromSeconds(90), change.Queue.Items[2].Resume);
    }

    [Fact]
    public void AnotherKindIsRefused()
    {
        var change = QueueEdits.AddToEnd(MusicQueue, Episode42, WaveSide.Watch, At);

        Assert.Equal(QueueRefusal.WrongKind, change.Refusal);
        Assert.Same(MusicQueue, change.Queue);
    }

    [Fact]
    public void AFullQueueRefusesANewItem()
    {
        var full = Full();

        Assert.Equal(QueueRefusal.Full, QueueEdits.AddToEnd(full, NewTrack, WaveSide.Watch, At).Refusal);
        Assert.Equal(QueueRefusal.Full, QueueEdits.PlayNext(full, NewTrack, null, WaveSide.Watch, At).Refusal);
        Assert.Equal(QueueRefusal.None, QueueEdits.AddToEnd(full, full.Items[0].Id, WaveSide.Watch, At).Refusal);
    }

    [Fact]
    public void PlayNowPutsItFirst()
    {
        var change = QueueEdits.PlayNow(PodcastQueue, Bread, WaveSide.Watch, At);

        Assert.Equal([Bread, Episode42], Ids(change.Queue));
        Assert.Equal(TimeSpan.FromMinutes(14), change.Queue.Items[1].Resume);
    }

    [Fact]
    public void PlayListIsTheWholeList()
    {
        var change = QueueEdits.PlayList(MusicQueue, [HarborLights, FieldNotes, NewTrack], FieldNotes, WaveSide.Watch, At);

        Assert.Equal([HarborLights, FieldNotes, NewTrack], Ids(change.Queue));
        Assert.Equal(TimeSpan.FromSeconds(90), change.Queue.Items[1].Resume);
    }

    [Fact]
    public void ALongListStartsAtTheTapped()
    {
        var list = Enumerable.Range(0, 600).Select(index => $"t{index:x16}").ToList();

        var change = QueueEdits.PlayList(QueueMerge.Empty(WaveMedium.Music), list, list[550], WaveSide.Watch, At);

        Assert.Equal(list.Skip(550), Ids(change.Queue));
    }

    [Fact]
    public void RemoveTakesItOut()
    {
        var removal = QueueEdits.Remove(MusicQueue, LowTide, WaveSide.Watch, At)!;

        Assert.Equal([FieldNotes, HarborLights], Ids(removal.Queue));
        Assert.Equal(MusicQueue.Items[1], removal.Entry);
        Assert.Equal(1, removal.Index);
        Assert.Equal(MusicQueue.Revision + 1, removal.Queue.Revision);
    }

    [Fact]
    public void RemovingOneNotQueuedIsNothing()
    {
        Assert.Null(QueueEdits.Remove(MusicQueue, NewTrack, WaveSide.Watch, At));
    }

    [Fact]
    public void RestorePutsItBackWithItsPlace()
    {
        var removal = QueueEdits.Remove(PodcastQueue, Episode42, WaveSide.Watch, At)!;

        var restored = QueueEdits.Restore(removal.Queue, removal, WaveSide.Watch, At.AddSeconds(3));

        Assert.Equal([Episode42, Bread], Ids(restored));
        Assert.Equal(PodcastQueue.Items[0], restored.Items[0]);
        Assert.Equal(removal.Queue.Revision + 1, restored.Revision);
    }

    [Fact]
    public void RestoreAfterTheQueueShrankAppends()
    {
        var removal = QueueEdits.Remove(MusicQueue, HarborLights, WaveSide.Watch, At)!;
        var shrunk = QueueMerge.Edit(removal.Queue, [FieldNotes], WaveSide.Phone, At.AddSeconds(1));

        var restored = QueueEdits.Restore(shrunk, removal, WaveSide.Watch, At.AddSeconds(2));

        Assert.Equal([FieldNotes, HarborLights], Ids(restored));
    }

    [Fact]
    public void RestoringOneBackAlreadyChangesNothing()
    {
        var removal = QueueEdits.Remove(MusicQueue, LowTide, WaveSide.Watch, At)!;

        Assert.Same(MusicQueue, QueueEdits.Restore(MusicQueue, removal, WaveSide.Watch, At));
    }

    [Fact]
    public void TheWristsEditWinsOnThePhone()
    {
        // The edit travels as any queue does, and the phone's merge keeps it: one revision past the one both held.
        var change = QueueEdits.AddToEnd(PodcastQueue, "p2222222222222222", WaveSide.Watch, At);

        Assert.Same(change.Queue, QueueMerge.IsLater(change.Queue, PodcastQueue) ? change.Queue : PodcastQueue);
        Assert.Equal(Ids(change.Queue), Ids(QueueMerge.Merge(PodcastQueue, change.Queue)));
    }

    private static List<string> Ids(WaveQueue queue) => queue.Items.Select(item => item.Id).ToList();

    private static WaveQueue Full() =>
        QueueMerge.Edit(QueueMerge.Empty(WaveMedium.Music), Enumerable.Range(0, WaveLimits.QueueItems).Select(index => $"t{index:x16}").ToList(), WaveSide.Phone, T0);
}
