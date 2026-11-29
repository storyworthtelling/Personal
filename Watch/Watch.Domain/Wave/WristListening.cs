namespace Watch.Domain.Wave;

/// <summary>
/// Listening counted for what the watch itself played (A18, W-6.1.8; P14 C3), as Score's recorder counts the phone's: each
/// track played here is one play with a launch signal (a queue is an album launch, as C2 counts a queue start on the phone),
/// a replay when it finished earlier in the same sitting, and one outcome, completed (run off the end, or nine tenths in) or
/// skipped (left before a fifth). Episodes are not counted, and a play handed to the phone is dropped uncounted (the phone
/// counts it, C2's <c>ListeningOnce</c>). A sitting runs while plays follow each other within <see cref="SittingGap"/>.
/// Memory only. Driven from the player's thread.
/// </summary>
public sealed class WristListening
{
    /// <summary>Score's own: past this fraction a play is completed.</summary>
    public const double CompletionFraction = 0.9;

    /// <summary>Score's own: before this fraction, leaving a play is a skip.</summary>
    public const double SkipFraction = 0.2;

    /// <summary>Score's own: this close to the end is the end.</summary>
    public static readonly TimeSpan EndWindow = TimeSpan.FromSeconds(2);

    /// <summary>A pause longer than this begins a new sitting.</summary>
    public static readonly TimeSpan SittingGap = TimeSpan.FromMinutes(30);

    private readonly Func<string> newSitting;
    private readonly HashSet<string> finished = new(StringComparer.Ordinal);
    private readonly List<WaveHeard> unsaid = [];
    private string? item;
    private TimeSpan length;
    private TimeSpan reached;
    private bool wasFinished;
    private string? sitting;
    private DateTimeOffset lastSeen = DateTimeOffset.MinValue;

    public WristListening(Func<string> newSitting)
    {
        this.newSitting = newSitting;
    }

    /// <summary>A play began on the watch. One still open is left first, as it stood.</summary>
    public void Began(string item, TimeSpan length, DateTimeOffset at)
    {
        if (this.item is not null)
        {
            unsaid.AddRange(Close(at, null, ended: false));
        }
        if (sitting is null || at - lastSeen > SittingGap)
        {
            sitting = newSitting();
            finished.Clear();
        }
        this.item = item;
        this.length = length;
        reached = TimeSpan.Zero;
        wasFinished = finished.Contains(item);
        lastSeen = at;
    }

    /// <summary>Where the play is now.</summary>
    public void At(TimeSpan position, DateTimeOffset at)
    {
        if (item is null)
        {
            return;
        }
        reached = position > TimeSpan.Zero ? position : TimeSpan.Zero;
        lastSeen = at;
    }

    /// <summary>The play ended (<paramref name="ended"/>: ran off the end) or was left: what it comes to.</summary>
    public IReadOnlyList<WaveHeard> Left(DateTimeOffset at, TimeZoneInfo zone, bool ended = false)
    {
        var heard = new List<WaveHeard>(unsaid);
        unsaid.Clear();
        if (item is not null)
        {
            heard.AddRange(Close(at, zone, ended));
        }
        return heard;
    }

    /// <summary>The play was handed to the phone, which counts it from here: nothing is counted on the watch.</summary>
    public void Drop()
    {
        item = null;
    }

    // One play's signals, as Score's SignalDeriver reads a play: the launch, a replay, then completed or skipped.
    private List<WaveHeard> Close(DateTimeOffset at, TimeZoneInfo? zone, bool ended)
    {
        var track = item!;
        item = null;
        lastSeen = at;
        if (!WaveIds.IsTrack(track))
        {
            return [];
        }

        var hour = TimeZoneInfo.ConvertTime(at, zone ?? TimeZoneInfo.Local).Hour;
        WaveHeard Heard(WaveSignal signal) => new(track, signal, hour, sitting!, at);
        var heard = new List<WaveHeard> { Heard(WaveSignal.FromAlbum) };
        if (wasFinished && reached > TimeSpan.Zero)
        {
            heard.Add(Heard(WaveSignal.Replayed));
        }

        var fraction = length > TimeSpan.Zero ? reached / length : 0;
        var reachedEnd = ended || (length > TimeSpan.Zero && reached >= length - EndWindow);
        if (reachedEnd || fraction >= CompletionFraction)
        {
            heard.Add(Heard(WaveSignal.Completed));
            finished.Add(track);
        }
        else if (length > TimeSpan.Zero && fraction < SkipFraction)
        {
            heard.Add(Heard(WaveSignal.Skipped));
        }
        return heard;
    }
}

/// <summary>
/// What the watch heard, waiting to be told to Score (<see cref="WaveSignals"/>), in memory only: a batch keeps its name until
/// Score says it kept it, so a batch sent again is the same batch (C2's <c>ListeningOnce</c> holds it once). At most
/// <see cref="Most"/> wait; past that the oldest go.
/// </summary>
public sealed class SignalBatches
{
    public const int Most = 500;

    private readonly object gate = new();
    private readonly Func<string> newId;
    private readonly Queue<WaveHeard> waiting = new();
    private WaveSignals? sent;

    public SignalBatches(Func<string> newId)
    {
        this.newId = newId;
    }

    public void Add(IEnumerable<WaveHeard> heard)
    {
        lock (gate)
        {
            foreach (var entry in heard)
            {
                waiting.Enqueue(entry);
            }
            var room = Most - (sent?.Heard.Count ?? 0);
            while (waiting.Count > Math.Max(room, 0))
            {
                waiting.Dequeue();
            }
        }
    }

    /// <summary>The batch to send, or null when nothing waits.</summary>
    public WaveSignals? Next()
    {
        lock (gate)
        {
            if (sent is null && waiting.Count > 0)
            {
                var batch = new List<WaveHeard>();
                while (batch.Count < WaveLimits.Signals && waiting.TryDequeue(out var entry))
                {
                    batch.Add(entry);
                }
                sent = new WaveSignals(newId(), batch);
            }
            return sent;
        }
    }

    /// <summary>Score kept the batch: it goes.</summary>
    public void Kept(SignalsKept kept)
    {
        lock (gate)
        {
            if (sent is not null && string.Equals(sent.Id, kept.Id, StringComparison.Ordinal))
            {
                sent = null;
            }
        }
    }

    public int Waiting
    {
        get
        {
            lock (gate)
            {
                return waiting.Count + (sent?.Heard.Count ?? 0);
            }
        }
    }
}
