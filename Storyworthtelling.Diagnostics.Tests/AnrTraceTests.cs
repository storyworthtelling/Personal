using System.IO.Compression;
using System.Text;
using Storyworthtelling.Diagnostics;

namespace Storyworthtelling.Diagnostics.Tests;

/// <summary>
/// Audit 08 §36: an ANR was logged as a reason and nothing else, though Android keeps the thread dump. The main thread's
/// section is what says where the app was stuck; the rest of the dump is every other thread and is left behind.
/// <para>
/// Score's five ANRs on one morning each came back with no frames. The dumps below are invented in the shapes Android 14–16
/// writes: ART's own dump (a <c>"main"</c> block whose first lines are <c>|</c> facts, then dozens of <c>native:</c> frames
/// with whole paths and build ids before the first <c>at</c>), and the native-only dump Android falls back to when ART's
/// signal catcher doesn't answer, where no thread is called "main" and the main thread is the one whose sysTid is the pid.
/// </para>
/// </summary>
public class AnrTraceTests
{
    private const string Simple =
        "----- pid 4242 at 2026-10-30 09:15:05 -----\n" +
        "Cmd line: com.example.app\n\n" +
        "\"main\" prio=5 tid=1 Blocked\n" +
        "  | group=\"main\" sCount=1\n" +
        "  at com.example.app.Store.read(Store.java:42)\n" +
        "  - waiting to lock <0x0abc> held by thread 12\n" +
        "  at com.example.app.Screen.onResume(Screen.java:7)\n\n" +
        "\"RenderThread\" daemon prio=7 tid=13 Native\n" +
        "  at nativePollOnce(Native method)\n";

    // ART's dump of a .NET app's main thread, stuck inside managed code called from a click: the | facts, many native
    // frames (Mono's own, then libart's), then the Java frames that say which callback it was.
    private static string ArtDump(int nativeFrames = 40)
    {
        var dump = new StringBuilder()
            .Append("Subject: Input dispatching timed out (1a2b3c4 com.example.app/com.example.app.MainActivity (server) is not responding. Waited 5000ms for MotionEvent)\n")
            .Append("--- CriticalEventLog ---\ncapacity: 20\n\n")
            .Append("----- pid 4242 at 2026-12-19 07:02:11.123456789+0000 -----\n")
            .Append("Cmd line: com.example.app\n")
            .Append("Build fingerprint: 'example/phone/phone:16/BP2A.000000.000/1:user/release-keys'\n")
            .Append("ABI: 'arm64'\nBuild type: optimized\n")
            .Append("suspend all histogram:\tSum: 1.2ms 99% C.I. 2us-50us Avg: 10us Max: 120us\n")
            .Append("DALVIK THREADS (31):\n")
            .Append("\"main\" prio=5 tid=1 Native\n")
            .Append("  | group=\"main\" sCount=1 ucsCount=0 flags=1 obj=0x72b1c5a8 self=0xb400007a1c2d3e40\n")
            .Append("  | sysTid=4242 nice=-10 cgrp=top-app sched=0/0 handle=0x7b5e6f7a88\n")
            .Append("  | state=S schedstat=( 1203454 50345 80 ) utm=100 stm=20 core=4 HZ=100\n")
            .Append("  | stack=0x7fe1a2b000-0x7fe1a2d000 stackSize=8188KB\n")
            .Append("  | held mutexes=\n");
        for (var i = 0; i < nativeFrames; i++)
        {
            dump.Append($"  native: #{i:00} pc 000000000009d2{i:x2}  /data/app/~~Q1w2e3==/com.example.app-R4t5y6==/lib/arm64/libmonosgen-2.0.so (mono_frame_{i}+28) (BuildId: 0123456789abcdef0123456789abcdef)\n");
        }
        dump.Append("  at crc64a1b2c3d4.MainActivity.n_onClick(Native method)\n")
            .Append("  at crc64a1b2c3d4.MainActivity.onClick(MainActivity.java:31)\n")
            .Append("  at android.view.View.performClick(View.java:8028)\n")
            .Append("  - locked <0x01a2b3c4> (a java.lang.Object)\n")
            .Append("  at android.os.Looper.loopOnce(Looper.java:232)\n")
            .Append("  at android.os.Looper.loop(Looper.java:317)\n")
            .Append("  at android.app.ActivityThread.main(ActivityThread.java:8705)\n")
            .Append("\n")
            .Append("\"Signal Catcher\" daemon prio=10 tid=7 Runnable\n")
            .Append("  | group=\"system\" sCount=0\n")
            .Append("  native: #00 pc 0000000000123456  /apex/com.android.art/lib64/libart.so (art::DumpNativeStack+100)\n")
            .Append("\n----- end 4242 -----\n");
        return dump.ToString();
    }

