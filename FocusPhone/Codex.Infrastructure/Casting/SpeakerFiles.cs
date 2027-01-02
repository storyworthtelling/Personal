using Codex.Domain.Music;
using Storyworthtelling.Cast;

namespace Codex.Infrastructure.Casting;

/// <summary>
/// Songs and episodes played on a speaker, where <see cref="MixedEngine"/> has the phone's own player. The
/// speaker holds the next stretch of the queue and goes on by itself, so the songs run together and it can be told "next" or
/// "pause" out loud. Main thread only.
///
/// <para>A tap comes as several asks (open this, play, go to there), so what they add up to is sent once they are all in.</para>
/// </summary>
public sealed class SpeakerFiles : IFileRun
{
    /// <summary>How many songs the speaker holds at once, and how few it may be down to before it is given more.</summary>
    private const int Held = 25;
    private const int Few = 5;

    // What the speaker says for a moment after being told something may be from before it heard.
    private static readonly TimeSpan Settling = TimeSpan.FromSeconds(2);

    private readonly ICastPlayer player;
    private readonly Func<int, CastSong> song;
    private readonly Action<TimeSpan, Action> later;
    private readonly TimeProvider clock;
    private readonly Action<string> log;
    private readonly List<(CastSong Song, int Place)> sent = [];
    private IReadOnlyList<int> places = [];
    private int current = -1;      // in what was sent
    private double start;          // seconds into the first of the places
    private bool pending;          // opened, and not sent
    private bool sending;          // a look at what is pending is on its way
    private bool loading;
    private bool wanted;           // playing, as far as anyone here has asked
    private bool over;
    private int version;
    private DateTimeOffset toldAt;

    /// <param name="song">The song at a place, with an address of its own each time it is asked for.</param>
    /// <param name="later">Runs an act on the main thread after a wait, which may be none, and never at once.</param>
    /// <param name="log">One line for what went wrong, never a song.</param>
    public SpeakerFiles(ICastPlayer player, Func<int, CastSong> song, Action<TimeSpan, Action> later, TimeProvider clock, Action<string> log)
    {
        this.player = player;
        this.song = song;
        this.later = later;
        this.clock = clock;
        this.log = log;
        player.StatusChanged += () => later(TimeSpan.Zero, Heard);
    }

    public event Action<int>? Moved;

    public event Action? Ended;

    public event Action? Failed;

    public event Action? StateChanged;

    public event Action? TakenAway;

    public event Action? GivenBack;

    public StreamEngineState State =>
        loading || (pending && wanted) ? StreamEngineState.Loading
        : pending || over || sent.Count == 0 ? StreamEngineState.Paused
        : !IsHeard ? wanted ? StreamEngineState.Loading : StreamEngineState.Paused
        : player.Status.State switch
        {
            CastState.Playing => StreamEngineState.Playing,
            CastState.Buffering => StreamEngineState.Loading,
            CastState.Idle when player.Status.MoreComing => StreamEngineState.Loading,
            _ => StreamEngineState.Paused,
        };

    public double PositionSeconds => pending || loading || !IsHeard
        ? start
        : Math.Max(0, (player.Status.PositionAt(clock.GetUtcNow()) - sent[current].Song.From).TotalSeconds);

    public double? DurationSeconds => pending || loading || !IsHeard
        ? null
        : (sent[current].Song.Length ?? player.Status.Duration - sent[current].Song.From)?.TotalSeconds;

    public bool HasSong => places.Count > 0;

    public bool OnLast => places.Count > 0 && (IsHeard ? sent[current].Place : places[0]) == places[^1];

    // Whether what the speaker says is about the song in hand.
    private bool IsHeard => current >= 0 && current < sent.Count && player.Status.Address == sent[current].Song.Address;

    public void Load(IReadOnlyList<int> at)
    {
        places = at;
        start = 0;
        pending = at.Count > 0;
        over = false;
    }

    public void Play()
    {
        wanted = true;
        if (pending)
        {
            SendSoon();
        }
        else if (!loading)
        {
            Told();
            player.Resume();
        }
    }

    public void Pause()
    {
        wanted = false;
        if (!pending && !loading && sent.Count > 0)
        {
            Told();
            player.Pause();
        }
    }

    public void Seek(double seconds)
    {
        if (pending)
        {
            start = seconds;
        }
        else if (loading || !IsHeard)
        {
            // On its way up: sent again from the place asked for.
            places = Rest(current < 0 ? 0 : current);
            (start, pending) = (seconds, places.Count > 0);
            if (wanted)
            {
                SendSoon();
            }
        }
        else
        {
            player.Seek(sent[current].Song.From + TimeSpan.FromSeconds(seconds));
        }
    }

    public void Stop()
    {
        Pause();
        version++;
        places = [];
        sent.Clear();
        (current, start, pending, loading, over) = (-1, 0, false, false, false);
    }

    public void Follow(int place, IReadOnlyList<int> after)
    {
        places = [place, .. after];
        if (pending || loading || current < 0)
        {
            if (loading)
            {
                pending = true;
                SendSoon();
            }

            return;
        }

        var playing = sent[current].Song;
        sent.Clear();
        sent.Add((playing, place));
        current = 0;
        var next = Take(after);
        _ = TellAsync(() => player.FollowWithAsync(next), () =>
        {
            // It may still hold the songs from before, so all of it is sent again from here.
            (start, places) = (PositionSeconds, Rest(current));
            pending = true;
            if (wanted)
            {
                SendSoon();
            }
        });
    }

