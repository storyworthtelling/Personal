using Constitution.Domain.Notices;

namespace Constitution.Domain.Groceries;

/// <summary>What a turned fold asks for: a removed staple back as it was, or the ticks a sent list cleared.</summary>
public sealed record StapleReversal(Staple? PutBack, IReadOnlyList<string> TickAgain);

/// <summary>
/// The staples' undo, in the shell's one dog-ear (D184): a removed staple, and the ticks cleared when the list went to Keep. The second is begun when the
/// person is back from Keep, since the window would otherwise close while they were away. Time is passed in.
/// </summary>
public sealed class StapleUndo
{
    public const string ActKey = "staples";

    private DateTimeOffset expires;

    public StapleReversal? Pending { get; private set; }

    public void Removed(NoticeBoard board, Staple staple, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(staple);
        Begin(board, new StapleReversal(staple, []), now);
    }

    public void Cleared(NoticeBoard board, IReadOnlyList<string> names, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(names);
        if (names.Count > 0)
        {
            Begin(board, new StapleReversal(null, names), now);
        }
    }

    /// <summary>The fold was turned and the board gave back this act key: what to put right, or null when the act was not ours.</summary>
    public StapleReversal? Reverse(string actKey)
    {
        if (actKey != ActKey)
        {
            return null;
        }

        var waiting = Pending;
        Pending = null;
        return waiting;
    }

    public bool Expire(DateTimeOffset now)
    {
        if (Pending is null || now < expires)
        {
            return false;
        }

        Pending = null;
        return true;
    }

    private void Begin(NoticeBoard board, StapleReversal reversal, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(board);
        Pending = reversal;
        expires = now + NoticeBoard.UndoWindow;
        board.BeginUndo(ActKey, now);
    }
}
