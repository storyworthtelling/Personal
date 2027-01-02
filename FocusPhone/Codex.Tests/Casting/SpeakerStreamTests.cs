using Codex.Domain.Music;
using Codex.Infrastructure.Casting;
using Xunit;

namespace Codex.Tests.Casting;

/// <summary>A queue of files and streamed songs on a speaker, which has a player for each and only ever one of them on.</summary>
public class SpeakerStreamTests
{
    private const double Length = FakePlayer.Length;

    private readonly TestTime time = new();
    private readonly FakePlayer own;
    private readonly FakePlayer service;
    private readonly MixedEngine engine;
    private readonly List<(DateTimeOffset At, Action Act)> acts = [];
    private readonly List<int> heard = [];
    private readonly List<int> refused = [];
    private readonly List<bool> turned = [];
    private string queue = string.Empty;
    private int current;
    private int sent;

    public SpeakerStreamTests()
    {
        own = new(time);
        service = new(time);
        void Later(TimeSpan wait, Action act) => acts.Add((time.Now + wait, act));
        var files = new SpeakerFiles(own, place => new($"{place}#{sent++}", $"{place}", null, null, null, TimeSpan.Zero, null), Later, time, _ => { });
        var stream = new SpeakerStream(service, "YouTube", TimeSpan.FromSeconds(30), (_, id) => $"{sent++}:{id}", Later, time, _ => { });
        engine = new MixedEngine(stream, files, new TestClock(acts, time), act => act(), _ => { });
        engine.Moved += place => heard.Add(current = place);
        engine.PlayingChanged += turned.Add;
        engine.TrackEnded += _ => Next();
        engine.PlaybackError += (_, _) =>
        {
            refused.Add(current);
            acts.Add((time.Now, Next));
        };
    }

    private static IReadOnlyList<StreamSong> Named(string queue) =>
        [.. queue.Select((kind, n) => new StreamSong(kind == 'S' ? $"s{n}" : string.Empty, $"{n}"))];

    private void Put(string songs)
    {
        queue = songs;
        engine.Take(Named(songs));
        Go(0);
    }

    private void Next()
    {
        if (StreamSeek.AfterEnd(current, queue.Length) is { } next)
        {
            Go(next);
        }
    }

    private void Go(int place)
    {
        heard.Add(current = place);
        engine.Go(place);
        engine.Play();
    }

    private void Run(double seconds)
    {
        for (var at = 0.0; at < seconds; at += 0.1)
        {
            time.Now += TimeSpan.FromSeconds(0.1);
            own.Pass(0.1);
            service.Pass(0.1);
            while (acts.FindIndex(act => act.At <= time.Now) is var due and >= 0)
            {
                var act = acts[due].Act;
                acts.RemoveAt(due);
                act();
            }
        }
    }

    [Fact]
    public void BothKindsPlayInTheirOrder()
    {
        Put("FSSFS");
        Run(5 * Length + 8);

        Assert.Equal([0, 1, 2, 3, 4], heard);
        Assert.Equal(["0", "3"], own.Played);
        Assert.Equal(["1", "2", "4"], service.Played);
        Assert.Equal(2, service.Loads); // the two together went as one
        Assert.Empty(refused);
    }

    [Fact]
    public void WhatIsSaidToTheSpeakerShowsHere()
    {
        Put("SS");
        Run(5);
        service.Pause();
        Run(1);
        service.Resume();
        Run(1);
        Assert.Equal([false, true], turned);
    }

    [Fact]
    public void AnEditPlaysOnAndChangesWhatComesNext()
    {
        Put("SSS");
        Run(5);
        queue = "SS";
        engine.Edit(Named(queue), 0, PlaceShift.Removing(1, 2));
        Run(2 * Length);

        Assert.Equal(1, service.Loads);
        Assert.Equal([0, 1], heard);
    }

    // Each silent song costs its patience, and a playlist of forty would be twenty minutes of nothing.
    [Fact]
    public void TwoSilentSongsShutTheWayIn()
    {
        service.Silent = true;
        Put("SSSSF");
        Run(31);
        Assert.Equal(StreamEngineState.Loading, engine.State);
        Next(); // the session's player runs out of patience
        Run(31);
        Next();
        Run(2);

        Assert.Equal([2, 3], refused);
        Assert.Equal(["4"], own.Played);
    }

    [Fact]
    public void SkippingFastIsNoSilence()
    {
        Put("SSSSS");
        for (var at = 1; at < 5; at++)
        {
            Run(0.2);
            Go(at);
        }

        Run(3);
        Assert.Empty(refused);
        Assert.Equal("4", service.Title);
    }

    [Fact]
    public void TwoRefusalsShutItToo()
    {
        service.Refuses = true;
        Put("SSSF");
        Run(3);

        Assert.Equal([0, 1, 2], refused);
        Assert.Equal(["3"], own.Played);

        service.Refuses = false; // and it opens again in a while
        Run(5 * 60);
        Put("S");
        Run(3);
        Assert.Equal(["0"], service.Played);
    }
}
