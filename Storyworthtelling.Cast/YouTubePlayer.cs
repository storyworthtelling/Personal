namespace Storyworthtelling.Cast;

/// <summary>YouTube's player on a speaker, as YouTube knows it.</summary>
/// <param name="Music">YouTube Music's, rather than YouTube's own.</param>
public sealed record YouTubeScreen(string Id, bool Music);

/// <summary>A speaker that can have YouTube's player on it.</summary>
public interface IYouTubeSpeaker
{
    /// <summary>What whatever is on the speaker says it is playing. YouTube's says the song's id for its address.</summary>
    CastStatus Status { get; }

    bool ShowsYouTube { get; }

    event Action? StatusChanged;

    /// <summary>Opens YouTube's player unless it is open, and says which screen it is. Null when something newer was asked for.</summary>
    Task<YouTubeScreen?> OpenYouTubeAsync(CancellationToken cancellation);

    void Resume();

    void Pause();

    void Seek(TimeSpan at);
}

/// <summary>
/// YouTube's own player on a speaker, as one more <see cref="ICastPlayer"/>. It may play a song under another id than the one
/// asked for (its video's, or an ad's first), go quiet between two, or carry on with songs of its own after the last; what it
/// says is put right here, so whoever plays the queue needn't know.
/// </summary>
public sealed class YouTubePlayer : ICastPlayer
{
    private static readonly TimeSpan AtTheEnd = TimeSpan.FromSeconds(1.5);

    private readonly IYouTubeSpeaker speaker;
    private readonly IYouTubeQueue queue;
    private readonly TimeSpan quietFor;
    private readonly Lock gate = new();
    private List<CastSong> held = [];
    private int at;
    private int first;           // the one its queue on the speaker begins with
    private string? before;      // on the speaker when these were asked for
    private bool starting;       // and none of them heard yet
    private string? stranger;    // the id of another's that stands for the song in hand
    private bool over;
    private YouTubeScreen? screen;
    private int asked;

    /// <param name="quietFor">How long it may be quiet between two songs before it is taken to be stuck.</param>
    public YouTubePlayer(IYouTubeSpeaker speaker, IYouTubeQueue queue, TimeSpan quietFor)
    {
        this.speaker = speaker;
        this.queue = queue;
        this.quietFor = quietFor;
        speaker.StatusChanged += Hear;
    }

    public CastStatus Status { get; private set; } = CastStatus.Nothing;

    public event Action? StatusChanged;

    /// <summary>The address of a YouTube song in a queue, where the same one may come twice.</summary>
    public static string Address(int place, string id) => $"{place}:{id}";

    private static string Id(CastSong song) => song.Address[(song.Address.IndexOf(':') + 1)..];

    public Task PlayAsync(IReadOnlyList<CastSong> songs, TimeSpan from, CancellationToken cancellation = default) =>
        StartAsync(songs, 0, from, cancellation);

    private async Task StartAsync(IReadOnlyList<CastSong> songs, int start, TimeSpan from, CancellationToken cancellation)
    {
        int mine;
        lock (gate)
        {
            mine = ++asked;
            held = [.. songs];
            (at, first) = (start, start);
            before = speaker.ShowsYouTube ? speaker.Status.Address : null;
            (starting, over, stranger) = (true, false, null);
            Status = CastStatus.Nothing;
        }

        if (await speaker.OpenYouTubeAsync(cancellation) is { } opened && mine == Volatile.Read(ref asked))
        {
            screen = opened;
            List<string> ids;
            lock (gate)
            {
                ids = held[first..Reach()].ConvertAll(Id);
            }

            await queue.SetAsync(opened, ids, from, cancellation);
        }
    }

    public Task FollowWithAsync(IReadOnlyList<CastSong> songs, CancellationToken cancellation = default)
    {
        List<string> removed;
        List<string> added;
        lock (gate)
        {
            var was = held[(at + 1)..Reach()].ConvertAll(Id);
            held = [.. held.Take(at + 1), .. songs];
            var now = held[(at + 1)..Reach()].ConvertAll(Id);
            var same = was.Zip(now).TakeWhile(pair => pair.First == pair.Second).Count();
            (removed, added) = (was[same..], now[same..]);
        }

        return ChangeAsync(removed, added, cancellation);
    }

    public Task AddAsync(IReadOnlyList<CastSong> songs, CancellationToken cancellation = default)
    {
        List<string> added;
        lock (gate)
        {
            var was = Reach();
            held.AddRange(songs);
            added = held[was..Reach()].ConvertAll(Id);
        }

        return ChangeAsync([], added, cancellation);
    }

