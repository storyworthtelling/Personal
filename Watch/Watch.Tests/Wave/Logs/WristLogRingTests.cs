using System.Text;
using Watch.Domain.Wave.Logs;

namespace Watch.Tests.Wave.Logs;

/// <summary>
/// What the wrist holds of its own log until it can hand it to Score (P14 C4): a small ring in memory, capped by lines and by
/// bytes, never on disk. The oldest goes first, and everything lost is counted. A batch that couldn't be sent is dropped and
/// counted, never sent again.
/// </summary>
public class WristLogRingTests
{
    private static readonly DateTimeOffset At = new(2026, 12, 4, 9, 30, 0, TimeSpan.Zero);

    [Fact]
    public void LinesGoOutOldestFirst()
    {
        var ring = new WristLogRing();
        ring.Add(WristLevel.Info, At, "first");
        ring.Add(WristLevel.Warn, At.AddSeconds(1), "second");

        var batch = ring.Take("w-1")!;

        Assert.Equal(["first", "second"], batch.Lines.Select(line => line.Text));
        Assert.Equal(WristLevel.Warn, batch.Lines[1].Level);
        Assert.Equal(0, batch.Dropped);
        Assert.Equal(0, ring.Count);
    }

    [Fact]
    public void NothingHeldIsNoBatch()
    {
        Assert.Null(new WristLogRing().Take("w-1"));
    }

    [Fact]
    public void PastItsLinesTheOldestGoesAndIsCounted()
    {
        var ring = new WristLogRing(lines: 3, bytes: 1024);
        foreach (var word in new[] { "a", "b", "c", "d", "e" })
        {
            ring.Add(WristLevel.Info, At, word);
        }

        var batch = ring.Take("w-1")!;

        Assert.Equal(["c", "d", "e"], batch.Lines.Select(line => line.Text));
        Assert.Equal(2, batch.Dropped);
    }

    [Fact]
    public void PastItsBytesTheOldestGoes()
    {
        var ring = new WristLogRing(lines: 100, bytes: 10);
        ring.Add(WristLevel.Info, At, "aaaa");
        ring.Add(WristLevel.Info, At, "bbbb");
        ring.Add(WristLevel.Info, At, "cccc");

        var batch = ring.Take("w-1")!;

        Assert.Equal(["bbbb", "cccc"], batch.Lines.Select(line => line.Text));
        Assert.Equal(1, batch.Dropped);
    }

    [Fact]
    public void ALineIsOneLineAndNoLonger()
    {
        var ring = new WristLogRing();
        ring.Add(WristLevel.Warn, At, "WAVE stopped: System.IO.IOException\n  at Wave.Wear.Thing()\tend");
        ring.Add(WristLevel.Info, At, new string('a', WristLogLimits.LineChars + 50));

        var lines = ring.Take("w-1")!.Lines;

        Assert.Equal("WAVE stopped: System.IO.IOException |   at Wave.Wear.Thing() end", lines[0].Text);
        Assert.Equal(WristLogLimits.LineChars, lines[1].Text.Length);
    }

    [Fact]
    public void ABlankLineIsNotKept()
    {
        var ring = new WristLogRing();
        ring.Add(WristLevel.Info, At, "  ");

        Assert.Equal(0, ring.Count);
    }

    [Fact]
    public void ABatchKeepsToItsShare()
    {
        var ring = new WristLogRing(lines: 1000, bytes: 1024 * 1024);
        var text = new string('a', WristLogLimits.LineChars);
        var many = WristLogLimits.BatchBytes / text.Length * 3;
        for (var index = 0; index < many; index++)
        {
            ring.Add(WristLevel.Info, At, text);
        }

        var batch = ring.Take("w-1")!;

        Assert.True(batch.Lines.Count <= WristLogLimits.BatchLines);
        Assert.True(batch.Lines.Sum(line => Encoding.UTF8.GetByteCount(line.Text)) <= WristLogLimits.BatchBytes);
        Assert.Equal(many - batch.Lines.Count, ring.Count);
    }

    [Fact]
    public void ABatchNotSentIsDroppedAndCounted()
    {
        var ring = new WristLogRing(lines: 2, bytes: 1024);
        foreach (var word in new[] { "a", "b", "c" })
        {
            ring.Add(WristLevel.Info, At, word);
        }
        var lost = ring.Take("w-1")!;

        ring.Lost(lost);
        ring.Add(WristLevel.Info, At, "d");
        var next = ring.Take("w-2")!;

        Assert.Equal(["d"], next.Lines.Select(line => line.Text));
        Assert.Equal(3, next.Dropped);
    }

    [Fact]
    public void OnlyDroppedIsStillABatch()
    {
        var ring = new WristLogRing();
        ring.Add(WristLevel.Info, At, "a");
        ring.Lost(ring.Take("w-1")!);

        var batch = ring.Take("w-2")!;

        Assert.Empty(batch.Lines);
        Assert.Equal(1, batch.Dropped);
    }

    [Fact]
    public void TheDefaultsAreSmall()
    {
        Assert.Equal(200, WristLogLimits.RingLines);
        Assert.Equal(32 * 1024, WristLogLimits.RingBytes);
        Assert.Equal(1000, WristLogLimits.LineChars);
        Assert.Equal(100, WristLogLimits.BatchLines);
        Assert.Equal(24 * 1024, WristLogLimits.BatchBytes);
    }

    [Fact]
    public void ItSaysNothingOfWhatItHolds()
    {
        var ring = new WristLogRing();
        ring.Add(WristLevel.Info, At, "KEYS route Watch: None (seen 1)");

        Assert.DoesNotContain("KEYS", ring.ToString(), StringComparison.Ordinal);
    }
}
