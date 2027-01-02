using System.Text.RegularExpressions;
using Storyworthtelling.Diagnostics;

namespace LogLoopReader;

/// <summary>A worker that should have run on a phone and did not, over a stretch of the week's logs.</summary>
public sealed record MissedWorker(string App, string Phone, string Worker, int MissedRuns, DateTimeOffset From, DateTimeOffset To);

/// <summary>Runs of a worker that started and never said how they ended: killed at the cap, or the process died.</summary>
public sealed record UnfinishedRuns(string App, string Phone, string Worker, int Count);

/// <summary>A <c>DROPPED</c> line: segments the phone's outbox let go before they could be uploaded.</summary>
public sealed record DroppedSegments(string App, string Phone, string Line);

/// <summary>
/// What the week's logs say about the loop itself rather than about the apps (audit 08 §2, §5, §34): segments dropped on
/// the phone and a worker that stopped. Each is invisible as a group,
/// because what it means is that lines are missing.
/// </summary>
public sealed partial record LoopHealth(
    IReadOnlyList<DroppedSegments> Dropped,
    IReadOnlyList<MissedWorker> MissedWorkers)
{
    /// <summary>
    /// Runs whose start was never matched by a finish, throw, stop or skip before the process launched again or the
    /// week's lines ended. Runs of one worker may overlap, so they are counted, not flagged.
    /// </summary>
    public IReadOnlyList<UnfinishedRuns> Unfinished { get; init; } = [];

    /// <summary>
    /// Each app's workers and how often each is scheduled, read from their <c>PeriodicWorkRequest</c>s (Foreword's
    /// delivery chains itself daily). A worker with a network constraint can slip while offline; the cadence check
    /// allows one extra period before it counts a gap.
    /// </summary>
    public static readonly IReadOnlyDictionary<string, IReadOnlyList<(string Worker, TimeSpan Every)>> ExpectedWorkers =
        new Dictionary<string, IReadOnlyList<(string Worker, TimeSpan Every)>>
        {
            ["flyleaf"] = [("UpdateWorker", TimeSpan.FromHours(6)), ("LoopUploadWorker", TimeSpan.FromDays(1))],
            ["score"] =
            [
                ("ScoreUpdateWorker", TimeSpan.FromDays(1)), ("FridayPicksWorker", TimeSpan.FromDays(1)),
                ("MusicScanWorker", TimeSpan.FromDays(1)), ("TempoWorker", TimeSpan.FromDays(1)), ("LoopUploadWorker", TimeSpan.FromDays(1)),
            ],
            ["post"] = [("EmailSyncWorker", TimeSpan.FromMinutes(30)), ("LogUploadWorker", TimeSpan.FromDays(1))],
            ["plate"] = [("LoopUploadWorker", TimeSpan.FromDays(1))],
            ["pulp"] = [("CalendarSyncWorker", TimeSpan.FromDays(1)), ("WeeklyRefreshWorker", TimeSpan.FromDays(1)), ("LoopUploadWorker", TimeSpan.FromDays(1))],
            ["constitution"] =
            [
                ("BodySyncWorker", TimeSpan.FromHours(12)), ("ReadBackWorker", TimeSpan.FromDays(1)),
                ("WorkoutWeekWorker", TimeSpan.FromDays(1)), ("MealWeekWorker", TimeSpan.FromHours(1)),
                ("DigestWorker", TimeSpan.FromHours(1)), ("LoopUploadWorker", TimeSpan.FromDays(1)),
            ],
            ["hardcover"] = [("PolicyWorker", TimeSpan.FromHours(6)), ("UpdateWorker", TimeSpan.FromHours(6)), ("LoopUploadWorker", TimeSpan.FromDays(1))],
            ["binding"] = [("LoopUploadWorker", TimeSpan.FromDays(1))],
            ["index"] = [("RefreshWorker", TimeSpan.FromDays(1)), ("WorksheetDeliveryWorker", TimeSpan.FromDays(1))],
            ["folio"] = [("PipelineWorker", TimeSpan.FromMinutes(15))],
            ["foreword"] = [("DeliveryWorker", TimeSpan.FromDays(1))],
        };

    /// <summary>WorkManager stops a run at ten minutes; past this, a run with no end line did not end.</summary>
    public static readonly TimeSpan LongestRun = TimeSpan.FromMinutes(20);

    public static LoopHealth From(IReadOnlyList<LogBatch> batches)
    {
        var dropped = new List<DroppedSegments>();
        var runs = new Dictionary<(string App, string Phone, string Worker), List<DateTimeOffset>>();
        var spans = new Dictionary<(string App, string Phone), (DateTimeOffset First, DateTimeOffset Last)>();
        // Runs started and not yet ended, each by its start: a one-shot can start while the periodic run is still going.
        var open = new Dictionary<(string App, string Phone, string Worker), List<DateTimeOffset?>>();
        var unfinished = new Dictionary<(string App, string Phone, string Worker), int>();

        // A restart closes every open run; the end of the lines closes only those started longer ago than a run may
        // last (the worker sealing this very batch is always still running when its lines end).
        void CloseAsUnfinished(string app, string phone, DateTimeOffset? linesEnd = null)
        {
            foreach (var key in open.Keys.Where(k => k.App == app && k.Phone == phone && open[k].Count > 0).ToList())
            {
                var cut = open[key].Count(start =>
                    linesEnd is not { } end || start is not { } begun || end - begun > LongestRun);
                if (cut > 0)
                {
                    unfinished[key] = unfinished.GetValueOrDefault(key) + cut;
                }
                open[key].Clear();
            }
        }

        // Each phone's lines in the order they were written: batches by their first seal, segments by sequence.
        var ordered = batches
            .OrderBy(b => b.Header.App, StringComparer.Ordinal).ThenBy(b => b.Header.Phone, StringComparer.Ordinal)
            .ThenBy(b => b.Header.FirstUtc).ThenBy(b => b.Header.Segments.Count == 0 ? 0 : b.Header.Segments.Min());
        foreach (var batch in ordered)
        {
            var header = batch.Header;
            var pair = (header.App, header.Phone);
            // The week is the span of the lines themselves; a header's times are when its segments were sealed, which
            // can be days after the lines (EntryTime). A batch with no stamp that reads falls back to its seal times.
            DateTimeOffset? first = null;
            DateTimeOffset? last = null;

            foreach (var part in batch.Parts.OrderBy(p => p.Sequence))
            {
                foreach (var entry in LogEntries.Parse(part.Text))
                {
                    var when = EntryTime.Read(entry.Stamp, header);
                    if (when is { } stamp)
                    {
                        first = first is { } f && f <= stamp ? f : stamp;
                        last = last is { } l && l >= stamp ? l : stamp;
                    }

                    if (entry.Level == "DROPPED")
                    {
                        dropped.Add(new DroppedSegments(header.App, header.Phone, entry.Message));
                    }
                    else if (entry.Message.StartsWith("LAUNCH", StringComparison.Ordinal))
                    {
                        // The process started again: whatever was running in the old one never said how it ended.
                        CloseAsUnfinished(header.App, header.Phone);
                    }
                    else if (entry.Source == "Worker" && WorkerLine().Match(entry.Message) is { Success: true } line)
                    {
                        var key = (header.App, header.Phone, line.Groups["worker"].Value);
                        if (line.Groups["what"].Value == "started")
                        {
                            if (when is { } started)
                            {
                                if (!runs.TryGetValue(key, out var list))
                                {
                                    runs[key] = list = [];
                                }
                                list.Add(started);
                            }
                            if (!open.TryGetValue(key, out var starts))
                            {
                                open[key] = starts = [];
                            }
                            starts.Add(when);
                        }
                        else if (open.TryGetValue(key, out var starts) && starts.Count > 0)
                        {
                            // A finish, throw, stop or skip closes one open run, the newest: an older one still open is
                            // the likelier to have died without a word.
                            starts.RemoveAt(starts.Count - 1);
                        }
                    }
                }
            }

            var batchFirst = first ?? header.FirstUtc;
            var batchLast = last ?? header.LastUtc;
            spans[pair] = spans.TryGetValue(pair, out var span)
                ? (Min(span.First, batchFirst), Max(span.Last, batchLast))
                : (batchFirst, batchLast);
        }

        // A run still open when the lines end, long after it started, never said how it ended either.
        foreach (var ((app, phone), (_, linesEnd)) in spans)
        {
            CloseAsUnfinished(app, phone, linesEnd);
        }

        var heard = spans.Keys.ToHashSet();
        // Only an app a phone sent logs for is judged; an app that sent nothing is never named.
        var missed = new List<MissedWorker>();
        foreach (var ((app, phone), (first, last)) in spans.OrderBy(s => s.Key.App, StringComparer.Ordinal).ThenBy(s => s.Key.Phone, StringComparer.Ordinal))
        {
            if (!ExpectedWorkers.TryGetValue(app, out var workers))
            {
                continue;
            }
            foreach (var (worker, every) in workers)
            {
                var seen = runs.TryGetValue((app, phone, worker), out var list) ? list : [];
                foreach (var gap in WorkerCadence.Missed(seen, every, first, last))
                {
                    missed.Add(new MissedWorker(app, phone, worker, gap.MissedRuns, gap.From, gap.To));
                }
            }
        }

        var cut = unfinished
            .OrderBy(u => u.Key.App, StringComparer.Ordinal).ThenBy(u => u.Key.Phone, StringComparer.Ordinal).ThenBy(u => u.Key.Worker, StringComparer.Ordinal)
            .Select(u => new UnfinishedRuns(u.Key.App, u.Key.Phone, u.Key.Worker, u.Value))
            .ToList();
        return new LoopHealth(dropped, missed) { Unfinished = cut };
    }

    private static DateTimeOffset Min(DateTimeOffset a, DateTimeOffset b) => a < b ? a : b;

    private static DateTimeOffset Max(DateTimeOffset a, DateTimeOffset b) => a > b ? a : b;

    [GeneratedRegex(@"^WORKER (?<worker>\S+) (?<what>started|finished|threw|stopped|skipped)\b")]
    private static partial Regex WorkerLine();
}