    // What Android writes when ART's dump times out: debuggerd's backtrace of every thread, named by its own name.
    private const string NativeDump =
        "----- pid 4242 at 2026-12-19 07:02:11.123456789+0000 -----\n" +
        "Cmd line: com.example.app\n" +
        "ABI: 'arm64'\n\n" +
        "\"Binder:4242_2\" sysTid=4260\n" +
        "    #00 pc 00000000000c2d8c  /apex/com.android.runtime/lib64/bionic/libc.so (__ioctl+12) (BuildId: aaaa)\n\n" +
        "\"example.app\" sysTid=4242\n" +
        "    #00 pc 000000000004f1ac  /apex/com.android.runtime/lib64/bionic/libc.so (syscall+28) (BuildId: bbbb)\n" +
        "    #01 pc 0000000000231abc  /data/app/~~Q1w2e3==/com.example.app-R4t5y6==/lib/arm64/libmonosgen-2.0.so (mono_os_cond_wait+40) (BuildId: cccc)\n" +
        "    #02 pc 00000000003e4f10  /system/framework/arm64/boot-framework.oat (offset 0x3a2000) (android.os.MessageQueue.nativePollOnce+128)\n" +
        "    #03 pc 0000000000012345  [anon:dalvik-jit-code-cache] (deleted)\n\n" +
        "\"Signal Catcher\" sysTid=4250\n" +
        "    #00 pc 00000000000c3a0c  /apex/com.android.runtime/lib64/bionic/libc.so (__rt_sigtimedwait+12) (BuildId: dddd)\n\n" +
        "----- end 4242 -----\n";

    [Fact]
    public void TheMainThreadIsKeptAndTheRestLeft()
    {
        var excerpt = AnrTrace.MainThread(Simple, 4096);

        Assert.StartsWith("\"main\" prio=5 tid=1 Blocked", excerpt, StringComparison.Ordinal);
        Assert.Contains("Store.read(Store.java:42)", excerpt, StringComparison.Ordinal);
        Assert.Contains("- waiting to lock", excerpt, StringComparison.Ordinal);
        Assert.DoesNotContain("RenderThread", excerpt, StringComparison.Ordinal);
    }

    [Fact]
    public void TheFactsLinesAreLeftSoTheFramesComeFirst()
    {
        var lines = AnrTrace.MainThread(ArtDump(), 4096).Split('\n');

        Assert.DoesNotContain(lines, line => line.TrimStart().StartsWith('|'));
        // The digest shows a few lines of an entry; the second must already be a frame.
        Assert.Contains("#00", lines[1], StringComparison.Ordinal);
    }

    [Fact]
    public void ANativeFrameIsCutToItsLibraryAndSymbol()
    {
        var excerpt = AnrTrace.MainThread(ArtDump(), 4096);

        Assert.Contains("  native: #00 libmonosgen-2.0.so (mono_frame_0+28)", excerpt, StringComparison.Ordinal);
        Assert.DoesNotContain("BuildId", excerpt, StringComparison.Ordinal);
        Assert.DoesNotContain("/data/app", excerpt, StringComparison.Ordinal);
        Assert.DoesNotContain(" pc ", excerpt, StringComparison.Ordinal);
    }

