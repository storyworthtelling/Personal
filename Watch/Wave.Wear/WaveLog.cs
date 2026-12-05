using Android.Util;
using Watch.Domain.Wave;
using Watch.Domain.Wave.Logs;

namespace Wave.Wear;

/// <summary>
/// Wave's one log, in logcat under one tag (plan §5): the contract and the outcome (<c>KeyLogLines</c>,
/// <c>WaveLogLines</c>), or a plain sentence the code wrote, and never a token, an account, a title or an id. A failure is
/// written by its types and frame lines (<see cref="WaveFailure"/>), never its message, which can carry whatever the call was given.
/// <c>DashLogsCarryNoPayloadTests</c> holds every call. Each line is also held in a ring in memory and relayed to Score when the
/// phone is near (<see cref="WaveLogRelay"/>), which writes it into its own log after checking it again.
/// </summary>
internal static class WaveLog
{
    private const string Tag = "Wave"; // not copy: a logcat tag

    public static void Info(string line)
    {
        Log.Info(Tag, line);
        Hold(WristLevel.Info, line);
    }

    public static void Warn(string line)
    {
        Log.Warn(Tag, line);
        Hold(WristLevel.Warn, line);
    }

    /// <summary>A line written to logcat, held for Score only when <paramref name="held"/> (a line about the relay's own send is not).</summary>
    public static void Info(string line, bool held)
    {
        Log.Info(Tag, line);
        if (held)
        {
            Hold(WristLevel.Info, line);
        }
    }

    /// <summary>A warning written to logcat, held for Score only when <paramref name="held"/>.</summary>
    public static void Warn(string line, bool held)
    {
        Log.Warn(Tag, line);
        if (held)
        {
            Hold(WristLevel.Warn, line);
        }
    }

    public static void Quiet(string line, Exception failure)
    {
        Log.Warn(Tag, Shape(line, failure));
        Hold(WristLevel.Warn, Shape(line, failure));
    }

    // Every line is also held in memory for Score, so the weekly loop sees the watch (P14 C4, WaveLogRelay); never on disk.
    private static void Hold(WristLevel level, string line) => WaveSession.Logs.Add(level, DateTimeOffset.UtcNow, line);

    // Types and frame lines only (WaveFailure): a Java exception's own trace carries its causes' messages, which can name a
    // stream's address, so the raw trace is never written.
    private static string Shape(string line, Exception failure) => $"{line}: {WaveFailure.Shape(failure)}";
}
