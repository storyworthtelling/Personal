using Android.Util;
using Watch.Domain.Wave;

namespace Wave.Wear;

/// <summary>
/// Wave's one log, in logcat under one tag (plan §5): the contract and the outcome (<c>KeyLogLines</c>,
/// <c>WaveLogLines</c>), or a plain sentence the code wrote, and never a token, an account, a title or an id. A failure is
/// written by its types and frame lines (<see cref="WaveFailure"/>), never its message, which can carry whatever the call was given.
/// <c>DashLogsCarryNoPayloadTests</c> holds every call.
/// </summary>
internal static class WaveLog
{
    private const string Tag = "Wave"; // not copy: a logcat tag

    public static void Info(string line) => Log.Info(Tag, line);

    public static void Warn(string line) => Log.Warn(Tag, line);

    public static void Quiet(string line, Exception failure) => Log.Warn(Tag, Shape(line, failure));

    // Types and frame lines only (WaveFailure): a Java exception's own trace carries its causes' messages, which can name a
    // stream's address, so the raw trace is never written.
    private static string Shape(string line, Exception failure) => $"{line}: {WaveFailure.Shape(failure)}";
}
