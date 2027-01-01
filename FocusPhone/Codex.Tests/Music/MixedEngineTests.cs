using Codex.Domain.Music;
using Xunit;

namespace Codex.Tests.Music;

/// <summary>
/// A playlist of the owner's files and streamed songs played through, second by second, on two players that only know their
/// own songs. Every song is twenty seconds.
/// </summary>
public class MixedEngineTests
{
    private const double Length = 20;

    private readonly List<string> heard = [];
    private readonly Files files;
    private readonly Stream stream;
    private readonly Clock clock = new();
    private readonly MixedEngine engine;
    private int current;

    public MixedEngineTests()
    {
        files = new(heard);
        stream = new(heard);
        engine = new MixedEngine(stream, files, clock, act => act(), _ => { });
        engine.Moved += place => current = place;
    }

    // What the session's player does around the engine.
    private void Put(string queue, int start = 0)
    {
        engine.Take([.. queue.Select((kind, n) => new StreamSong(kind == 'S' ? $"s{n}" : string.Empty, $"{n}"))]);
        engine.TrackEnded += _ =>
        {
            if (StreamSeek.AfterEnd(current, queue.Length) is { } next)
            {
                Go(next);
            }
        };
        Go(start);
    }

    private void Go(int place)
    {
        current = place;
        engine.Go(place);
        engine.Play();
    }

    private void Run(double seconds)
    {
        for (var at = 0.0; at < seconds; at += 0.05)
        {
            files.Pass(0.05);
            stream.Pass(0.05);
            clock.Pass(0.05);
        }
    }

    [Fact]
    public void ThePlaylistGoesBackAndForthInOrder()
    {
        Put("FSSFSFF");
        Run(7 * Length + 5);

        Assert.Equal(["file 0", "stream 1", "stream 2", "file 3", "stream 4", "file 5", "file 6"], heard);
        Assert.Equal(6, current);
    }

    [Fact]
    public void NoSeamIsSilentForLong()
    {
        Put("FSFSSF");
        stream.Arrive();
        Run(1);
        var silent = 0.0;
        var longest = 0.0;
        for (var at = 0.0; at < 6 * Length - 5; at += 0.05)
        {
            Run(0.05);
            silent = files.Sounding || stream.Sounding ? 0 : silent + 0.05;
            longest = Math.Max(longest, silent);
        }

        Assert.InRange(longest, 0, 0.3);
    }

    [Fact]
    public void AFileIsOpenBeforeItIsWanted()
    {
        Put("SF");
        Run(5);

        Assert.Equal([1], files.Places);
        Assert.False(files.Sounding);
    }

    [Fact]
    public void TheServiceIsBroughtUpAsTheQueueStartsAndTheFileKeepsTheSound()
    {
        Put("FFSF");

        Assert.Equal(2, stream.Brought);
        Assert.False(files.HasFocus);
        stream.Arrive();
        Assert.True(files.HasFocus);

        engine.Pause();
        engine.Play();
        Assert.Equal(1, stream.TimesBrought);
    }

    [Fact]
    public void WhateverIsDoneMeanwhileTheServiceIsLetArrive()
    {
        Put("FFSF");
        engine.Seek(10);
        Go(1);
        engine.Edit([new(string.Empty, "0"), new(string.Empty, "1"), new("s2", "2")], 1, PlaceShift.Removing(3, 4));

        Assert.Equal(1, stream.TimesBrought);
        Assert.False(files.HasFocus); // or the app coming up would stop the file
        stream.Arrive();
        Assert.True(files.HasFocus);
        Run(Length + 2);
        Assert.Equal("stream 2", heard[^1]);
    }

    [Fact]
    public void AServiceThatWontComeUpAtOnceIsStillTriedInItsTurn()
    {
        stream.Fails = true;
        Put("FS");
        Assert.True(files.HasFocus);
        stream.Fails = false;
        Run(Length + 2);

        Assert.Equal(["file 0", "stream 1"], heard);
    }

