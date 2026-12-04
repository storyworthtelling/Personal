using Watch.Domain.Wave;
using static Watch.Tests.Wave.WaveFixtures;

namespace Watch.Tests.Wave;

/// <summary>
/// Removing from the queue is undo-first (P14 C4; WD §9, O5), as Dash's file and delete are: the item leaves at once, the
/// Undo ring opens, and a tap inside the window puts it back where it was, once, as a later edit of the same queue; when the
/// ring empties the removal is final. Nothing is asked first.
/// </summary>
public class QueueUndoTests
{
    private static readonly TimeSpan Window = TimeSpan.FromSeconds(6);

    [Fact]
    public void ItOpensOpen()
    {
        var undo = Opened();

        Assert.Equal(QueueUndoState.Open, undo.State);
        Assert.True(undo.CanUndo);
        Assert.Equal(Window, undo.Window);
    }

    [Fact]
    public void ATapInTimePutsItBack()
    {
        var undo = Opened();

        var restored = undo.Undo(undo.Removal.Queue, TimeSpan.FromSeconds(2), WaveSide.Watch, T0.AddSeconds(2));

        Assert.Equal([FieldNotes, LowTide, HarborLights], restored!.Items.Select(item => item.Id));
        Assert.Equal(QueueUndoState.TakenBack, undo.State);
        Assert.False(undo.CanUndo);
    }

    [Fact]
    public void ItIsTakenBackOnce()
    {
        var undo = Opened();
        undo.Undo(undo.Removal.Queue, TimeSpan.FromSeconds(1), WaveSide.Watch, T0);

        Assert.Null(undo.Undo(undo.Removal.Queue, TimeSpan.FromSeconds(2), WaveSide.Watch, T0));
    }

    [Fact]
    public void ATapTooLateIsFinal()
    {
        var undo = Opened();

        Assert.Null(undo.Undo(undo.Removal.Queue, Window, WaveSide.Watch, T0.AddSeconds(6)));
        Assert.Equal(QueueUndoState.Final, undo.State);
    }

    [Fact]
    public void TheRingEmptyingIsFinal()
    {
        var undo = Opened();

        undo.Close();

        Assert.Equal(QueueUndoState.Final, undo.State);
        Assert.Null(undo.Undo(undo.Removal.Queue, TimeSpan.Zero, WaveSide.Watch, T0));
    }

    [Fact]
    public void ClosingAfterUndoKeepsItTakenBack()
    {
        var undo = Opened();
        undo.Undo(undo.Removal.Queue, TimeSpan.FromSeconds(1), WaveSide.Watch, T0);

        undo.Close();

        Assert.Equal(QueueUndoState.TakenBack, undo.State);
    }

    [Fact]
    public void AWindowMustBeSomething()
    {
        var removal = QueueEdits.Remove(MusicQueue, LowTide, WaveSide.Watch, T0)!;

        Assert.Throws<ArgumentOutOfRangeException>(() => new QueueUndo(removal, TimeSpan.Zero));
    }

    private static QueueUndo Opened() => new(QueueEdits.Remove(MusicQueue, LowTide, WaveSide.Watch, T0)!, Window);
}
