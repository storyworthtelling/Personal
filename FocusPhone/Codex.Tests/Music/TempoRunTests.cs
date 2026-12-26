using Codex.Domain.Music;
using Codex.Infrastructure.Music;
using Codex.Infrastructure.Storage;
using Microsoft.Data.Sqlite;
using Xunit;

namespace Codex.Tests.Music;

public sealed class TempoRunTests : IDisposable
{
    private static readonly TimeSpan Plenty = TimeSpan.FromMinutes(8);
    private static readonly TempoReading Steady = new(127.6, 0.5);

    private readonly SqliteConnection connection = new("Data Source=:memory:");
    private readonly TempoStore store;
    private readonly Clock clock = new();
    private readonly Source source = new();
    private readonly Listener listener = new();

    public TempoRunTests()
    {
        connection.Open();
        store = new TempoStore(connection);
    }

    public void Dispose() => connection.Dispose();

    [Fact]
    public async Task TheCatalogIsAskedFirstAndASongItHasIsNotListenedTo()
    {
        source.Answers["a"] = 143;

        var result = await Run([Tr("a")]);

        Assert.Equal((143, TempoOrigin.Catalog), (store.LoadAll()["a"].Bpm, store.LoadAll()["a"].Origin));
        Assert.Empty(listener.Heard);
        Assert.Equal(1, result.FromCatalog);
    }

    [Fact]
    public async Task ASongTheCatalogLacksIsListenedToInTheSameRun()
    {
        listener.Readings["a"] = Steady;

        var result = await Run([Tr("a")]);

        Assert.Equal((128, TempoOrigin.Heard), (store.LoadAll()["a"].Bpm, store.LoadAll()["a"].Origin));
        Assert.Equal((0, 1), (result.FromCatalog, result.Heard));
    }

    [Fact]
    public async Task NothingIsAskedOrHeardTwice()
    {
        source.Answers["a"] = 143;
        listener.Readings["b"] = new TempoReading(90, 0.05); // no steady beat

        await Run([Tr("a"), Tr("b")]);
        var again = await Run([Tr("a"), Tr("b")]);

        Assert.Equal(["a", "b"], source.Asked);
        Assert.Equal(["b"], listener.Heard);
        Assert.Equal((0, 0, 0, 0), (again.Found, again.Unsure, again.Failed, again.WaitingForWifi));
        Assert.Equal(0, store.LoadAll()["b"].Bpm);
    }

    [Fact]
    public async Task ASongTheCatalogLackedIsAskedAboutAgainMonthsLater()
    {
        await Run([Tr("a")]);
        clock.Now += TempoEntry.AskAgainAfter;
        source.Answers["a"] = 100;

        await Run([Tr("a")]);

        Assert.Equal(100, store.LoadAll()["a"].Bpm);
    }

    [Fact]
    public async Task ACatalogThatCannotBeReachedLeavesNoMarkAndEndsTheAsking()
    {
        var songs = Enumerable.Range(0, 10).Select(i => Tr($"s{i}")).ToList();
        foreach (var song in songs)
        {
            source.Answers[song.Id] = null;
        }

        var result = await Run(songs);

        Assert.Equal(TempoRun.MostFailuresInARow, source.Asked.Count);
        Assert.Empty(store.LoadAll());
        Assert.False(result.GoOn); // the next scheduled run tries again, rather than this one hammering
    }

    [Fact]
    public async Task ListeningWaitsForWifiAndSaysSo()
    {
        var result = await Run([Tr("a")], mayListen: false);

        Assert.Empty(listener.Heard);
        Assert.Equal(1, result.WaitingForWifi);

        listener.Readings["a"] = Steady;
        await Run([Tr("a")]);
        Assert.Equal(128, store.LoadAll()["a"].Bpm);
    }

    [Fact]
    public async Task AStreamedSongIsAskedAboutButNeverListenedTo()
    {
        await Run([Tr("tidal:1") with { Availability = TrackAvailability.Streaming }]);

        Assert.Equal(["tidal:1"], source.Asked);
        Assert.Empty(listener.Heard);
    }

    [Fact]
    public async Task AStreamedSongsTempoFromTheOldSavedListIsKeptInTheDatabase()
    {
        await Run([Tr("tidal:1") with { Availability = TrackAvailability.Streaming, Bpm = 96 }]);

        Assert.Equal(96, store.LoadAll()["tidal:1"].Bpm);
        Assert.Empty(source.Asked);
    }

    [Fact]
    public async Task AFilesOwnTagIsLeftAlone()
    {
        await Run([Tr("a") with { Bpm = 120 }]);

        Assert.Empty(source.Asked);
        Assert.Empty(store.LoadAll());
    }