    [Fact]
    public void TheFileGivesWayOnceTheStreamSounds()
    {
        stream.Takes = 1.5;
        stream.Needs = TimeSpan.FromSeconds(0.8);
        Put("FS");
        stream.Arrive();
        Run(Length - 0.5);
        Assert.Equal(0, current); // asked for, not sounding yet
        Assert.False(files.HasFocus);

        Run(0.6);
        Assert.Equal(1, current); // the file ran out first, and the queue waits on the stream
        Assert.Equal(StreamEngineState.Loading, engine.State);
        Run(1);
        Assert.Equal(StreamEngineState.Playing, engine.State);
        Assert.True(files.HasFocus);
    }

    [Fact]
    public void APauseUnderAHandOverStopsBoth()
    {
        stream.Takes = 3;
        stream.Needs = TimeSpan.FromSeconds(3);
        Put("FS");
        stream.Arrive();
        Run(Length - 1);
        engine.Pause();
        Run(5);

        Assert.Equal(["file 0"], heard);
        Assert.Equal(0, current);
        Assert.True(files.HasFocus);
        Assert.False(clock.Waiting);

        engine.Play();
        Run(5);
        Assert.Equal(["file 0", "stream 1"], heard);
    }

    [Fact]
    public void AStreamThatWontComeGetsItsSayWhenTheFileIsOver()
    {
        var said = new List<StreamFailure>();
        engine.PlaybackError += (failure, _) => said.Add(failure);
        stream.Fails = true;
        Put("FS");
        stream.Arrive();
        Run(Length - 0.3);
        Assert.Empty(said);
        Assert.True(files.Sounding);

        Run(1);
        Assert.Equal([StreamFailure.Network], said);
    }

    [Fact]
    public void AServiceThatNeedsNoStartIsAskedAtTheEnd()
    {
        stream.Needs = TimeSpan.Zero;
        Put("FSF");
        Run(3 * Length + 3);

        Assert.Equal(["file 0", "stream 1", "file 2"], heard);
    }

    [Fact]
    public void ASongAddedNextIsPlayedNext()
    {
        Put("FF");
        Run(3);
        engine.Edit([new(string.Empty, "0"), new("s1", "1"), new(string.Empty, "2")], 0, PlaceShift.Adding(1, 1));
        Run(Length);

        Assert.Equal(["file 0", "stream 1"], heard);
    }

    [Fact]
    public void ASkipLeavesTheOtherPlayerQuiet()
    {
        Put("SFS");
        Run(3);
        Go(1);
        Run(1);
        Assert.False(stream.Sounding);
        Go(2);
        Run(1);
        Assert.False(files.Sounding);
        Assert.True(stream.Sounding);
    }

    private sealed class Clock : IQueueClock
    {
        private double left;
        private Action? look;

        public bool Waiting => look is not null;

        public void In(TimeSpan wait, Action act) => (left, look) = (wait.TotalSeconds, act);

        public void Stop() => look = null;

        public void Pass(double seconds)
        {
            left -= seconds;
            if (left <= 0 && look is { } due)
            {
                look = null;
                due();
            }
        }
    }

    private sealed class Files(List<string> heard) : IFileRun
    {
        private int index;
        private double at;
        private bool playing;

        public event Action<int>? Moved;

        public event Action? Ended;

        public event Action? Failed { add { } remove { } }

        public event Action? StateChanged;

        public event Action? TakenAway { add { } remove { } }

        public IReadOnlyList<int> Places { get; private set; } = [];

        public bool HasFocus { get; private set; } = true;

        public bool Sounding => playing && HasSong;

        public StreamEngineState State => Sounding ? StreamEngineState.Playing : StreamEngineState.Paused;

        public double PositionSeconds => at;

        public double? DurationSeconds => Length;

        public bool HasSong => index < Places.Count;

        public bool OnLast => index == Places.Count - 1;

        public void Load(IReadOnlyList<int> places)
        {
            if (!places.SequenceEqual(Places) || at > 0)
            {
                (Places, index, at, playing) = (places, 0, 0, false);
            }
        }

