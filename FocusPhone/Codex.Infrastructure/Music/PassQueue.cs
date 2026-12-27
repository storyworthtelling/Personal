namespace Codex.Infrastructure.Music;

/// <summary>
/// Runs a backup pass off the caller's thread, never two at once: a request made while one runs asks for one more after it,
/// and requests within <paramref name="settle"/> of each other make one.
/// </summary>
/// <param name="pass">One pass. It handles its own failures.</param>
public sealed class PassQueue(Func<Task> pass, TimeSpan settle)
{
    private readonly object gate = new();
    private Task running = Task.CompletedTask;
    private bool wanted;

    /// <returns>Done once the pass asked for is.</returns>
    public Task Request()
    {
        lock (gate)
        {
            wanted = true;
            if (running.IsCompleted)
            {
                running = Task.Run(PassesAsync);
            }

            return running;
        }
    }

    private async Task PassesAsync()
    {
        while (true)
        {
            await Task.Delay(settle);
            lock (gate)
            {
                wanted = false;
            }

            await pass();
            lock (gate)
            {
                if (!wanted)
                {
                    // Nothing more was asked for; a request from here on starts anew.
                    running = Task.CompletedTask;
                    return;
                }
            }
        }
    }
}
