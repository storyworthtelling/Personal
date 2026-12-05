namespace Watch.Domain.Wave;

/// <summary>The phone's last report as the wrist holds it, and how long ago it was heard (by the watch's own clock).</summary>
public sealed record PhoneNow(NowPlaying? Now, TimeSpan HeardAgo, bool Heard);

/// <summary>
/// What the wrist holds of playback (P14 C3), in memory for Wave's process: the phone's last report, the two queues merged with
/// whatever the phone said (<see cref="QueueMerge"/>), and the run of reports (<see cref="WavePosition.Seq"/>), so the watch's
/// own reports follow the newest either side made. The phone's report is its own answer to the wrist's ask, so the latest one
/// heard is the phone's state, whatever its place in the run. Shared between the screen, the player and the pool, so locked.
/// </summary>
public sealed class HeldPlayback
{
    private readonly object gate = new();
    private readonly Dictionary<WaveMedium, WaveQueue> queues = new()
    {
        [WaveMedium.Music] = QueueMerge.Empty(WaveMedium.Music),
        [WaveMedium.Podcast] = QueueMerge.Empty(WaveMedium.Podcast),
    };

    private WavePosition? phone;
    private DateTimeOffset phoneAt;
    private long newest;
    private WaveSettings? settings;

    /// <summary>The phone's report: held as the phone's state. A report naming the watch as the player is not the phone's and is left.</summary>
    public bool Heard(WavePosition report, DateTimeOffset now)
    {
        if (report.Now is { Player: WaveSide.Watch })
        {
            return false;
        }
        lock (gate)
        {
            phone = report;
            phoneAt = now;
            newest = Math.Max(newest, report.Seq);
            return true;
        }
    }

    public PhoneNow Phone(DateTimeOffset now)
    {
        lock (gate)
        {
            return phone is null ? new PhoneNow(null, TimeSpan.Zero, false) : new PhoneNow(phone.Now, now - phoneAt, true);
        }
    }

    /// <summary>The watch's own report of <paramref name="watch"/>: one past the newest of the run.</summary>
    public WavePosition Report(NowPlaying? watch, DateTimeOffset now)
    {
        lock (gate)
        {
            newest++;
            return new WavePosition(watch, newest, now);
        }
    }

    /// <summary>A queue heard from the phone, merged with the one held; the merged one.</summary>
    public WaveQueue Heard(WaveQueue queue)
    {
        lock (gate)
        {
            return queues[queue.Medium] = QueueMerge.Merge(queues[queue.Medium], queue);
        }
    }

    public WaveQueue Queue(WaveMedium medium)
    {
        lock (gate)
        {
            return queues[medium];
        }
    }

    /// <summary>A resume point taken on the watch (no new revision); the queue with it.</summary>
    public WaveQueue Resumed(WaveMedium medium, string item, TimeSpan position, DateTimeOffset at)
    {
        lock (gate)
        {
            return queues[medium] = QueueMerge.Resumed(queues[medium], item, position, at);
        }
    }

    /// <summary>The phone's playback settings (<c>wave/settings</c>), or null before any are heard.</summary>
    public WaveSettings? Settings
    {
        get
        {
            lock (gate)
            {
                return settings;
            }
        }
        set
        {
            lock (gate)
            {
                settings = value;
            }
        }
    }

    /// <summary>The wrist's own edit (<see cref="QueueEdits"/>), merged with the one held as any queue is; the merged one.</summary>
    public WaveQueue Edited(WaveQueue edit) => Heard(edit);

    public override string ToString() => "HeldPlayback { [what plays, and the queues] }";
}