    public void Resume()
    {
        if (speaker.ShowsYouTube)
        {
            speaker.Resume();
        }
    }

    public void Pause()
    {
        if (speaker.ShowsYouTube)
        {
            speaker.Pause();
        }
    }

    public void Seek(TimeSpan to)
    {
        if (speaker.ShowsYouTube)
        {
            speaker.Seek(to);
        }
    }

    public async void Jump(int songs)
    {
        List<CastSong> all;
        int to;
        lock (gate)
        {
            if (held.Count == 0)
            {
                return;
            }

            (all, to) = ([.. held], Math.Clamp(at + songs, 0, held.Count - 1));
        }

        try
        {
            await StartAsync(all, to, TimeSpan.Zero, default);
        }
        catch (Exception e) when (e is not OutOfMemoryException)
        {
            Say(CastStatus.Nothing with { Why = IdleReason.Error, Address = all[to].Address });
        }
    }

    private Task ChangeAsync(IReadOnlyList<string> removed, IReadOnlyList<string> added, CancellationToken cancellation) =>
        screen is { } open && removed.Count + added.Count > 0 ? queue.ChangeAsync(open, removed, added, cancellation) : Task.CompletedTask;

    private void Hear()
    {
        CastStatus say;
        var stop = false;
        int mine;
        lock (gate)
        {
            var said = speaker.Status;
            if (!speaker.ShowsYouTube)
            {
                if (Status == CastStatus.Nothing)
                {
                    return;
                }

                say = CastStatus.Nothing;
            }
            else if (held.Count == 0 || over || said.Address is not { } id || IsFromBefore(said, id))
            {
                return;
            }
            else
            {
                var was = at;
                var last = !Place(id);
                starting = false;
                last |= at == Reach() - 1 && IsDone(said);
                if (last)
                {
                    over = true;
                    stop = said.State is CastState.Playing or CastState.Buffering;
                    say = Status with { State = CastState.Idle, Why = IdleReason.Finished, MoreComing = false, Address = held[was].Address, At = said.At };
                }
                else
                {
                    say = said with { Address = held[at].Address };
                    if (said is { State: CastState.Idle, Why: not (IdleReason.Cancelled or IdleReason.Error) })
                    {
                        say = say with { Why = IdleReason.Finished, MoreComing = true };
                    }
                }
            }

            mine = asked;
        }

        if (stop)
        {
            speaker.Pause();
        }

        Say(say);
        if (say.MoreComing)
        {
            _ = WaitForMoreAsync(say, mine);
        }
    }

    // While a new queue is on its way the speaker still speaks of the last one, and says that it stopped.
    private bool IsFromBefore(CastStatus said, string id) =>
        starting && (said.State == CastState.Idle || (id == before && id != Id(held[at])));

    // How far into these the speaker's own queue goes. It has no song twice, so it stops short of one come round again, and
    // whoever plays the queue then sends the rest afresh.
    private int Reach()
    {
        var ids = new HashSet<string>();
        var to = first;
        while (to < held.Count && ids.Add(Id(held[to])))
        {
            to++;
        }

        return to;
    }

    private static bool IsDone(CastStatus said) =>
        said is { State: CastState.Idle, Why: not (IdleReason.Cancelled or IdleReason.Error) }
        || (said is { State: CastState.Paused, Duration: { } length } && said.Position >= length - AtTheEnd);

    // Puts the song with this id in hand. False when it is none of these and the last of them has played.
    private bool Place(string id)
    {
        if (id == Id(held[at]) || id == stranger)
        {
            return true;
        }

        var found = held.FindIndex(at, song => Id(song) == id);
        found = found >= 0 ? found : held.FindLastIndex(at, song => Id(song) == id);
        if (found >= 0)
        {
            (at, stranger) = (found, null);
            return true;
        }

        if (!starting)
        {
            if (at + 1 >= Reach())
            {
                return false;
            }

            at++;
        }

        stranger = id;
        return true;
    }

    private async Task WaitForMoreAsync(CastStatus quiet, int mine)
    {
        await Task.Delay(quietFor);
        if (mine == Volatile.Read(ref asked) && Status == quiet)
        {
            Say(quiet with { MoreComing = false });
        }
    }

    private void Say(CastStatus status)
    {
        Status = status;
        StatusChanged?.Invoke();
    }
}