    public void HoldFocus(bool hold)
    {
    }

    // One thing plays on a speaker at a time, so there is nothing to fade under.
    public void GiveWay() => Stop();

    public void Release() => Stop();

    private void SendSoon()
    {
        if (!sending)
        {
            sending = true;
            later(TimeSpan.Zero, Send);
        }
    }

    private void Send()
    {
        sending = false;
        if (!pending || !wanted)
        {
            return;
        }

        pending = false;
        Told();
        if (start == 0 && !loading && IsHeard && player.Status.State != CastState.Idle && At(places) is { } at)
        {
            if (at != current)
            {
                player.Jump(at - current);
                current = at;
            }
            else
            {
                player.Seek(sent[at].Song.From);
            }

            player.Resume();
            return;
        }

        loading = true;
        var mine = ++version;
        sent.Clear();
        current = 0;
        var songs = Take(places);
        var from = TimeSpan.FromSeconds(start);
        _ = LoadAsync(songs, from, mine);
    }

    // Where in what the speaker holds these songs are, when it goes on with just them.
    private int? At(IReadOnlyList<int> wantedPlaces)
    {
        var at = sent.FindIndex(one => one.Place == wantedPlaces[0]);
        return at >= 0 && sent.Skip(at).Select(one => one.Place).SequenceEqual(wantedPlaces.Take(sent.Count - at)) ? at : null;
    }

    private List<CastSong> Take(IEnumerable<int> from)
    {
        var songs = from.Take(Held).Select(place => (Song: song(place), place)).ToList();
        sent.AddRange(songs);
        return [.. songs.Select(one => one.Song)];
    }

    private async Task LoadAsync(IReadOnlyList<CastSong> songs, TimeSpan from, int mine)
    {
        Exception? no = null;
        try
        {
            await player.PlayAsync(songs, from);
        }
        catch (Exception e)
        {
            no = e;
        }

        later(TimeSpan.Zero, () =>
        {
            if (mine != version)
            {
                return;
            }

            loading = false;
            if (no is not null)
            {
                log($"SPEAKER wouldn’t load: {Word(no)}"); // not copy: a log line
                Failed?.Invoke();
            }
            else if (!wanted)
            {
                Told();
                player.Pause();
            }
            else
            {
                Told();
                Heard();
            }
        });
    }

    private async Task TellAsync(Func<Task> tell, Action otherwise)
    {
        var mine = version;
        try
        {
            await tell();
        }
        catch (Exception e)
        {
            later(TimeSpan.Zero, () =>
            {
                if (mine == version)
                {
                    otherwise();
                    log($"SPEAKER wouldn’t take the next songs: {Word(e)}"); // not copy: a log line
                }
            });
        }
    }

    private static string Word(Exception e) => e switch
    {
        CastRefusedException no => no.Word,
        HttpRequestException { StatusCode: { } code } => $"HTTP {(int)code}",
        _ => e.GetType().Name,
    };

    private void Heard()
    {
        if (pending || loading || sent.Count == 0 || over)
        {
            return;
        }

        var status = player.Status;
        var at = sent.FindIndex(one => one.Song.Address == status.Address);
        if (at < 0)
        {
            return;
        }

        if (at != current && !Settles)
        {
            current = at;
            Moved?.Invoke(sent[at].Place);
            if (pending || loading || sent.Count == 0)
            {
                return; // whoever heard that had other plans
            }
        }

        TopUp();
        if (status is { State: CastState.Idle, MoreComing: false })
        {
            Stopped(status.Why);
        }
        else if (Settles)
        {
            later(Settling, Heard); // what it says then is its own
        }
        else if (status.State == CastState.Paused && wanted)
        {
            wanted = false;
            TakenAway?.Invoke();
        }
        else if (status.State == CastState.Playing && !wanted)
        {
            wanted = true;
            GivenBack?.Invoke();
        }

        StateChanged?.Invoke();
    }

    private void Stopped(IdleReason why)
    {
        switch (why)
        {
            case IdleReason.Finished when Rest(current + 1) is { Count: > 0 } rest:
                Load(rest);
                SendSoon();
                Moved?.Invoke(rest[0]);
                break;
            case IdleReason.Finished:
                over = true;
                Ended?.Invoke();
                break;
            case IdleReason.Error:
                over = true;
                Failed?.Invoke();
                break;
            case IdleReason.Cancelled when wanted:
                // Told to stop out loud: it waits here, where it was.
                start = PositionSeconds;
                places = Rest(current);
                pending = true;
                wanted = false;
                TakenAway?.Invoke();
                break;
        }
    }

    private void TopUp()
    {
        if (sent.Count - current > Few || sent.Count == 0)
        {
            return;
        }

        var last = sent[^1].Place;
        var more = places.SkipWhile(place => place != last).Skip(1).ToList();
        if (more.Count > 0)
        {
            var next = Take(more);
            // It plays what it has, and when that runs out the rest is sent afresh.
            _ = TellAsync(() => player.AddAsync(next), () => sent.RemoveAll(one => next.Contains(one.Song)));
        }
    }

    // The places from one of those sent on.
    private IReadOnlyList<int> Rest(int from) =>
        from < sent.Count ? [.. places.SkipWhile(place => place != sent[from].Place)]
        : sent.Count > 0 ? [.. places.SkipWhile(place => place != sent[^1].Place).Skip(1)]
        : [];

    private bool Settles => clock.GetUtcNow() - toldAt < Settling;

    private void Told() => toldAt = clock.GetUtcNow();
}
