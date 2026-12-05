using Android.Content;
using Android.Gms.Wearable;
using Watch.Domain;
using Watch.Domain.Dash;
using Watch.Domain.Wave;
using Watch.Domain.Wave.Sources;

namespace Wave.Wear;

/// <summary>What came back from Score: its answer, or what stood in the way.</summary>
internal sealed record WaveReply(WaveMessage? Answer, WaveTrouble? Trouble);

/// <summary>Score's answer on the sources path, or what stood in the way.</summary>
internal sealed record SourceReply(SourceMessage? Answer, WaveTrouble? Trouble);

/// <summary>The phone carrying Score, as Play services sees it: the node to ask (null: none in reach) and whether it is near over Bluetooth.</summary>
internal sealed record WaveReach(string? Node, bool Near)
{
    public bool Reachable => Node is not null;
}

/// <summary>
/// Wave's end of the Data Layer (P14 C3), in the shape of Dash's <c>PostLink</c>: it finds the phone that carries Score by
/// its capability (<see cref="WatchIdentity.ScoreCapability"/>), near before through the cloud, sends each message encoded by
/// the codec Score reads, and hears Score's answers only while it waits for one, matched by <see cref="WaveExchange"/> (and,
/// on the sources path, by the item asked about). Every step is bounded (<see cref="WaveWaits"/>) and none runs on the main
/// thread. Nothing is kept here: an answer nobody waits for is dropped. It logs the contract and the outcome only
/// (<see cref="WaveLogLines"/>), never a title, an id or a source.
/// </summary>
internal sealed class ScoreLink : Java.Lang.Object, MessageClient.IOnMessageReceivedListener
{
    private readonly object gate = new();
    private readonly List<Waiting> waiting = [];
    private OneEar? ear;

    private ScoreLink()
    {
    }

    public static ScoreLink Shared { get; } = new();

    /// <summary>Whether a phone carrying Score is in reach, and near. Never on the main thread.</summary>
    public async Task<WaveReach> ReachAsync(Context context)
    {
        try
        {
            var capabilities = WearableClass.GetCapabilityClient(context);
            var capability = await BoundedAsync(capabilities.GetCapabilityAsync(WatchIdentity.ScoreCapability, CapabilityClient.FilterReachable), WaveWaits.Find);
            var nodes = capability?.Nodes?.Select(node => new RelayNode(node.Id, node.IsNearby)).ToList() ?? [];
            var chosen = RelayNodes.Choose(nodes);
            return new WaveReach(chosen, nodes.Any(node => node.Id == chosen && node.Nearby));
        }
        catch (Exception failure) when (failure is Java.Lang.Exception or TimeoutException)
        {
            WaveLog.Quiet("WAVE Play services couldn’t say whether the phone is in reach", failure);
            return new WaveReach(null, false);
        }
    }

    /// <summary>Asks Score and waits for its answer, every step bounded.</summary>
    public async Task<WaveReply> AskAsync(Context context, WaveMessage ask)
    {
        var ticket = WaveExchange.Awaits(ask) ?? throw new ArgumentException("Nothing answers this message; it is told, not asked.", nameof(ask));
        var answer = await WaitedAsync(context, ticket, ask.Path, WaveCodec.Encode(ask), WaveExchange.WaitFor(ask), WaveLogLines.Routine(ask));
        return answer.Trouble is { } trouble ? new WaveReply(null, trouble) : new WaveReply(answer.Wave, answer.Wave is null ? WaveTrouble.Unreadable : null);
    }

    /// <summary>Asks Score where one item is fetched from, and waits for its answer.</summary>
    public async Task<SourceReply> AskSourceAsync(Context context, SourceAsk ask)
    {
        var ticket = new WaveTicket(WatchIdentity.WaveSourcePath, ask.Id);
        var answer = await WaitedAsync(context, ticket, WatchIdentity.WaveSourcePath, SourceCodec.Encode(ask), WaveWaits.Answer);
        return answer.Trouble is { } trouble ? new SourceReply(null, trouble) : new SourceReply(answer.Source, answer.Source is null ? WaveTrouble.Unreadable : null);
    }

    /// <summary>Tells Score something nothing answers (the watch's own position report), bounded; what stood in the way, if anything.</summary>
    public Task<WaveTrouble?> TellAsync(Context context, WaveMessage message) =>
        DeliverAsync(context, message.Path, WaveCodec.Encode(message), WaveLogLines.Routine(message));

    /// <summary>Tells Score something already encoded on a path of its own (the log relay, P14 C4), bounded like every send.</summary>
    public Task<WaveTrouble?> TellAsync(Context context, string path, byte[] bytes) => DeliverAsync(context, path, bytes);

    /// <summary>An answer from Score, on Play services' listener thread: matched to the ask that waits for it.</summary>
    public void OnMessageReceived(IMessageEvent messageEvent)
    {
        var path = messageEvent.Path;
        if (string.Equals(path, WatchIdentity.WaveSourcePath, StringComparison.Ordinal))
        {
            var source = SourceCodec.Decode(path, messageEvent.GetData());
            if (source.Message is not { } sourced)
            {
                WaveLog.Warn(WaveLogLines.Receipt(path, source, WaveEnd.Wave));
                SettleOn(path, new Heard(null, null, WaveTrouble.Unreadable));
                return;
            }
            WaveLog.Info(WaveLogLines.Receipt(path, source, WaveEnd.Wave));
            Settle(new WaveTicket(path, IdOf(sourced)), new Heard(null, sourced, null));
            return;
        }

        if (path is null || !WatchIdentity.WavePaths.Contains(path, StringComparer.Ordinal))
        {
            return;
        }
        var read = WaveCodec.Decode(path, messageEvent.GetData());
        if (read.Message is not { } message)
        {
            WaveLog.Warn(WaveLogLines.Receipt(path, read, WaveEnd.Wave));
            SettleOn(path, new Heard(null, null, WaveTrouble.Unreadable));
            return;
        }
        // An answer to the screens' routine asks says so in logcat only (fix round, finding 8).
        WaveLog.Info(WaveLogLines.Receipt(path, read, WaveEnd.Wave), !WaveLogLines.RoutineAnswer(message));
        if (WaveExchange.Answers(message) is { } ticket)
        {
            Settle(ticket, new Heard(message, null, null));
        }
    }

