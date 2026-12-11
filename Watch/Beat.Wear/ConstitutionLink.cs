using Android.Content;
using Android.Gms.Wearable;
using Watch.Domain;
using Watch.Domain.Beat;
using Watch.Domain.Dash;

namespace Beat.Wear;

/// <summary>Today's answer from the phone, or what stood in the way.</summary>
internal sealed record TodayReply(BeatToday? Today, BeatTrouble? Trouble);

/// <summary>
/// Beat's end of the Data Layer (P14 D3; plan §2.5): it finds the phone that carries Constitution's plan by its capability
/// (<see cref="WatchIdentity.ConstitutionCapability"/>), near before through the cloud (<see cref="RelayNodes"/>), sends each
/// message encoded by the same codec Constitution reads, and hears Constitution's answers only while it waits for one.
/// Constitution answers on the path it was asked on, once, to the node that asked (P14 D2): today's ask by any
/// <see cref="BeatToday"/>, a session by the <see cref="SessionKept"/> that names it. The listener is in place before the
/// message goes, so an answer that comes back at once still finds it.
///
/// <para>Every step is bounded (<see cref="BeatWaits"/>) and none runs on the main thread. Nothing is kept here. It logs the
/// contract and the outcome only (<see cref="BeatLogLines"/>).</para>
/// </summary>
internal sealed class ConstitutionLink : Java.Lang.Object, MessageClient.IOnMessageReceivedListener
{
    private readonly object gate = new();
    private readonly List<Waiting> waiting = [];
    private OneEar? ear;

    private ConstitutionLink()
    {
    }

    public static ConstitutionLink Shared { get; } = new();

    /// <summary>Asks Constitution for today's session and waits for its answer. Never on the main thread.</summary>
    public Task<TodayReply> AskTodayAsync(Context context) => AskTodayAsync(context, BeatWaits.Today);

    /// <summary>The same, waiting at most <paramref name="wait"/> for the answer once the ask is sent (the dinner hour's check).</summary>
    public async Task<TodayReply> AskTodayAsync(Context context, TimeSpan wait)
    {
        var answer = await ExchangeAsync(context, new TodayAsk(), message => message is BeatToday, wait);
        return answer.Trouble is { } trouble ? new TodayReply(null, trouble) : new TodayReply((BeatToday)answer.Message!, null);
    }

    /// <summary>
    /// Asks Constitution for tonight's dinner hour on its own path (release E fix round), waiting at most <paramref name="wait"/> for
    /// the answer once the ask is sent: the answer, or null when the phone didn't answer, wasn't found, or answered unreadably (a
    /// phone on release D has no ear for this path, so its ask simply goes unanswered). Never on the main thread.
    /// </summary>
    public async Task<DinnerTonight?> AskDinnerAsync(Context context, TimeSpan wait)
    {
        var answer = await ExchangeAsync(context, new DinnerAsk(), message => message is DinnerTonight, wait);
        return answer.Message as DinnerTonight;
    }

    /// <summary>Hands a finished session to Constitution: its answer that it kept that session (A29), or null.</summary>
    public async Task<SessionKept?> HandBackAsync(Context context, BeatSession session)
    {
        var answer = await ExchangeAsync(context, session, message => message is SessionKept kept && kept.Id == session.Id, BeatWaits.Kept);
        return answer.Message as SessionKept;
    }

    /// <summary>
    /// Tells Constitution something that needs no answer (Beat's log, release D fix round, part 2), only when its phone is near
    /// over Bluetooth: never through the cloud, so the relay costs nothing away from the phone. Null when sent, else why not.
    /// Bounded like every send; never on the main thread.
    /// </summary>
    public static async Task<BeatTrouble?> TellNearAsync(Context context, string path, byte[] bytes)
    {
        try
        {
            var capabilities = WearableClass.GetCapabilityClient(context);
            var capability = await BoundedAsync(capabilities.GetCapabilityAsync(WatchIdentity.ConstitutionCapability, CapabilityClient.FilterReachable), BeatWaits.Find);
            if (capability?.Nodes?.FirstOrDefault(node => node.IsNearby)?.Id is not { } node)
            {
                return BeatTrouble.NoPhone;
            }
            await BoundedAsync(WearableClass.GetMessageClient(context).SendMessageAsync(node, path, bytes), BeatWaits.Deliver);
            BeatLog.Info(BeatLogLines.Sent(path));
            return null;
        }
        catch (Exception failure)
        {
            // Play services refused, the phone went out of reach, or the send outlived its wait: the batch is not sent.
            BeatLog.Warn(BeatLogLines.NotSent(path, failure));
            return BeatTrouble.NoPhone;
        }
    }

