using System.Globalization;
using System.Text;

namespace Storyworthtelling.Diagnostics;

/// <summary>What the watchdog does on this tick.</summary>
public enum StallStep
{
    None,

    /// <summary>Post a ping to the main thread.</summary>
    Ping,

    /// <summary>The ping has waited past the threshold: read the main thread's stack and hand it to <see cref="StallWatch.Sampled"/>.</summary>
    Sample,
}

/// <summary>
/// The decisions of a main-thread watchdog. A background thread ticks about once a second with a monotonic clock; a tick
/// with no ping outstanding posts one, and a ping that waits past <see cref="Threshold"/> is sampled once — the main
/// thread's frames written as one WARN line, <c>MAIN THREAD STALLED n s</c>. The answer after a sampled stall says how
/// long it took. The dump Android keeps with an ANR exit can come back without the main thread (Score's five, one
/// morning); this is the record taken while the process can still be asked.
/// <para>
/// Cheap and quiet: one ping in flight at a time, a stall sampled once, the same frames as the last stall not written
/// again, and at most <see cref="MostReports"/> reports a run. A watchdog that was itself asleep (the app frozen in the
/// background) reports nothing for the time away. Frames are code locations, never values. Thread-safe: the main thread
/// answers while the watchdog ticks.
/// </para>
/// </summary>
public sealed class StallWatch
{
    public static readonly TimeSpan Every = TimeSpan.FromSeconds(1);

    /// <summary>Under Android's five seconds for input, so the sample is taken before the ANR.</summary>
    public static readonly TimeSpan Threshold = TimeSpan.FromSeconds(4);

    public const int MostReports = 20;

    public const int MostFrames = 30;

    // The frames two stalls compare by: the innermost few.
    private const int FingerprintFrames = 8;

    // A gap between ticks this long means the watchdog itself was asleep.
    private static readonly TimeSpan Asleep = TimeSpan.FromSeconds(3);

    private readonly object gate = new();
    private readonly TimeSpan threshold;
    private readonly int mostReports;
    private TimeSpan? pingedAt;
    private TimeSpan? lastTick;
    private bool sampled;
    private bool reported;
    private int reports;
    private string? lastFingerprint;

    public StallWatch(TimeSpan? threshold = null, int mostReports = MostReports)
    {
        this.threshold = threshold ?? Threshold;
        this.mostReports = mostReports;
    }

    public StallStep Tick(TimeSpan now)
    {
        lock (gate)
        {
            var slept = lastTick is { } last && now - last > Asleep;
            lastTick = now;
            if (pingedAt is null)
            {
                pingedAt = now;
                sampled = false;
                reported = false;
                return StallStep.Ping;
            }
            if (slept)
            {
                // The ping is still queued; its clock starts again from here.
                pingedAt = now;
                return StallStep.None;
            }
            if (!sampled && now - pingedAt >= threshold)
            {
                sampled = true;
                return StallStep.Sample;
            }
            return StallStep.None;
        }
    }

    /// <summary>The main thread ran the ping. After a reported stall, the line that says how long it took; else null.</summary>
    public string? Answered(TimeSpan now)
    {
        lock (gate)
        {
            if (pingedAt is not { } pinged)
            {
                return null;
            }
            pingedAt = null;
            if (!reported)
            {
                return null;
            }
            reported = false;
            return $"MAIN THREAD answered after {(now - pinged).TotalSeconds.ToString("0.0", CultureInfo.InvariantCulture)} s";
        }
    }

    /// <summary>The main thread's frames at the sample, innermost first; the WARN line to write, or null to write nothing.</summary>
    public string? Sampled(TimeSpan now, IReadOnlyList<string> frames)
    {
        lock (gate)
        {
            if (reports > mostReports)
            {
                return null;
            }
            if (reports++ == mostReports)
            {
                return $"MAIN THREAD stall reports stop here for this run, after {mostReports}";
            }
            reported = true;
            var seconds = (int)Math.Floor((now - (pingedAt ?? now)).TotalSeconds);
            var head = $"MAIN THREAD STALLED {seconds} s";
            var fingerprint = string.Join('\n', frames.Take(FingerprintFrames));
            if (frames.Count > 0 && fingerprint == lastFingerprint)
            {
                return head + ", at the same frames as the last stall";
            }
            lastFingerprint = fingerprint;
            var line = new StringBuilder(head);
            if (frames.Count == 0)
            {
                line.Append("\n  (no frames)");
            }
            foreach (var frame in frames.Take(MostFrames))
            {
                line.Append("\n  at ").Append(frame);
            }
            if (frames.Count > MostFrames)
            {
                line.Append("\n  … ").Append(frames.Count - MostFrames).Append(" more frames");
            }
            return line.ToString();
        }
    }
}
