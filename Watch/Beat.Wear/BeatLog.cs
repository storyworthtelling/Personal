using Android.Util;
using Watch.Domain.Wave.Logs;

namespace Beat.Wear;

/// <summary>
/// Beat's one log, in logcat under one tag (plan §5): the contract and the outcome or what happened on the wrist
/// (<c>BeatLogLines</c>), or a plain sentence the code wrote, and never a reading, an exercise, a plan or an id. A failure is
/// written by its type and frames, never its message, which can carry whatever the call was given. Since the release D fix
/// round, part 2, every line is also held in memory for Constitution (<see cref="BeatLogRelay"/>), a failure by its types alone,
/// since its frames carry offsets and a build's id. <c>DashLogsCarryNoPayloadTests</c> holds every call.
/// </summary>
internal static class BeatLog
{
    private const string Tag = "Beat"; // not copy: a logcat tag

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

    public static void Quiet(string line, Exception failure)
    {
        Log.Warn(Tag, Shape(line, failure));
        Hold(WristLevel.Warn, line + ": " + Types(failure));
    }

    private static string Shape(string line, Exception failure) =>
        $"{line}: {failure.GetType().FullName}{System.Environment.NewLine}{failure.StackTrace}";

    // The failure's type, and the type of each failure inside it.
    private static string Types(Exception failure)
    {
        var types = new List<string>();
        for (Exception? each = failure; each is not null && types.Count < 4; each = each.InnerException)
        {
            types.Add(each.GetType().FullName ?? each.GetType().Name);
        }
        return string.Join(" < ", types);
    }

    private static void Hold(WristLevel level, string line)
    {
        if (!BeatLogRelay.Relaying)
        {
            BeatLogRelay.Held.Add(level, DateTimeOffset.Now, line);
        }
    }
}
