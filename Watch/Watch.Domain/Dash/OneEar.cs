namespace Watch.Domain.Dash;

/// <summary>
/// The wrist's ear for Post's answers (the fix round, finding 12): added when the first ask that waits opens it, removed
/// when the last closes it, and each change made only once the one before has finished, failed or outlived its wait, so
/// a removal that lands late never takes away the ear a new ask is waiting on. Opens and closes come from many threads,
/// so the count and the chain are locked; the steps themselves run outside the lock.
/// </summary>
public sealed class OneEar
{
    private readonly object gate = new();
    private readonly Func<Task> add;
    private readonly Func<Task> remove;
    private readonly TimeSpan wait;
    private Task changing = Task.CompletedTask;
    private Task added = Task.CompletedTask;
    private int open;

    /// <param name="add">Puts the ear in place.</param>
    /// <param name="remove">Takes it away.</param>
    /// <param name="wait">How long a change waits for the one before it, at most.</param>
    public OneEar(Func<Task> add, Func<Task> remove, TimeSpan wait)
    {
        this.add = add;
        this.remove = remove;
        this.wait = wait;
    }

    /// <summary>The ear in place for one more ask: the add, when this ask is the first, else the add already made.</summary>
    public Task Open()
    {
        lock (gate)
        {
            if (open++ == 0)
            {
                added = changing = After(changing, add, wait);
            }
            return added;
        }
    }

    /// <summary>One ask fewer: the removal, when it was the last, else nothing to wait for.</summary>
    public Task Close()
    {
        lock (gate)
        {
            if (open == 0 || --open > 0)
            {
                return Task.CompletedTask;
            }
            return changing = After(changing, remove, wait);
        }
    }

    // A change made once the one before has settled, or has outlived the wait. The one before isn't thrown here: it was
    // its own caller's to say.
    private static async Task After(Task before, Func<Task> step, TimeSpan wait)
    {
        await Task.WhenAny(before, Task.Delay(wait)).ConfigureAwait(false);
        await step().ConfigureAwait(false);
    }
}
