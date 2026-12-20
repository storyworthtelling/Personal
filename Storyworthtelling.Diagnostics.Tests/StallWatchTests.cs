using Storyworthtelling.Diagnostics;

namespace Storyworthtelling.Diagnostics.Tests;

/// <summary>
/// The live half of ANR capture: a watchdog pings the main thread every second and, when a ping waits past the threshold,
/// samples the main thread's stack once for that stall. The dump Android keeps with an ANR exit can come back with no main
/// thread at all (Score's five, one morning), so the stall is caught while the process is still alive to ask.
/// </summary>
public class StallWatchTests
{
    private static readonly string[] Frames =
    [
        "java.lang.Object.wait(Native Method)",
        "crc64a1b2c3d4.MainActivity.n_onResume(Native Method)",
        "crc64a1b2c3d4.MainActivity.onResume(MainActivity.java:40)",
        "android.app.Activity.performResume(Activity.java:9000)",
    ];

    private static TimeSpan S(double seconds) => TimeSpan.FromSeconds(seconds);

    [Fact]
    public void AnAnsweredPingIsNeverSampled()
    {
        var watch = new StallWatch();

        Assert.Equal(StallStep.Ping, watch.Tick(S(0)));
        Assert.Null(watch.Answered(S(0.01)));
        Assert.Equal(StallStep.Ping, watch.Tick(S(1)));
        Assert.Null(watch.Answered(S(1.02)));
    }

    [Fact]
    public void APingThatWaitsPastTheThresholdIsSampledOnce()
    {
        var watch = new StallWatch();
        watch.Tick(S(0));

        Assert.Equal(StallStep.None, watch.Tick(S(1)));
        Assert.Equal(StallStep.None, watch.Tick(S(3)));
        Assert.Equal(StallStep.Sample, watch.Tick(S(4)));
        var line = watch.Sampled(S(4), Frames);
        Assert.Equal(StallStep.None, watch.Tick(S(5)));
        Assert.Equal(StallStep.None, watch.Tick(S(6)));

        Assert.StartsWith("MAIN THREAD STALLED 4 s\n  at java.lang.Object.wait(Native Method)\n  at crc64a1b2c3d4.MainActivity.n_onResume", line, StringComparison.Ordinal);
    }

    [Fact]
    public void TheAnswerAfterAStallSaysHowLongItTook()
    {
        var watch = new StallWatch();
        watch.Tick(S(0));
        watch.Tick(S(1));
        watch.Tick(S(2));
        watch.Tick(S(3));
        watch.Tick(S(4));
        watch.Sampled(S(4), Frames);

        Assert.Equal("MAIN THREAD answered after 6.3 s", watch.Answered(S(6.3)));
        Assert.Equal(StallStep.Ping, watch.Tick(S(7)));
    }

    [Fact]
    public void ManyFramesAreCut()
    {
        var watch = new StallWatch();
        watch.Tick(S(0));
        for (var t = 1; t <= 4; t++)
        {
            watch.Tick(S(t));
        }
        var many = Enumerable.Range(0, 100).Select(i => $"a.B.c{i}(B.java:{i})").ToList();

        var lines = watch.Sampled(S(4), many)!.Split('\n');

        Assert.Equal(1 + StallWatch.MostFrames + 1, lines.Length);
        Assert.Equal("  … 70 more frames", lines[^1]);
    }

    [Fact]
    public void TheSameFramesAgainAreNotWrittenTwice()
    {
        var watch = new StallWatch();
        Stall(watch, 0);
        var first = watch.Sampled(S(4), Frames);
        watch.Answered(S(5));
        Stall(watch, 10);

        Assert.Contains("at java.lang.Object.wait", first, StringComparison.Ordinal);
        Assert.Equal("MAIN THREAD STALLED 4 s, at the same frames as the last stall", watch.Sampled(S(14), Frames));
    }

    [Fact]
    public void ReportsStopAfterTheMostForARun()
    {
        var watch = new StallWatch(mostReports: 2);
        var lines = new List<string?>();
        for (var i = 0; i < 4; i++)
        {
            var start = i * 10;
            Stall(watch, start);
            lines.Add(watch.Sampled(S(start + 4), [$"a.B.c{i}(B.java:1)"]));
            watch.Answered(S(start + 5));
        }

        Assert.StartsWith("MAIN THREAD STALLED", lines[0], StringComparison.Ordinal);
        Assert.StartsWith("MAIN THREAD STALLED", lines[1], StringComparison.Ordinal);
        Assert.Equal("MAIN THREAD stall reports stop here for this run, after 2", lines[2]);
        Assert.Null(lines[3]);
    }

    // A watchdog that was itself asleep (the app frozen in the background, the phone dozing) saw no stall: the main
    // thread was asleep too, so the ping's clock starts again rather than reporting the time away.
    [Fact]
    public void TimeTheWatchdogWasAsleepIsNotAStall()
    {
        var watch = new StallWatch();
        watch.Tick(S(0));

        Assert.Equal(StallStep.None, watch.Tick(S(600)));
        Assert.Equal(StallStep.None, watch.Tick(S(601)));
        Assert.Null(watch.Answered(S(601.1)));
    }

    [Fact]
    public void AnEmptyStackStillSaysTheStall()
    {
        var watch = new StallWatch();
        Stall(watch, 0);

        Assert.Equal("MAIN THREAD STALLED 4 s\n  (no frames)", watch.Sampled(S(4), []));
    }

    private static void Stall(StallWatch watch, int start)
    {
        Assert.Equal(StallStep.Ping, watch.Tick(S(start)));
        for (var t = 1; t < 4; t++)
        {
            Assert.Equal(StallStep.None, watch.Tick(S(start + t)));
        }
        Assert.Equal(StallStep.Sample, watch.Tick(S(start + 4)));
    }
}
