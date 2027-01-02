using Codex.Domain.Music;
using Storyworthtelling.Cast;

namespace Codex.Tests.Casting;

internal sealed class TestTime : TimeProvider
{
    public DateTimeOffset Now { get; set; } = DateTimeOffset.UnixEpoch;

    public override DateTimeOffset GetUtcNow() => Now;
}

internal sealed class TestClock(List<(DateTimeOffset At, Action Act)> acts, TestTime time) : IQueueClock
{
    private int asked;

    public void In(TimeSpan wait, Action look)
    {
        var mine = ++asked;
        acts.Add((time.Now + wait, () =>
        {
            if (mine == asked)
            {
                look();
            }
        }));
    }

    public void Stop() => asked++;
}

internal sealed class FakePlayer(TestTime time) : ICastPlayer
{
    public const double Length = 20;

    private int at;
    private double position;
    private int session;

    public List<CastSong> Queue { get; } = [];

    public List<string> Played { get; } = [];

    public int Loads { get; private set; }

    public bool Refuses { get; set; }

    /// <summary>Takes what it is given and never sounds.</summary>
    public bool Silent { get; set; }

    public bool TakesMore { get; set; } = true;

    public double FileLength { get; set; } = Length;

    public string Title => Queue[at].Title;

    public CastStatus Status { get; private set; } = CastStatus.Nothing;

    public event Action? StatusChanged;

    public Task PlayAsync(IReadOnlyList<CastSong> songs, TimeSpan from, CancellationToken cancellation = default)
    {
        if (Refuses)
        {
            throw new CastRefusedException("LOAD_FAILED");
        }

        Loads++;
        if (Silent)
        {
            return Task.CompletedTask;
        }

        session++;
        Queue.Clear();
        Queue.AddRange(songs);
        Begin(0, from.TotalSeconds);
        return Task.CompletedTask;
    }

    public Task FollowWithAsync(IReadOnlyList<CastSong> songs, CancellationToken cancellation = default)
    {
        if (!TakesMore)
        {
            throw new TimeoutException();
        }

        var playing = Queue[at];
        Queue.Clear();
        Queue.AddRange([playing, .. songs]);
        at = 0;
        return Task.CompletedTask;
    }

    public Task AddAsync(IReadOnlyList<CastSong> songs, CancellationToken cancellation = default)
    {
        if (!TakesMore)
        {
            throw new TimeoutException();
        }

        Queue.AddRange(songs);
        return Task.CompletedTask;
    }

    public void Resume() => Say(CastState.Playing);

    public void Pause() => Say(CastState.Paused);

    public void Stop() => Say(CastState.Idle, IdleReason.Cancelled);

    public void Seek(TimeSpan to)
    {
        position = to.TotalSeconds;
        Say(Status.State);
    }

    public void Jump(int songs) => Begin(at + songs, 0);

    public void Pass(double seconds)
    {
        if (Status.State != CastState.Playing)
        {
            return;
        }

        position += seconds;
        var song = Queue[at];
        if (position < (song.Length is { } length ? (song.From + length).TotalSeconds : FileLength))
        {
            return;
        }

        var more = at + 1 < Queue.Count;
        Say(CastState.Idle, IdleReason.Finished, more);
        if (more)
        {
            Begin(at + 1, 0);
        }
    }

    private void Begin(int place, double from)
    {
        at = place;
        position = Queue[at].From.TotalSeconds + from;
        Played.Add(Title);
        Say(CastState.Playing);
    }

    private void Say(CastState state, IdleReason why = IdleReason.None, bool more = false)
    {
        Status = new(session, state, why, Queue.Count > 0 ? Queue[at].Address : null, TimeSpan.FromSeconds(position),
            TimeSpan.FromSeconds(FileLength), 1, more, time.Now);
        StatusChanged?.Invoke();
    }
}