    [Fact]
    public void ManyNativeFramesNeverCrowdOutTheJavaOnes()
    {
        var excerpt = AnrTrace.MainThread(ArtDump(nativeFrames: 120), 4096);

        Assert.Contains("MainActivity.n_onClick(Native method)", excerpt, StringComparison.Ordinal);
        Assert.Contains("ActivityThread.main", excerpt, StringComparison.Ordinal);
        Assert.Contains("more native frames", excerpt, StringComparison.Ordinal);
        Assert.True(excerpt.Length <= 4096 + "\n… cut".Length);
    }

    [Fact]
    public void ANativeOnlyDumpFindsTheMainThreadByItsPid()
    {
        var excerpt = AnrTrace.MainThread(NativeDump, 4096);

        Assert.StartsWith("main thread (native dump only)", excerpt, StringComparison.Ordinal);
        Assert.Contains("#00 libc.so (syscall+28)", excerpt, StringComparison.Ordinal);
        Assert.Contains("#01 libmonosgen-2.0.so (mono_os_cond_wait+40)", excerpt, StringComparison.Ordinal);
        Assert.Contains("#02 boot-framework.oat (android.os.MessageQueue.nativePollOnce+128)", excerpt, StringComparison.Ordinal);
        Assert.Contains("#03 [anon:dalvik-jit-code-cache]", excerpt, StringComparison.Ordinal);
        Assert.DoesNotContain("__ioctl", excerpt, StringComparison.Ordinal);
        Assert.DoesNotContain("__rt_sigtimedwait", excerpt, StringComparison.Ordinal);
    }

    [Fact]
    public void ALongSectionIsCut() =>
        Assert.True(AnrTrace.MainThread(ArtDump(), 200).Length <= 200 + "\n… cut".Length);

    [Fact]
    public void ADumpWithNoMainThreadGivesNothing() =>
        Assert.Equal(string.Empty, AnrTrace.MainThread("no threads here", 4096));

    [Fact]
    public void TheDumpIsReadFromTheStreamAndroidKept()
    {
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes(Simple));

        Assert.StartsWith("\"main\"", AnrTrace.FromStream(stream), StringComparison.Ordinal);
        Assert.Equal(string.Empty, AnrTrace.FromStream(null));
    }

    [Fact]
    public void AStillCompressedDumpIsOpened()
    {
        var packed = new MemoryStream();
        using (var gzip = new GZipStream(packed, CompressionLevel.Fastest, leaveOpen: true))
        {
            gzip.Write(Encoding.UTF8.GetBytes(ArtDump()));
        }
        packed.Position = 0;

        Assert.Contains("n_onClick", AnrTrace.FromStream(packed), StringComparison.Ordinal);
    }

    // What the exit line carries: the frames, or why there are none — an empty excerpt said nothing about which.
    [Fact]
    public void TheExcerptSaysWhyThereAreNoFrames()
    {
        Assert.Equal("\ntrace: Android kept none", AnrTrace.Excerpt(() => null));
        Assert.Equal("\ntrace: unreadable (System.IO.IOException)", AnrTrace.Excerpt(() => throw new IOException("a path")));
        Assert.Equal(
            "\ntrace: no main thread among 2 threads",
            AnrTrace.Excerpt(() => new MemoryStream(Encoding.UTF8.GetBytes("\"a\" prio=5 tid=2 Native\n\"b\" prio=5 tid=3 Native"))));
        Assert.StartsWith("\n\"main\" prio=5 tid=1 Native\n  native: #00", AnrTrace.Excerpt(() => new MemoryStream(Encoding.UTF8.GetBytes(ArtDump()))), StringComparison.Ordinal);
    }

    [Fact]
    public void AFailureReadingIsNamedByItsTypeNeverItsWords() =>
        Assert.DoesNotContain("a path", AnrTrace.Excerpt(() => throw new IOException("a path")), StringComparison.Ordinal);
}
