using Codex.Domain.Music;
using Codex.Infrastructure.Casting;
using Storyworthtelling.Cast;
using Xunit;

namespace Codex.Tests.Casting;

/// <summary>
/// A queue played through on a made-up speaker, second by second. Every song is twenty seconds, and the speaker goes on by
/// itself, as a real one does.
/// </summary>
public class SpeakerFilesTests
{
    private const double Length = 20;

    private readonly Time time = new();
    private readonly FakePlayer speaker;
    private readonly SpeakerFiles files;
    private readonly MixedEngine engine;
    private readonly List<(DateTimeOffset At, Action Act)> acts = [];
    private readonly List<string> log = [];
    private readonly List<int> heard = [];
    private readonly List<bool> turned = [];
    private readonly List<int> refused = [];
    private (TimeSpan From, TimeSpan? Length) part;
    private int current;
    private int songs;

    public SpeakerFilesTests()
    {
        speaker = new FakePlayer(time);
        files = new SpeakerFiles(speaker, Song, (wait, act) => acts.Add((time.Now + wait, act)), time, log.Add);
        engine = new MixedEngine(new NoStreamEngine("Speaker", TimeSpan.FromSeconds(25)), files, new Clock(acts, time), act => act(), _ => { });
        engine.Moved += place =>
        {
            current = place;
            heard.Add(place);
        };
        engine.PlayingChanged += turned.Add;
        engine.TrackEnded += _ => Next();
        engine.PlaybackError += (_, _) =>
        {
            refused.Add(current);
            acts.Add((time.Now, Next)); // the session's player hears it on the next turn
        };
    }

    private CastSong Song(int place) => new($"{place}#{songs++}", $"{place}", null, null, null, part.From, part.Length);

    private void Next()
    {
        if (StreamSeek.AfterEnd(current, songsInQueue.Length) is { } next)
        {
            Go(next);
        }
    }

    private string songsInQueue = string.Empty;

    private void Put(string queue, int start = 0)
    {
        songsInQueue = queue;
        engine.Take(Named(queue));
        Go(start);
    }

    private static IReadOnlyList<StreamSong> Named(string queue) =>
        [.. queue.Select((kind, n) => new StreamSong(kind == 'S' ? $"s{n}" : string.Empty, $"{n}"))];

    private void Go(int place)
    {
        current = place;
        heard.Add(place);
        engine.Go(place);
        engine.Play();
    }

    private void Run(double seconds)
    {
        for (var at = 0.0; at < seconds; at += 0.1)
        {
            time.Now += TimeSpan.FromSeconds(0.1);
            speaker.Pass(0.1);
            while (acts.FindIndex(act => act.At <= time.Now) is var due and >= 0)
            {
                var act = acts[due].Act;
                acts.RemoveAt(due);
                act();
            }
        }
    }

    [Fact]
    public void TheWholeQueuePlaysInOrderWithOneLoad()
    {
        Put("FFFF");
        Run(4 * Length + 5);

        Assert.Equal([0, 1, 2, 3], heard);
        Assert.Equal(1, speaker.Loads);
        Assert.Equal(StreamEngineState.Paused, engine.State);
    }

    [Fact]
    public void StreamedSongsAreSteppedPast()
    {
        Put("FSSFSF");
        Run(3 * Length + 8);

        Assert.Equal([0, 1, 2, 3, 4, 5], heard);
        Assert.Equal([1, 2, 4], refused);
        Assert.Equal(["0", "3", "5"], speaker.Played);
    }

    [Fact]
    public void ALongQueueIsHandedOverAStretchAtATime()
    {
        Put(new string('F', 60));
        Run(1);
        Assert.Equal(25, speaker.Queue.Count);
        Run(60 * Length + 5);

        Assert.Equal(Enumerable.Range(0, 60), heard);
        Assert.Equal(1, speaker.Loads);
    }

    [Fact]
    public void AStretchThatWouldntGoIsSentWhenTheLastRunsOut()
    {
        Put(new string('F', 30));
        speaker.TakesMore = false;
        Run(30 * Length + 10);

        Assert.Equal(Enumerable.Range(0, 30), heard.Distinct());
        Assert.Contains(log, line => line.Contains("wouldn’t take the next songs", StringComparison.Ordinal));
    }

    [Fact]
    public void ItStartsWhereTheSongWasOnThePhone()
    {
        engine.Take(Named("FF"));
        engine.Go(1);
        engine.Seek(12);
        engine.Play();
        Assert.Equal(12, engine.PositionSeconds);
        Run(0.5);

        Assert.Equal(1, speaker.Loads);
        Assert.InRange(engine.PositionSeconds, 12, 12.6);
        Assert.Equal(Length, engine.DurationSeconds);
    }

    [Fact]
    public void ASongPausedOnThePhoneWaitsToBeSent()
    {
        engine.Take(Named("F"));
        engine.Go(0);
        engine.Seek(7);
        Run(3);
        Assert.Equal(0, speaker.Loads);
        Assert.Equal(7, engine.PositionSeconds);

        engine.Play();
        Run(0.5);
        Assert.Equal(StreamEngineState.Playing, engine.State);
    }