        public void Play()
        {
            if (!playing && at == 0)
            {
                heard.Add($"file {Places[index]}");
            }

            playing = true;
            StateChanged?.Invoke();
        }

        public void Pause() => playing = false;

        public void Seek(double seconds) => at = seconds;

        public void Stop() => (Places, index, at, playing) = ([], 0, 0, false);

        public void Follow(int place, IReadOnlyList<int> after) => (Places, index) = ([place, .. after], 0);

        public void HoldFocus(bool hold) => HasFocus = hold;

        public void GiveWay()
        {
            Stop();
            HasFocus = true;
        }

        public void Release() => Stop();

        public void Pass(double seconds)
        {
            if (!Sounding || (at += seconds) < Length)
            {
                return;
            }

            if (OnLast)
            {
                playing = false;
                Ended?.Invoke();
                return;
            }

            index++;
            at = 0;
            heard.Add($"file {Places[index]}");
            Moved?.Invoke(Places[index]);
        }
    }

    // Goes on by itself to the next song when that is its own, as YouTube Music's app does with its list.
    private sealed class Stream(List<string> heard) : IStreamEngine
    {
        private IReadOnlyList<StreamSong> songs = [];
        private int place;
        private double at;
        private double waits;
        private bool playing;

        public double Takes { get; set; } = 0.5;

        public TimeSpan Needs { get; set; } = TimeSpan.FromSeconds(0.8);

        public bool Fails { get; set; }

        public int? Brought { get; private set; }

        public int TimesBrought { get; private set; }

        public bool Sounding => State == StreamEngineState.Playing;

        public event Action<string?>? TrackEnded;

        public event Action<StreamFailure, string?>? PlaybackError;

        public event Action? StateChanged;

        public event Action<bool>? PlayingChanged { add { } remove { } }

        public event Action<int>? Moved;

        public event Action? BroughtUp;

        public string Service => "A service";

        public TimeSpan Patience => TimeSpan.FromSeconds(15);

        public StreamEngineState State { get; private set; } = StreamEngineState.Paused;

        public string? StateName => null;

        public double PositionSeconds => at;

        public double? DurationSeconds => Length;

        public StreamPreview? Preview => null;

        public void Queue(IReadOnlyList<StreamSong> queued, int current) => (songs, place) = (queued, current);

        public void Edit(IReadOnlyList<StreamSong> queued, PlaceShift shift) => songs = queued;

        public bool BringUp(IReadOnlyList<StreamSong> queued, int at)
        {
            Brought = at;
            TimesBrought++;
            if (Fails)
            {
                PlaybackError?.Invoke(StreamFailure.Network, null);
            }

            return true;
        }

        public void Arrive() => BroughtUp?.Invoke();

        public TimeSpan NeedsToStart(int place) => Needs;

        public void Load(string songId)
        {
            Assert.Equal(songs[place].Id, songId);
            (at, waits) = (0, Takes);
            State = StreamEngineState.Paused;
        }

        public void Play()
        {
            playing = true;
            State = StreamEngineState.Loading;
            if (Fails)
            {
                playing = false;
                PlaybackError?.Invoke(StreamFailure.Network, null);
            }
        }

        public void Pause()
        {
            playing = false;
            State = StreamEngineState.Paused;
        }

        public void Seek(double seconds) => at = seconds;

        public void Release() => Pause();

        public void Pass(double seconds)
        {
            if (!playing)
            {
                return;
            }

            if (State == StreamEngineState.Loading)
            {
                if ((waits -= seconds) <= 0)
                {
                    heard.Add($"stream {place}");
                    State = StreamEngineState.Playing;
                    StateChanged?.Invoke();
                }

                return;
            }

            if ((at += seconds) < Length)
            {
                return;
            }

            if (place + 1 < songs.Count && songs[place + 1].Id.Length > 0)
            {
                place++;
                at = 0;
                heard.Add($"stream {place}");
                Moved?.Invoke(place);
                return;
            }

            Pause();
            TrackEnded?.Invoke(null);
        }
    }
}