    /// <summary>An answer from the phone, on Play services' listener thread: matched to the ask that waits for it.</summary>
    public void OnMessageReceived(IMessageEvent messageEvent)
    {
        var path = messageEvent.Path;
        if (path is null || !WatchIdentity.BeatPaths.Contains(path, StringComparer.Ordinal))
        {
            return;
        }

        var read = BeatCodec.Decode(path, messageEvent.GetData());
        if (read.Message is not { } message)
        {
            BeatLog.Warn(BeatLogLines.Receipt(path, read, BeatEnd.Beat));
            // Today's ask and the dinner's are told the answer would not read; a session's answer that would not read names no
            // session, so the session waits out its ask and stays held.
            if (path is WatchIdentity.BeatTodayPath or WatchIdentity.BeatDinnerPath)
            {
                Settle(waiter => waiter.Path == path, null);
            }
            return;
        }

        BeatLog.Info(BeatLogLines.Receipt(path, read, BeatEnd.Beat));
        Settle(waiter => waiter.Matches(message), message);
    }

    private async Task<(BeatMessage? Message, BeatTrouble? Trouble)> ExchangeAsync(Context context, BeatMessage ask, Func<BeatMessage, bool> matches, TimeSpan wait)
    {
        var waiter = new Waiting(ask.Path, matches, new TaskCompletionSource<BeatMessage?>(TaskCreationOptions.RunContinuationsAsynchronously));
        var registering = Listen(context, waiter);
        try
        {
            await HeardAsync(registering);
            var trouble = await DeliverAsync(context, ask);
            if (trouble is not null)
            {
                return (null, trouble);
            }

            try
            {
                var answer = await waiter.Answer.Task.WaitAsync(wait);
                return answer is null ? (null, BeatTrouble.Unreadable) : (answer, null);
            }
            catch (TimeoutException)
            {
                BeatLog.Warn(BeatLogLines.Outcome(ask.Path, BeatOutcome.NoAnswer));
                return (null, BeatTrouble.NoAnswer);
            }
        }
        finally
        {
            Unlisten(context, waiter);
        }
    }

    private static async Task<BeatTrouble?> DeliverAsync(Context context, BeatMessage message)
    {
        string? node;
        try
        {
            node = await FindAsync(context);
        }
        catch (Exception failure)
        {
            // Play services refused, or did not answer within its wait: the phone cannot be reached from here.
            BeatLog.Warn(BeatLogLines.NotSent(message.Path, failure));
            return BeatTrouble.NoPhone;
        }

        if (node is null)
        {
            BeatLog.Warn(BeatLogLines.Outcome(message.Path, BeatOutcome.NoPhone));
            return BeatTrouble.NoPhone;
        }

        try
        {
            await BoundedAsync(WearableClass.GetMessageClient(context).SendMessageAsync(node, message.Path, BeatCodec.Encode(message)), BeatWaits.Deliver);
            BeatLog.Info(BeatLogLines.Sent(message.Path));
            return null;
        }
        catch (Exception failure)
        {
            // The phone went out of reach between finding it and sending, or the send outlived its wait.
            BeatLog.Warn(BeatLogLines.NotSent(message.Path, failure));
            return BeatTrouble.NoPhone;
        }
    }

    private static async Task<string?> FindAsync(Context context)
    {
        var capabilities = WearableClass.GetCapabilityClient(context);
        var capability = await BoundedAsync(capabilities.GetCapabilityAsync(WatchIdentity.ConstitutionCapability, CapabilityClient.FilterReachable), BeatWaits.Find);
        var nodes = capability?.Nodes?.Select(node => new RelayNode(node.Id, node.IsNearby)) ?? [];
        return RelayNodes.Choose(nodes);
    }

    // The wrist listens only while it waits for an answer: the first ask to wait adds the listener, the last to finish removes
    // it, each change after the one before (OneEar, as Dash learned in its fix round).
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
                () => BoundedAsync(client.RemoveListenerAsync(this), BeatWaits.Find),
                BeatWaits.Find);
        }
    }

    // An answer may come back at once, so the ask waits, bounded, for the listener to be in place before it is sent. A
    // registration that will not finish is logged by its shape and the ask goes anyway: Play services may yet hear it.
    private static async Task HeardAsync(Task registering)
    {
        try
        {
            await BoundedAsync(registering, BeatWaits.Find);
        }
        catch (Exception failure)
        {
            BeatLog.Quiet("BEAT the wrist’s ear wasn’t in place in time; the ask goes anyway", failure);
        }
    }

    private void Settle(Func<Waiting, bool> isFor, BeatMessage? answer)
    {
        lock (gate)
        {
            foreach (var waiter in waiting.Where(isFor))
            {
                waiter.Answer.TrySetResult(answer);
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

    // A call the wrist stopped waiting for: a failure that comes later is logged by its type, never thrown into nothing.
    private static void Observe(Task abandoned) =>
        abandoned.ContinueWith(
            static task => BeatLog.Quiet("BEAT a call the wrist stopped waiting for failed later", task.Exception!.GetBaseException()),
            CancellationToken.None,
            TaskContinuationOptions.OnlyOnFaulted | TaskContinuationOptions.ExecuteSynchronously,
            TaskScheduler.Default);

    private sealed record Waiting(string Path, Func<BeatMessage, bool> Matches, TaskCompletionSource<BeatMessage?> Answer);
}