    private static string IdOf(SourceMessage source) => source switch
    {
        TrackSource track => track.Id,
        EpisodeSource episode => episode.Id,
        NoSource none => none.Id,
        SourceAsk ask => ask.Id,
        _ => string.Empty,
    };

    private async Task<Heard> WaitedAsync(Context context, WaveTicket ticket, string path, byte[] bytes, TimeSpan wait, bool routine = false)
    {
        var waiter = new Waiting(ticket, new TaskCompletionSource<Heard>(TaskCreationOptions.RunContinuationsAsynchronously));
        var registering = Listen(context, waiter);
        try
        {
            await HeardAsync(registering);
            if (await DeliverAsync(context, path, bytes, routine) is { } trouble)
            {
                return new Heard(null, null, trouble);
            }
            try
            {
                return await waiter.Answer.Task.WaitAsync(wait);
            }
            catch (TimeoutException)
            {
                WaveLog.Warn(WaveLogLines.Outcome(path, WaveOutcome.NoAnswer));
                return new Heard(null, null, WaveTrouble.NoAnswer);
            }
        }
        finally
        {
            Unlisten(context, waiter);
        }
    }

    private async Task<WaveTrouble?> DeliverAsync(Context context, string path, byte[] bytes, bool routine = false)
    {
        // A line about the relay's own send goes to logcat only, never back into the ring it carried (fix round, finding 1).
        var held = WaveLogLines.HeldForScore(path);
        var reach = await ReachAsync(context);
        if (reach.Node is not { } node)
        {
            WaveLog.Warn(WaveLogLines.Outcome(path, WaveOutcome.NoPhone), held);
            return WaveTrouble.NoPhone;
        }
        try
        {
            await BoundedAsync(WearableClass.GetMessageClient(context).SendMessageAsync(node, path, bytes), WaveWaits.Deliver);
            WaveLog.Info(WaveLogLines.Sent(path), held && !routine);
            return null;
        }
        catch (Exception failure) when (failure is Java.Lang.Exception or TimeoutException)
        {
            // The phone went out of reach between finding it and sending, or the send outlived its wait.
            WaveLog.Warn(WaveLogLines.NotSent(path, failure), held);
            return WaveTrouble.NoPhone;
        }
    }

    // The wrist listens only while it waits for an answer, as Dash's link does (OneEar).
    private Task Listen(Context context, Waiting waiter)
    {
        lock (gate)
        {
            waiting.Add(waiter);
        }
        return Ear(context).Open();
    }

    private void Unlisten(Context context, Waiting waiter)
    {
        lock (gate)
        {
            waiting.Remove(waiter);
        }
        Observe(Ear(context).Close());
    }

    private OneEar Ear(Context context)
    {
        lock (gate)
        {
            var client = WearableClass.GetMessageClient(context.ApplicationContext ?? context);
            return ear ??= new OneEar(
                () => client.AddListenerAsync(this),
                () => BoundedAsync(client.RemoveListenerAsync(this), WaveWaits.Find),
                WaveWaits.Find);
        }
    }

    private static async Task HeardAsync(Task registering)
    {
        try
        {
            await BoundedAsync(registering, WaveWaits.Find);
        }
        catch (Exception failure) when (failure is Java.Lang.Exception or TimeoutException)
        {
            WaveLog.Quiet("WAVE the wrist’s ear wasn’t in place in time; the ask goes anyway", failure);
        }
    }

    private void Settle(WaveTicket ticket, Heard heard)
    {
        lock (gate)
        {
            foreach (var waiter in waiting.Where(waiter => waiter.Ticket == ticket))
            {
                waiter.Answer.TrySetResult(heard);
            }
        }
    }

    // An answer that would not read is the answer to every ask waiting on its path.
    private void SettleOn(string path, Heard heard)
    {
        lock (gate)
        {
            foreach (var waiter in waiting.Where(waiter => string.Equals(waiter.Ticket.Path, path, StringComparison.Ordinal)))
            {
                waiter.Answer.TrySetResult(heard);
            }
        }
    }

    private static async Task BoundedAsync(Task call, TimeSpan wait)
    {
        try
        {
            await call.WaitAsync(wait);
        }
        catch (TimeoutException)
        {
            Observe(call);
            throw;
        }
    }

    private static async Task<T> BoundedAsync<T>(Task<T> call, TimeSpan wait)
    {
        try
        {
            return await call.WaitAsync(wait);
        }
        catch (TimeoutException)
        {
            Observe(call);
            throw;
        }
    }

    // A call the wrist stopped waiting for: a failure that comes later is logged by its shape, never thrown into nothing.
    private static void Observe(Task abandoned) =>
        abandoned.ContinueWith(
            static task => WaveLog.Quiet("WAVE a call the wrist stopped waiting for failed later", task.Exception!.GetBaseException()),
            CancellationToken.None,
            TaskContinuationOptions.OnlyOnFaulted | TaskContinuationOptions.ExecuteSynchronously,
            TaskScheduler.Default);

    private sealed record Heard(WaveMessage? Wave, SourceMessage? Source, WaveTrouble? Trouble);

    private sealed record Waiting(WaveTicket Ticket, TaskCompletionSource<Heard> Answer);
}
