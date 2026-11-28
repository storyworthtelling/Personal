using Android.Content;
using Android.Gms.Wearable;
using Watch.Domain;
using Watch.Domain.Dash;
using Watch.Domain.Keys;
using Watch.Domain.Wave;

namespace Wave.Wear;

/// <summary>What the phone's handover came to: its answer, and whether a phone carrying Score was found to ask.</summary>
internal sealed record PhoneAnswer(KeyMessage? Answer, bool PhoneFound);

/// <summary>
/// The phone's handover (B3; P14 C1), on the watch: it finds the phone carrying Score by its capability
/// (<see cref="WatchIdentity.ScoreCapability"/>), near before through the cloud (<see cref="RelayNodes"/>), asks on
/// <see cref="WatchIdentity.GoogleKeysPath"/> with the same codec Score reads, and hears Score's answer only while it waits
/// for it, the listener in place before the ask goes. One ask at a time: the token source asks one at a time, and so does
/// the check. Every step is bounded (<see cref="WaveWaits"/>) and none runs on the main thread. The token that comes back
/// is held by the caller in memory only; it logs the contract and the outcome only (<see cref="KeyLogLines"/>).
/// </summary>
internal sealed class ScoreKeys(Context context) : Java.Lang.Object, MessageClient.IOnMessageReceivedListener, IPhoneKeys
{
    private readonly Lock gate = new();
    private TaskCompletionSource<KeyMessage?>? waiting;

    public async Task<KeyMessage?> AskAsync(TokenAsk ask, CancellationToken cancel) => (await AskWithReachAsync(ask, cancel)).Answer;

    /// <summary>Asks the phone and waits for its answer, every step bounded, saying whether a phone was found at all.</summary>
    public async Task<PhoneAnswer> AskWithReachAsync(TokenAsk ask, CancellationToken cancel)
    {
        var answer = new TaskCompletionSource<KeyMessage?>(TaskCreationOptions.RunContinuationsAsynchronously);
        lock (gate)
        {
            waiting = answer;
        }

        var client = WearableClass.GetMessageClient(context);
        try
        {
            await Listen(client);
            var node = await FindAsync();
            if (node is null)
            {
                WaveLog.Warn(KeyLogLines.Outcome(WatchIdentity.GoogleKeysPath, KeyOutcome.Failed));
                return new PhoneAnswer(null, false);
            }

            await BoundedAsync(client.SendMessageAsync(node, WatchIdentity.GoogleKeysPath, KeyCodec.Encode(ask)), WaveWaits.Deliver);
            WaveLog.Info(KeyLogLines.Sent(WatchIdentity.GoogleKeysPath));
            try
            {
                return new PhoneAnswer(await answer.Task.WaitAsync(WaveWaits.KeysAnswer, cancel), true);
            }
            catch (TimeoutException)
            {
                WaveLog.Warn("KEYS the phone didn’t answer the ask for a token in time");
                return new PhoneAnswer(null, true);
            }
        }
        catch (Exception failure) when (failure is Java.Lang.Exception or TimeoutException)
        {
            // Play services refused, or did not answer within its wait: the phone can't be reached from here.
            WaveLog.Warn(KeyLogLines.NotSent(WatchIdentity.GoogleKeysPath, failure));
            return new PhoneAnswer(null, false);
        }
        finally
        {
            lock (gate)
            {
                waiting = null;
            }
            Unlisten(client);
        }
    }

    /// <summary>Score's answer, on Play services' listener thread: handed to the ask that waits for it.</summary>
    public void OnMessageReceived(IMessageEvent messageEvent)
    {
        if (!string.Equals(messageEvent.Path, WatchIdentity.GoogleKeysPath, StringComparison.Ordinal))
        {
            return;
        }

        var read = KeyCodec.Decode(WatchIdentity.GoogleKeysPath, messageEvent.GetData());
        WaveLog.Info(KeyLogLines.Receipt(WatchIdentity.GoogleKeysPath, read, KeyEnd.Watch));
        if (read.Message is TokenHandoff or TokenNone)
        {
            lock (gate)
            {
                waiting?.TrySetResult(read.Message);
            }
        }
    }

    private async Task<string?> FindAsync()
    {
        var capabilities = WearableClass.GetCapabilityClient(context);
        var capability = await BoundedAsync(capabilities.GetCapabilityAsync(WatchIdentity.ScoreCapability, CapabilityClient.FilterReachable), WaveWaits.Find);
        var nodes = capability?.Nodes?.Select(node => new RelayNode(node.Id, node.IsNearby)) ?? [];
        return RelayNodes.Choose(nodes);
    }

    // The listener goes in before the ask, so an answer that comes back at once still finds it; one that will not register
    // in time is logged by its shape and the ask goes anyway.
    private async Task Listen(MessageClient client)
    {
        try
        {
            await BoundedAsync(client.AddListenerAsync(this), WaveWaits.Find);
        }
        catch (Exception failure) when (failure is Java.Lang.Exception or TimeoutException)
        {
            WaveLog.Quiet("KEYS the wrist’s ear wasn’t in place in time; the ask goes anyway", failure);
        }
    }

    private void Unlisten(MessageClient client) => Observe(BoundedAsync(client.RemoveListenerAsync(this), WaveWaits.Find));

    // A Data Layer call waited for at most its own wait: one that never answers holds nothing. Play services goes on with
    // the call; only the wait ends, and what it throws after that is read rather than left unobserved.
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

    private static void Observe(Task call) =>
        call.ContinueWith(
            static task => WaveLog.Quiet("KEYS a call to the phone it stopped waiting for later failed", task.Exception!.InnerException ?? task.Exception),
            CancellationToken.None,
            TaskContinuationOptions.OnlyOnFaulted | TaskContinuationOptions.ExecuteSynchronously,
            TaskScheduler.Default);
}
