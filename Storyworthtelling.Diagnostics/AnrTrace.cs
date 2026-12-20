using System.IO.Compression;
using System.Text;
using System.Text.RegularExpressions;

namespace Storyworthtelling.Diagnostics;

/// <summary>
/// The main thread's section of an ANR thread dump (audit 08 §36). Android keeps the dump with the exit record, and the
/// main thread's frames are what say where the app was stuck; every other thread is left behind. The frames are code
/// locations, not values.
/// <para>
/// Two shapes. ART's own dump names the thread <c>"main"</c>, opens its block with <c>|</c> facts (group, sysTid, sched,
/// stack) and, for a .NET app, lists dozens of <c>native:</c> frames — each with a whole install path and a build id —
/// before the first Java <c>at</c> frame. When ART's signal catcher doesn't answer, Android writes debuggerd's native
/// backtrace instead: no thread is called "main", and the main thread is the one whose <c>sysTid</c> is the process's pid.
/// Score's five ANRs came back with no frames; the excerpt read only the first shape, and in it kept the facts and the
/// native lines whole, so the frames that matter were cut or never shown. Now the facts are left, a native frame is cut to
/// its library and symbol, native frames are capped so the Java ones always fit, and the native-only dump is read too.
/// </para>
/// </summary>
public static partial class AnrTrace
{
    public const int DefaultCap = 4096;

    /// <summary>ApplicationExitInfo's reason number for an ANR.</summary>
    public const int Reason = 6;

    /// <summary>The innermost native frames kept; the rest are counted.</summary>
    public const int MostNativeFrames = 16;

    /// <summary>The Java (and lock) lines kept; the rest are counted.</summary>
    public const int MostJavaLines = 48;

    // A dump is every thread of the process; the main thread comes early, so a bounded read keeps the excerpt.
    private const int MostRead = 512 * 1024;

    /// <summary>
    /// What an ANR exit line carries after its reason, never throwing: a newline and the main thread's frames, or a
    /// newline and why there are none — none kept, unreadable (by its type), or no main thread found.
    /// </summary>
    public static string Excerpt(Func<Stream?> open, int cap = DefaultCap)
    {
        string dump;
        try
        {
            using var stream = open();
            if (stream is null)
            {
                return "\ntrace: Android kept none";
            }
            dump = Read(stream);
        }
        catch (Exception e)
        {
            // By its type only: a message can carry a path.
            return $"\ntrace: unreadable ({ExceptionShape.TypeChain(e)})";
        }
        var section = MainThread(dump, cap);
        if (section.Length > 0)
        {
            return "\n" + section;
        }
        var threads = dump.Split('\n').Count(line => line.StartsWith('"'));
        return dump.Length == 0 ? "\ntrace: empty" : $"\ntrace: no main thread among {threads} threads";
    }

    /// <summary>The main thread's section from the dump Android kept, or empty when there is none to read.</summary>
    public static string FromStream(Stream? dump, int cap = DefaultCap)
    {
        if (dump is null)
        {
            return string.Empty;
        }
        using (dump)
        {
            return MainThread(Read(dump), cap);
        }
    }

    public static string MainThread(string dump, int cap = DefaultCap)
    {
        var lines = dump.Replace("\r\n", "\n", StringComparison.Ordinal).Split('\n');
        var (start, header) = FindMain(lines);
        if (start < 0)
        {
            return string.Empty;
        }
        var end = Array.FindIndex(lines, start + 1, line => line.Length == 0 || line.StartsWith('"') || line.StartsWith("-----", StringComparison.Ordinal));
        var body = lines[(start + 1)..(end < 0 ? lines.Length : end)];

        var kept = new List<string> { header };
        int natives = 0, javas = 0, nativeDropped = 0, javaDropped = 0;
        foreach (var raw in body)
        {
            var line = raw.Trim();
            if (line.Length == 0 || line.StartsWith('|'))
            {
                continue;
            }
            if (NativeFrame().Match(line) is { Success: true } frame)
            {
                if (natives++ < MostNativeFrames)
                {
                    kept.Add("  native: " + Compact(frame));
                }
                else
                {
                    nativeDropped++;
                }
                continue;
            }
            if (nativeDropped > 0)
            {
                kept.Add($"  … {nativeDropped} more native frames");
                nativeDropped = 0;
            }
            if (javas++ < MostJavaLines)
            {
                kept.Add("  " + line);
            }
            else
            {
                javaDropped++;
            }
        }
        if (nativeDropped > 0)
        {
            kept.Add($"  … {nativeDropped} more native frames");
        }
        if (javaDropped > 0)
        {
            kept.Add($"  … {javaDropped} more frames");
        }
        var section = string.Join('\n', kept);
        return section.Length <= cap ? section : string.Concat(section.AsSpan(0, cap), "\n… cut");
    }