    [Fact]
    public void ASkipInWhatTheSpeakerHoldsIsAtOnce()
    {
        Put("FFFF");
        Run(5);
        Go(2);
        Run(3);

        Assert.Equal(1, speaker.Loads);
        Assert.Equal("2", speaker.Title);
        Assert.Equal([0, 2], heard);
        Go(1);
        Run(3);
        Assert.Equal("1", speaker.Title);
    }

    [Fact]
    public void APauseThenASkipStaysPausedUntilPlayed()
    {
        Put("FFF");
        Run(5);
        engine.Pause();
        Run(3);
        Assert.Equal(CastState.Paused, speaker.Status.State);
        Assert.Empty(turned);

        engine.Go(1);
        Run(3);
        Assert.Equal("0", speaker.Title);
        engine.Play();
        Run(3);
        Assert.Equal("1", speaker.Title);
        Assert.Equal(CastState.Playing, speaker.Status.State);
    }

    // "Hey Google, pause" in the kitchen, then "play".
    [Fact]
    public void WhatIsSaidToTheSpeakerShowsHere()
    {
        Put("FF");
        Run(5);
        speaker.Pause();
        Run(1);
        Assert.Equal([false], turned);
        Assert.Equal(StreamEngineState.Paused, engine.State);

        speaker.Resume();
        Run(1);
        Assert.Equal([false, true], turned);
        speaker.Jump(1);
        Run(1);
        Assert.Equal(1, current);
    }

    [Fact]
    public void ToldToStopItKeepsItsPlace()
    {
        Put("FF");
        Run(5);
        speaker.Stop();
        Run(1);
        Assert.Equal([false], turned);
        Assert.InRange(engine.PositionSeconds, 4.5, 5.5);

        engine.Play();
        Run(1);
        Assert.Equal(2, speaker.Loads);
        Assert.InRange(engine.PositionSeconds, 5, 7);
    }

    [Fact]
    public void AnEditPlaysOnAndChangesWhatComesNext()
    {
        Put("FFFF");
        Run(Length + 5);
        songsInQueue = "FFF";
        engine.Edit(Named("FFF"), 1, PlaceShift.Removing(2, 3));
        Run(2 * Length);

        Assert.Equal(1, speaker.Loads);
        Assert.Equal([0, 1, 2], heard);
        Assert.Equal(["0", "1", "2"], speaker.Played);
    }

    [Fact]
    public void AnEditTheSpeakerWontTakeIsSentAgainFromWhereItIs()
    {
        Put("FFF");
        Run(5);
        speaker.TakesMore = false;
        songsInQueue = "FF";
        engine.Edit(Named("FF"), 0, PlaceShift.Removing(1, 2));
        Run(1);

        Assert.Equal(2, speaker.Loads);
        Assert.Equal(2, speaker.Queue.Count);
        Assert.InRange(engine.PositionSeconds, 5, 6.5);
    }

    [Fact]
    public void PartOfAFileCountsFromItsOwnStart()
    {
        part = (TimeSpan.FromSeconds(100), TimeSpan.FromSeconds(15));
        speaker.FileLength = 500;
        Put("F");
        engine.Seek(4);
        Run(1);

        Assert.InRange(engine.PositionSeconds, 4, 5.2);
        Assert.Equal(15, engine.DurationSeconds);
        engine.Seek(10);
        Run(3);
        Assert.InRange(speaker.Status.PositionAt(time.Now).TotalSeconds, 110, 113.2);
    }

    [Fact]
    public void ASongTheSpeakerRefusesIsATrouble()
    {
        speaker.Refuses = true;
        Put("F");
        Run(1);

        Assert.Equal([0], refused);
        Assert.Contains("LOAD_FAILED", Assert.Single(log), StringComparison.Ordinal);
    }

    [Fact]
    public void AnotherTapBeforeTheFirstIsUpWins()
    {
        Put("FFF");
        Go(2);
        engine.Seek(9);
        Run(1);

        Assert.Equal(1, speaker.Loads);
        Assert.Equal("2", speaker.Title);
        Assert.InRange(engine.PositionSeconds, 9, 10.2);
    }

    private sealed class Time : TimeProvider
    {
        public DateTimeOffset Now { get; set; } = DateTimeOffset.UnixEpoch;

        public override DateTimeOffset GetUtcNow() => Now;
    }

    private sealed class Clock(List<(DateTimeOffset At, Action Act)> acts, Time time) : IQueueClock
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

    private sealed class FakePlayer(Time time) : ICastPlayer
    {
        private int at;
        private double position;
        private int session;

        public List<CastSong> Queue { get; } = [];

        public List<string> Played { get; } = [];

        public int Loads { get; private set; }

        public bool Refuses { get; set; }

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
}
