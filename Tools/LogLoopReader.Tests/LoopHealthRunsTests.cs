using System.Globalization;
using Storyworthtelling.Diagnostics;

namespace LogLoopReader.Tests;

/// <summary>
/// A batch's header says when its segments were sealed, not when their lines were written; and a worker's runs can
/// overlap. Every batch, name and time here is invented.
/// </summary>
public class LoopHealthRunsTests
{
    private static readonly DateTimeOffset FirstLine = new(2026, 12, 16, 0, 0, 0, TimeSpan.Zero);

    private static string Line(DateTimeOffset when, string source, string message) =>
        "[" + when.ToString("yyyy-MM-dd'T'HH:mm:ss.fffzzz", CultureInfo.InvariantCulture) + $"] INFO {source} — {message}\n\n";

    private static LogBatch Sealed(string app, DateTimeOffset firstSealed, DateTimeOffset lastSealed, params string[] segments) => new(
        new LogBatchHeader(LogBatch.CurrentSchema, app, "a1b2c3d4e5f6", "owner", "1.0.42", 200042, LogKey.Epoch,
            firstSealed, lastSealed, segments.Select((_, i) => (long)i + 1).ToList()),
        segments.Select((text, i) => new LogBatchPart(i + 1, "diagnostic.log", text)).ToList());

    private static string EverySyncFrom(DateTimeOffset from, DateTimeOffset to)
    {
        var text = new System.Text.StringBuilder();
        for (var when = from; when <= to; when = when.AddMinutes(30))
        {
            text.Append(Line(when, "Worker", "WORKER EmailSyncWorker started"));
            text.Append(Line(when.AddMinutes(1), "Worker", "WORKER EmailSyncWorker finished: Success in 60.00 s"));
        }
        return text.ToString();
    }

    [Fact]
    public void ABatchSealedDaysAfterItsFirstLinesKeepsThoseLines()
    {
        // Three segments filled from the 16th and all sealed on the 19th: the header knows only the 19th.
        var sealedOn = new DateTimeOffset(2026, 12, 19, 18, 0, 0, TimeSpan.Zero);
        var batch = Sealed("post", sealedOn, sealedOn.AddHours(2),
            EverySyncFrom(FirstLine, FirstLine.AddDays(1).AddMinutes(-30)),
            EverySyncFrom(FirstLine.AddDays(1), FirstLine.AddDays(2).AddMinutes(-30)),
            EverySyncFrom(FirstLine.AddDays(2), sealedOn.AddMinutes(-30)));

        var health = LoopHealth.From([batch]);

        Assert.DoesNotContain(health.MissedWorkers, m => m.Worker == "EmailSyncWorker");
    }

    [Fact]
    public void ADigestGroupKeepsTheTimeOfALineWrittenDaysBeforeItsSeal()
    {
        var sealedOn = new DateTimeOffset(2026, 12, 19, 18, 0, 0, TimeSpan.Zero);
        var batch = Sealed("post", sealedOn, sealedOn.AddHours(2), Line(FirstLine, "Sync", "sync failed").Replace("INFO", "WARN"));

        Assert.Equal(FirstLine, Assert.Single(Digest.Build([batch])).FirstSeen);
    }

    [Fact]
    public void AStampLongBeforeItsBatchOrAfterItWasSealedIsStillNotBelieved()
    {
        var header = Sealed("post", new DateTimeOffset(2026, 12, 19, 18, 0, 0, TimeSpan.Zero), new DateTimeOffset(2026, 12, 19, 20, 0, 0, TimeSpan.Zero), string.Empty).Header;

        // A clock reset to the epoch, and a line stamped after its segment was sealed: neither is this batch's.
        Assert.Null(EntryTime.Read("1970-01-01T00:00:05.000+00:00", header));
        Assert.Null(EntryTime.Read("2027-03-01T09:00:00.000+00:00", header));
        // Lines a few days older than the seal are the batch's own.
        Assert.Equal(FirstLine, EntryTime.Read("2026-12-16T00:00:00.000+00:00", header));
    }

    [Fact]
    public void TwoOverlappingRunsThatBothFinishLeaveNothingUnfinished()
    {
        // A one-shot starts while the periodic run is still going; each says how it ended.
        var at = new DateTimeOffset(2026, 12, 18, 9, 0, 0, TimeSpan.Zero);
        var lines =
            Line(at, "Worker", "WORKER RefreshWorker started") +
            Line(at.AddSeconds(20), "Worker", "WORKER RefreshWorker started") +
            Line(at.AddSeconds(50), "Worker", "WORKER RefreshWorker finished: Success in 30.00 s") +
            Line(at.AddSeconds(70), "Worker", "WORKER RefreshWorker finished: Success in 70.00 s");

        var health = LoopHealth.From([Sealed("index", at, at.AddHours(1), lines)]);

        Assert.Empty(health.Unfinished);
    }

    [Fact]
    public void ARunCutByARestartIsUnfinished()
    {
        var at = new DateTimeOffset(2026, 12, 18, 9, 0, 0, TimeSpan.Zero);
        var lines =
            Line(at, "Worker", "WORKER RefreshWorker started") +
            Line(at.AddMinutes(2), "Launch", "LAUNCH Index 1.0.42 (200042) on Android 16 (API 36)") +
            Line(at.AddMinutes(3), "Worker", "WORKER RefreshWorker started") +
            Line(at.AddMinutes(4), "Worker", "WORKER RefreshWorker finished: Success in 60.00 s");

        var health = LoopHealth.From([Sealed("index", at, at.AddHours(1), lines)]);

        var unfinished = Assert.Single(health.Unfinished);
        Assert.Equal(("index", "RefreshWorker", 1), (unfinished.App, unfinished.Worker, unfinished.Count));
    }

    // The worker that seals and uploads the batch is still running when its own lines end, every time: a run that
    // started within WorkManager's cap of the last line may simply not have finished yet, and is not named.
    [Fact]
    public void ARunStartedJustBeforeTheLinesEndIsNotNamed()
    {
        var at = new DateTimeOffset(2026, 12, 18, 9, 0, 0, TimeSpan.Zero);
        var lines =
            Line(at, "Worker", "WORKER LoopUploadWorker started") +
            Line(at.AddMinutes(1), "Upload", "LOG UPLOAD sealing");

        var health = LoopHealth.From([Sealed("score", at, at.AddMinutes(1), lines)]);

        Assert.Empty(health.Unfinished);
    }

    [Fact]
    public void ARunStillOpenLongAfterItStartedWhenTheLinesEndIsUnfinished()
    {
        var at = new DateTimeOffset(2026, 12, 18, 9, 0, 0, TimeSpan.Zero);
        var lines =
            Line(at, "Worker", "WORKER RefreshWorker started") +
            Line(at.AddMinutes(1), "Worker", "WORKER RefreshWorker finished: Success in 60.00 s") +
            Line(at.AddMinutes(5), "Worker", "WORKER RefreshWorker started") +
            Line(at.AddHours(3), "Vault", "VAULT shared restore: Loaded");

        var health = LoopHealth.From([Sealed("index", at, at.AddHours(3), lines)]);

        Assert.Equal(1, Assert.Single(health.Unfinished).Count);
    }
}