    // ART's "main" first; else the native dump's thread whose sysTid is the pid in the dump's own header.
    private static (int Index, string Header) FindMain(string[] lines)
    {
        var art = Array.FindIndex(lines, line => line.StartsWith("\"main\" ", StringComparison.Ordinal));
        if (art >= 0)
        {
            return (art, lines[art].Trim());
        }
        var pid = lines.Select(line => PidHeader().Match(line)).FirstOrDefault(m => m.Success)?.Groups["pid"].Value;
        if (pid is null)
        {
            return (-1, string.Empty);
        }
        var native = Array.FindIndex(lines, line => line.StartsWith('"') && line.TrimEnd().EndsWith($"\" sysTid={pid}", StringComparison.Ordinal));
        return native < 0 ? (-1, string.Empty) : (native, "main thread (native dump only)");
    }

    // "#03 libc.so (syscall+28)": the frame number, the library's own name and its symbol — no pc, install path or build id.
    private static string Compact(Match frame)
    {
        var where = frame.Groups["where"].Value;
        var library = where.StartsWith('[') ? where : where[(where.LastIndexOf('/') + 1)..];
        var symbol = Parenthesised().Matches(frame.Groups["rest"].Value)
            .Select(m => m.Groups["inner"].Value)
            .FirstOrDefault(inner => !inner.StartsWith("BuildId", StringComparison.Ordinal)
                && !inner.StartsWith("offset ", StringComparison.Ordinal)
                && inner != "deleted");
        return symbol is null ? $"#{frame.Groups["n"].Value} {library}" : $"#{frame.Groups["n"].Value} {library} ({symbol})";
    }

    private static string Read(Stream stream)
    {
        using var bytes = new MemoryStream();
        var buffer = new byte[16 * 1024];
        int read;
        while (bytes.Length < MostRead && (read = stream.Read(buffer, 0, (int)Math.Min(buffer.Length, MostRead - bytes.Length))) > 0)
        {
            bytes.Write(buffer, 0, read);
        }
        var data = bytes.ToArray();
        // Android unpacks the dump it keeps; one that arrives still packed is opened here rather than read as noise.
        if (data.Length > 2 && data[0] == 0x1f && data[1] == 0x8b)
        {
            using var gzip = new GZipStream(new MemoryStream(data), CompressionMode.Decompress);
            using var unpacked = new MemoryStream();
            int got;
            while (unpacked.Length < MostRead && (got = gzip.Read(buffer, 0, buffer.Length)) > 0)
            {
                unpacked.Write(buffer, 0, got);
            }
            data = unpacked.ToArray();
        }
        return Encoding.UTF8.GetString(data);
    }

    [GeneratedRegex(@"^(?:native: )?#(?<n>\d+) pc [0-9a-fA-F]+\s+(?<where>\[[^\]]*\]|\S+)(?<rest>.*)$")]
    private static partial Regex NativeFrame();

    [GeneratedRegex(@"\((?<inner>[^()]*(?:\([^()]*\)[^()]*)*)\)")]
    private static partial Regex Parenthesised();

    [GeneratedRegex(@"^----- pid (?<pid>\d+) at ")]
    private static partial Regex PidHeader();
}
