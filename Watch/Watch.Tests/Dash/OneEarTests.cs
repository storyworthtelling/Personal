using Watch.Domain.Dash;

namespace Watch.Tests.Dash;

/// <summary>
/// The wrist's ear for Post's answers (the fix round, finding 12): added for the first ask that waits and removed after
/// the last, each change only once the one before it has finished, so a removal that lands late never takes away the ear
/// a new ask is waiting on.
/// </summary>
public class OneEarTests
{
    private static readonly TimeSpan Wait = TimeSpan.FromSeconds(5);

    private sealed class Steps
    {
        public List<string> Done { get; } = [];
        public TaskCompletionSource? Removing { get; set; }

        public Task Add()
        {
            lock (Done)
            {
                Done.Add("add");
            }
            return Task.CompletedTask;
        }

        public Task Remove()
        {
            lock (Done)
            {
                Done.Add("remove");
            }
            return Removing?.Task ?? Task.CompletedTask;
        }
    }

    [Fact]
    public async Task TheEarIsAddedForTheFirstAskAndRemovedAfterTheLast()
    {
        var steps = new Steps();
        var ear = new OneEar(steps.Add, steps.Remove, Wait);

        await ear.Open();
        await ear.Open();
        ear.Close();
        await ear.Close();

        Assert.Equal(["add", "remove"], steps.Done);
    }

    [Fact]
    public async Task ALateRemovalNeverTakesTheNextEar()
    {
        // The race: the last ask's removal hasn't finished when the next ask opens the ear again.
        var steps = new Steps { Removing = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously) };
        var ear = new OneEar(steps.Add, steps.Remove, Wait);
        await ear.Open();
        var closing = ear.Close();

        var opening = ear.Open();
        Assert.False(opening.IsCompleted);
        Assert.Equal(["add", "remove"], steps.Done);

        steps.Removing.SetResult();
        await closing;
        await opening;

        Assert.Equal(["add", "remove", "add"], steps.Done);
    }

    [Fact]
    public async Task AStuckRemovalHoldsTheEarOnlyForItsWait()
    {
        var steps = new Steps { Removing = new TaskCompletionSource() };
        var ear = new OneEar(steps.Add, steps.Remove, TimeSpan.FromMilliseconds(50));
        await ear.Open();
        var closing = ear.Close();

        await ear.Open().WaitAsync(TimeSpan.FromSeconds(5));

        Assert.False(closing.IsCompleted);
        Assert.Equal(["add", "remove", "add"], steps.Done);
    }

    [Fact]
    public async Task AnAddThatFailsIsTheAsksToSay()
    {
        var ear = new OneEar(() => throw new InvalidOperationException("Play services refused."), () => Task.CompletedTask, Wait);

        await Assert.ThrowsAsync<InvalidOperationException>(() => ear.Open());
    }
}
