using Android.Content;
using Watch.Domain.Keys;
using Watch.Domain.Wave;
using Watch.Domain.Wave.Sources;

namespace Wave.Wear;

/// <summary>
/// A start on the watch (W-6.1.2, A62, A83), on the pool: where to fetch the item from (held, or asked of Score while it is
/// in reach), a token when an owned track needs one (the watch's own account first, the phone's handover second), and then
/// <see cref="WristStart"/>'s decision: the watch plays it, the near phone plays it, or one plain sentence says why. Then the
/// whereabouts of the next few items are asked ahead while the phone is near, so the queue goes on with the phone off.
/// </summary>
internal static class WristStarter
{
    /// <summary>Starts <paramref name="start"/>; the sentence for the quiet line, or null when it plays somewhere.</summary>
    public static async Task<string?> StartAsync(Context context, StartHere start)
    {
        var reach = await WaveSession.Link.ReachAsync(context);
        var source = await SourceAsync(context, start.Item, reach);
        var token = WristStart.NeedsToken(source) ? await TokenAsync(context) : null;
        var decision = WristStart.Decide(source, token, reach.Near, reach.Reachable);

        switch (decision.Step)
        {
            case StartStep.Play:
                if (await WavePlayerService.ReadyAsync(context) is not { } player)
                {
                    WaveLog.Warn("WAVE the player didn’t come up in time");
                    return WaveWords.CantPlay;
                }
                await OnMainAsync(() => player.Start(start));
                Ahead(context, start.Medium, start.Item);
                return null;
            case StartStep.OnPhone:
                var remote = new WaveRemote(WaveSession.NewAct(), RemoteCommand.Play) { Item = start.Item, Medium = start.Medium };
                var reply = await WaveSession.Link.AskAsync(context, remote);
                return reply.Answer is RemoteDone { Outcome: RemoteOutcome.Done } ? null : WaveWords.CantPlay;
            default:
                return decision.Sentence;
        }
    }

    /// <summary>Asks, while the phone is near, where the next few items from <paramref name="item"/> are fetched from.</summary>
    public static void Ahead(Context context, WaveMedium medium, string? item) =>
        Task.Run(async () =>
        {
            var reach = await WaveSession.Link.ReachAsync(context);
            if (!reach.Reachable)
            {
                return;
            }
            var queue = WaveSession.Playback.Queue(medium);
            var known = (string id) => WaveSession.Sources.For(id) is not null || WaveSession.Unfetchable.ContainsKey(id);
            foreach (var wanted in WristPlan.Wanted(queue, item, known, WaveSession.Library))
            {
                var reply = await WaveSession.Link.AskSourceAsync(context, new SourceAsk(wanted));
                if (reply.Answer is null)
                {
                    return;
                }
                Hold(reply.Answer);
            }
        }).ContinueWith(
            static done => WaveLog.Quiet("WAVE asking ahead stopped", done.Exception!.GetBaseException()),
            CancellationToken.None,
            TaskContinuationOptions.OnlyOnFaulted,
            TaskScheduler.Default);

    // Held, or asked of the phone while it is in reach; what Score answers is held for the session (a refusal lets go).
    private static async Task<SourceMessage?> SourceAsync(Context context, string item, WaveReach reach)
    {
        if (WaveSession.Sources.For(item) is { } held)
        {
            return held;
        }
        if (!reach.Reachable)
        {
            return null;
        }
        var reply = await WaveSession.Link.AskSourceAsync(context, new SourceAsk(item));
        if (reply.Answer is { } answer)
        {
            Hold(answer);
        }
        return reply.Answer;
    }

    // What Score answered, held for the session; a refusal remembered, so it isn't asked about again ahead of time.
    private static void Hold(SourceMessage answer)
    {
        WaveSession.Sources.Hold(answer);
        if (answer is NoSource { Id: var refused })
        {
            WaveSession.Unfetchable[refused] = true;
        }
        else if (answer is TrackSource { Id: var track })
        {
            WaveSession.Unfetchable.TryRemove(track, out _);
        }
        else if (answer is EpisodeSource { Id: var episode })
        {
            WaveSession.Unfetchable.TryRemove(episode, out _);
        }
    }

    internal static async Task<WatchTokenAnswer?> TokenAsync(Context context)
    {
        try
        {
            return await WaveSession.Tokens(context).TokenAsync(CancellationToken.None).WaitAsync(WaveWaits.Token);
        }
        catch (TimeoutException failure)
        {
            WaveLog.Quiet("WAVE the token didn’t come in time", failure);
            return null;
        }
    }

    // The player lives on the main thread: what touches it is posted there and waited for.
    internal static Task OnMainAsync(Action act)
    {
        var done = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var main = new Android.OS.Handler(Android.OS.Looper.MainLooper!);
        main.Post(() =>
        {
            try
            {
                act();
                done.TrySetResult();
            }
            catch (Exception failure)
            {
                // Thrown on the main thread it would end the app; it goes to the one waiting instead.
                done.TrySetException(failure);
            }
        });
        return done.Task.WaitAsync(WaveWaits.PlayerReady);
    }
}