    [Fact]
    public async Task AFileThatCannotBeReadIsLetBeAfterAFewTries()
    {
        listener.Throws["a"] = new InvalidDataException("broken");

        for (var i = 0; i < 5; i++)
        {
            await Run([Tr("a")]);
        }

        Assert.Equal(TempoEntry.MostMisses, listener.Heard.Count);
    }

    [Fact]
    public async Task ALostConnectionIsNotHeldAgainstTheSong()
    {
        listener.Throws["a"] = new TempoUnreachableException(new HttpRequestException());
        for (var i = 0; i < 5; i++)
        {
            await Run([Tr("a")]);
        }

        Assert.Equal(0, store.LoadAll()["a"].Misses);
        listener.Throws.Clear();
        listener.Readings["a"] = Steady;
        await Run([Tr("a")]);
        Assert.Equal(128, store.LoadAll()["a"].Bpm);
    }

    [Fact]
    public async Task ARunOutOfTimeSaysThereIsMoreAndTheNextGoesOn()
    {
        source.Answers["a"] = 100;
        source.Answers["b"] = 110;
        source.OnAsk = () => clock.Now += TimeSpan.FromMinutes(5);

        var first = await Run([Tr("a"), Tr("b")], budget: TimeSpan.FromMinutes(4));
        var second = await Run([Tr("a"), Tr("b")], budget: TimeSpan.FromMinutes(4));

        Assert.True(first.GoOn);
        Assert.False(second.GoOn);
        Assert.Equal(["a", "b"], source.Asked);
    }

    [Fact]
    public async Task StoppingTheRunIsNotAFailedSong()
    {
        using var stop = new CancellationTokenSource();
        listener.OnListen = stop.Cancel;
        listener.Throws["a"] = new OperationCanceledException();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => new TempoRun(store, source, listener, clock)
            .RunAsync([Tr("a")], true, Plenty, (_, _) => { }, stop.Token));

        Assert.Equal(0, store.LoadAll()["a"].Misses);
    }

    [Fact]
    public async Task ProgressEndsWhereItSaidItWould()
    {
        source.Answers["a"] = 100;
        listener.Readings["b"] = Steady;
        var last = (Done: 0, Total: 0);

        await new TempoRun(store, source, listener, clock)
            .RunAsync([Tr("a"), Tr("b")], true, Plenty, (done, total) => last = (done, total), CancellationToken.None);

        Assert.Equal((3, 3), last); // two asked about, one listened to
    }

    [Fact]
    public void TheLogLineIsCountsOnly() =>
        Assert.Equal(
            "TEMPOS 3 from the catalog, 2 heard, 1 with no steady beat, 0 failed, 4 waiting for Wi-Fi, more to do",
            new TempoRunResult(3, 2, 1, 0, 4, true).Line());

    private Task<TempoRunResult> Run(IReadOnlyList<Track> tracks, bool mayListen = true, TimeSpan? budget = null) =>
        new TempoRun(store, source, listener, clock).RunAsync(tracks, mayListen, budget ?? Plenty, (_, _) => { }, CancellationToken.None);

    private static Track Tr(string id) => new(id, id, "Mara Lind", "Tides", "", 1, 1, "Folk", TimeSpan.FromMinutes(4));

    private sealed class Source : ITempoSource
    {
        public Dictionary<string, int?> Answers { get; } = [];
        public List<string> Asked { get; } = [];
        public Action? OnAsk { get; set; }

        public Task<int?> LookupAsync(string artist, string title, CancellationToken cancellationToken)
        {
            Asked.Add(title);
            OnAsk?.Invoke();
            return Task.FromResult(Answers.TryGetValue(title, out var bpm) ? bpm : 0);
        }
    }

    private sealed class Listener : ITempoListener
    {
        public Dictionary<string, TempoReading> Readings { get; } = [];
        public Dictionary<string, Exception> Throws { get; } = [];
        public List<string> Heard { get; } = [];
        public Action? OnListen { get; set; }

        public Task<TempoReading?> ListenAsync(Track track, CancellationToken cancellationToken)
        {
            Heard.Add(track.Id);
            OnListen?.Invoke();
            return Throws.TryGetValue(track.Id, out var thrown)
                ? Task.FromException<TempoReading?>(thrown)
                : Task.FromResult(Readings.GetValueOrDefault(track.Id));
        }
    }

    // Moves only when told; a delay ends at once.
    private sealed class Clock : TimeProvider
    {
        public DateTimeOffset Now { get; set; } = new(2026, 12, 26, 12, 0, 0, TimeSpan.Zero);

        public override DateTimeOffset GetUtcNow() => Now;
        public override long TimestampFrequency => TimeSpan.TicksPerSecond;
        public override long GetTimestamp() => Now.UtcTicks;
        public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period) =>
            System.CreateTimer(callback, state, TimeSpan.Zero, period);
    }
}
