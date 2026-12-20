using Android.App;
using Android.OS;
using Storyworthtelling.Diagnostics;

namespace Codex.Ui;

/// <summary>
/// The live half of ANR capture, on every native head. While one of the head's screens is started, a background thread
/// pings the main thread once a second; a ping that waits past <see cref="StallWatch.Threshold"/> (under Android's five
/// seconds for input) has the main thread's Java stack read and written once, as a WARN <c>MAIN THREAD STALLED n s</c>
/// line, and the answer after it says how long it took. Score's five ANRs one morning were logged with no frames because
/// the dump Android kept had none to give; this is taken while the process can still be asked.
/// <para>
/// Every decision is <see cref="StallWatch"/> (pure, tested); this only keeps the clock (<c>SystemClock.UptimeMillis</c>,
/// monotonic), posts one reusable ping and reads the stack. With no screen started the thread waits and costs nothing.
/// For a .NET head the Java stack shows the callback the managed code was entered from (<c>n_onResume</c>, <c>n_onClick</c>);
/// the managed frames themselves are not visible from Java.
/// </para>
/// </summary>
public sealed class StallWatchdog : Java.Lang.Object, Application.IActivityLifecycleCallbacks
{
    private readonly StallWatch watch = new StallWatch();
    private readonly Handler main = new(Looper.MainLooper!);
    private readonly ManualResetEventSlim visible = new(false);
    private readonly Ping ping;
    private int started;

    private StallWatchdog()
    {
        ping = new Ping(this);
    }

    public static void Install(Application application)
    {
        var watchdog = new StallWatchdog();
        application.RegisterActivityLifecycleCallbacks(watchdog);
        new Thread(watchdog.Run) { IsBackground = true, Name = "StallWatchdog" }.Start();
    }

    private void Run()
    {
        while (true)
        {
            visible.Wait();
            try
            {
                switch (watch.Tick(Now()))
                {
                    case StallStep.Ping:
                        main.Post(ping);
                        break;
                    case StallStep.Sample when watch.Sampled(Now(), MainFrames()) is { } line:
                        HeadLog.Warn(LogSources.Stall, line);
                        break;
                }
            }
            catch (Exception e)
            {
                // The watchdog never takes the app down; its own failure is said by its type.
                Android.Util.Log.Warn(LogSources.Stall, ExceptionShape.TypeChain(e));
            }
            Thread.Sleep(StallWatch.Every);
        }
    }

    private void Answered()
    {
        if (watch.Answered(Now()) is { } line)
        {
            HeadLog.Warn(LogSources.Stall, line);
        }
    }

    private static TimeSpan Now() => TimeSpan.FromMilliseconds(SystemClock.UptimeMillis());

    // Innermost first, as Java prints them: "android.os.MessageQueue.nativePollOnce(Native Method)".
    private static IReadOnlyList<string> MainFrames() =>
        Looper.MainLooper?.Thread?.GetStackTrace()?.Select(frame => frame.ToString()).ToList() ?? [];

    public void OnActivityStarted(Activity activity)
    {
        if (Interlocked.Increment(ref started) == 1)
        {
            visible.Set();
        }
    }

    public void OnActivityStopped(Activity activity)
    {
        if (Interlocked.Decrement(ref started) <= 0)
        {
            Interlocked.Exchange(ref started, 0);
            visible.Reset();
        }
    }

    public void OnActivityCreated(Activity activity, Bundle? savedInstanceState)
    {
    }

    public void OnActivityDestroyed(Activity activity)
    {
    }

    public void OnActivityPaused(Activity activity)
    {
    }

    public void OnActivityResumed(Activity activity)
    {
    }

    public void OnActivitySaveInstanceState(Activity activity, Bundle outState)
    {
    }

    // One ping, posted again and again: one in flight at a time, no allocation a second.
    private sealed class Ping : Java.Lang.Object, Java.Lang.IRunnable
    {
        private readonly StallWatchdog owner;

        public Ping(StallWatchdog owner)
        {
            this.owner = owner;
        }

        public void Run() => owner.Answered();
    }
}
