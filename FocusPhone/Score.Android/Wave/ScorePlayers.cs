using Android.Content;
using Android.OS;
using AndroidX.Media3.Common;
using AndroidX.Media3.Session;
using MediaController = AndroidX.Media3.Session.MediaController;
using Codex.Ui;
using Codex.Infrastructure.Wave;
using Watch.Domain.Wave;

namespace Score;

/// <summary>A start the wrist asked for, built from Score's own items and settings: what the player is handed.</summary>
internal sealed record PhoneStart(IReadOnlyList<MediaItem> Items, int Index, TimeSpan From, float Speed, bool SkipSilence, bool Play);

/// <summary>
/// Score's playback service as the wrist reaches it (P14 C2). Every member runs on the service's own thread, the one its
/// players were built on; <see cref="ScorePlayers"/> is what calls them, from the listener's thread, and waits.
/// </summary>
internal interface IWavePlayer
{
    /// <summary>What the active session's player holds, and the phone's music volume.</summary>
    PlayerState State();

    /// <summary>An act on what the player holds; false when there was nothing to act on or it would not take it.</summary>
    bool Act(ActOnPlayer act);

    /// <summary>A queue started on the session its first item belongs to, the other paused; false when that session is not up.</summary>
    bool Start(PhoneStart start);

    /// <summary>Places the watch reached, written into the service's own progress book (which it saves).</summary>
    void Resumed(IReadOnlyList<ResumePoint> resumes);
}

/// <summary>
/// The bridge from Score's listener to its playback service (P14 C2): the service attaches itself while it runs, with the
/// handler of its own thread, and every call is posted there and waited for at most <see cref="WaveReplies.PlayerWait"/>
/// (cut to the turn), so a busy main thread never holds a turn; a call it stopped waiting for still runs, and its answer is
/// let go. With no service running there is no player: nothing plays, and the answer says so.
/// </summary>
internal static class ScorePlayers
{
    private const string Tag = "Wave";  // not copy: a log tag

    private static readonly object Gate = new();
    private static IWavePlayer? current;
    private static Handler? thread;
    private static TaskCompletionSource attached = new(TaskCreationOptions.RunContinuationsAsynchronously);

    public static void Attach(IWavePlayer player, Handler handler)
    {
        lock (Gate)
        {
            current = player;
            thread = handler;
            attached.TrySetResult();
        }
    }

    public static void Detach(IWavePlayer player)
    {
        lock (Gate)
        {
            if (ReferenceEquals(current, player))
            {
                current = null;
                thread = null;
                attached = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            }
        }
    }

    /// <summary>Whether the playback service is running.</summary>
    public static bool Running
    {
        get
        {
            lock (Gate)
            {
                return current is not null;
            }
        }
    }

    /// <summary>
    /// Score's playback service for a start from the wrist when Score isn't open (the release C fix round, finding 4): a
    /// controller binds the service's session (a bind, which Android allows from the background where a plain start is not),
    /// and the service attaches itself as it is created; waited for at most <see cref="WaveReplies.ConnectWait"/>, cut to
    /// the turn. What comes back is released once the start is carried out: a service Media3 has put in the foreground for
    /// playing outlives it. Null when the service was already running and nothing was bound.
    /// </summary>
    public static async Task<PlayerConnection?> ConnectAsync(Context context, TimeSpan left)
    {
        Task waiting;
        lock (Gate)
        {
            if (current is not null)
            {
                return null;
            }
            waiting = attached.Task;
        }

        var application = context.ApplicationContext ?? context;
        var token = new SessionToken(application, new ComponentName(application, Java.Lang.Class.FromType(typeof(PlaybackService))));
        var future = new MediaController.Builder(application, token)
            .SetApplicationLooper(Looper.MainLooper!)!
            .BuildAsync();
        var connection = new PlayerConnection(future);
        var wait = left < WaveReplies.ConnectWait ? left : WaveReplies.ConnectWait;
        try
        {
            await waiting.WaitAsync(wait > TimeSpan.Zero ? wait : TimeSpan.FromMilliseconds(1));
        }
        catch (TimeoutException)
        {
            HeadLog.Warn(Tag, "WAVE Score’s player didn’t come up in time for a start from the wrist");
        }
        return connection;
    }

    /// <summary>What the player holds, or null with no service or when its thread did not answer in time.</summary>
    public static async Task<PlayerState?> StateAsync(TimeSpan left) =>
        await OnPlayerAsync(player => (PlayerState?)player.State(), null, left);

    public static Task<bool> ActAsync(ActOnPlayer act, TimeSpan left) => OnPlayerAsync(player => player.Act(act), false, left);

    public static Task<bool> StartAsync(PhoneStart start, TimeSpan left) => OnPlayerAsync(player => player.Start(start), false, left);

    /// <summary>The places written through the running service; false with none running, so the store is written instead.</summary>
    public static Task<bool> ResumedAsync(IReadOnlyList<ResumePoint> resumes, TimeSpan left) =>
        OnPlayerAsync(player =>
        {
            player.Resumed(resumes);
            return true;
        }, false, left);

    // One call on the service's thread, waited for at most the player's wait, cut to what is left of the turn.
    private static async Task<T> OnPlayerAsync<T>(Func<IWavePlayer, T> call, T none, TimeSpan left)
    {
        IWavePlayer? player;
        Handler? handler;
        lock (Gate)
        {
            player = current;
            handler = thread;
        }
        if (player is null || handler is null)
        {
            return none;
        }

        var answer = new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
        var posted = handler.Post(() =>
        {
            try
            {
                answer.TrySetResult(call(player));
            }
            catch (Exception e)
            {
                // Thrown on the main thread from a posted runnable it would end the app; it goes to the waiting turn
                // instead, which logs its shape.
                answer.TrySetException(e);
            }
        });
        if (!posted)
        {
            return none;
        }

        var wait = left < WaveReplies.PlayerWait ? left : WaveReplies.PlayerWait;
        try
        {
            return await answer.Task.WaitAsync(wait > TimeSpan.Zero ? wait : TimeSpan.FromMilliseconds(1));
        }
        catch (TimeoutException)
        {
            // The service's thread was busy past the wait: the call still runs there, and what it comes to is let go.
            HeadLog.Warn(Tag, "WAVE the player’s thread didn’t answer in time");
            Observe(answer.Task);
            return none;
        }
    }

    private static void Observe(Task abandoned) =>
        abandoned.ContinueWith(
            static task => HeadLog.Quiet(Tag, "WAVE a call on the player it stopped waiting for later failed", task.Exception!.InnerException ?? task.Exception),
            CancellationToken.None,
            TaskContinuationOptions.OnlyOnFaulted | TaskContinuationOptions.ExecuteSynchronously,
            TaskScheduler.Default);
}

/// <summary>
/// A controller bound to Score's playback service for one start from the wrist. Let go a little after the start, on the main
/// thread, so Media3 has put the playing service in the foreground before the bind that brought it up goes.
/// </summary>
internal sealed class PlayerConnection(global::Google.Common.Util.Concurrent.IListenableFuture future) : IDisposable
{
    public void Dispose() =>
        new Handler(Looper.MainLooper!).PostDelayed(() => MediaController.ReleaseFuture(future), (long)WaveReplies.ConnectHold.TotalMilliseconds);
}
