namespace Watch.Domain.Wave;

/// <summary>Where a removal's undo stands.</summary>
public enum QueueUndoState
{
    /// <summary>The ring is running: a tap puts the item back.</summary>
    Open,

    /// <summary>Put back, once.</summary>
    TakenBack,

    /// <summary>The ring emptied, or the tap came too late: the removal stands.</summary>
    Final,
}

/// <summary>
/// A removal from the queue, undo-first (P14 C4; WD §9, O5), as Dash's file and delete are: the item has left already, and a tap
/// inside <see cref="Window"/> puts it back where it was, once, as a later edit (<see cref="QueueEdits.Restore"/>). The elapsed
/// time is the ring's, handed in, so the rule is the ring's own. Shared by the ring's tap and its timer, so locked.
/// </summary>
public sealed class QueueUndo
{
    private readonly object gate = new();
    private QueueUndoState state = QueueUndoState.Open;

    /// <exception cref="ArgumentOutOfRangeException">The window is no time at all.</exception>
    public QueueUndo(QueueRemoval removal, TimeSpan window)
    {
        if (window <= TimeSpan.Zero)
        {
            throw new ArgumentOutOfRangeException(nameof(window), window, "An undo needs a window to be tapped in.");
        }
        Removal = removal;
        Window = window;
    }

    public QueueRemoval Removal { get; }

    public TimeSpan Window { get; }

    public QueueUndoState State
    {
        get
        {
            lock (gate)
            {
                return state;
            }
        }
    }

    public bool CanUndo => State == QueueUndoState.Open;

    /// <summary>The queue with the item back, or null when it is too late or already back.</summary>
    public WaveQueue? Undo(WaveQueue held, TimeSpan elapsed, WaveSide by, DateTimeOffset at)
    {
        lock (gate)
        {
            if (state != QueueUndoState.Open)
            {
                return null;
            }
            if (elapsed >= Window)
            {
                state = QueueUndoState.Final;
                return null;
            }
            state = QueueUndoState.TakenBack;
        }
        return QueueEdits.Restore(held, Removal, by, at);
    }

    /// <summary>The ring emptied: final, unless it was taken back.</summary>
    public void Close()
    {
        lock (gate)
        {
            if (state == QueueUndoState.Open)
            {
                state = QueueUndoState.Final;
            }
        }
    }

    public override string ToString() => $"QueueUndo {{ {State} }}";
}
