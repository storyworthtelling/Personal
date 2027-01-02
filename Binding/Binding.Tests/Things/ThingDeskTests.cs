using Binding.Domain.Things;
using Binding.Infrastructure.Things;
using Storyworthtelling.Things;

namespace Binding.Tests.Things;

public sealed class ThingDeskTests : IDisposable
{
    private readonly string folder = Directory.CreateTempSubdirectory("binding-").FullName;
    private readonly FakeHouse house = new();
    private readonly List<string> log = [];

    private string FilePath => Path.Combine(folder, "things.json");

    private Func<CancellationToken, Task<bool>>? newKeys;

    private ThingDesk Desk() => new(house, new ThingBookFile(FilePath, Log), new QuickClock(), Log, newKeys);

    private void Log(string line)
    {
        lock (log)
        {
            log.Add(line);
        }
    }

    [Fact]
    public async Task WhatIsFoundIsKeptWithItsNameAndRecord()
    {
        house.Add("a");
        var desk = Desk();
        await desk.FindAsync(null, CancellationToken.None);
        desk.Change(book => book.Named("Wiz:a", "Sofa lamp"));
        await desk.AskAllAsync(CancellationToken.None);

        var again = Assert.Single(Desk().Book.Entries);
        Assert.Equal("Sofa lamp", again.Thing.Name);
        Assert.Equal(desk.Book.Entries[0].Record.Asks, again.Record.Asks);
    }

    [Fact]
    public async Task AThingItCannotAskIsToldAndNotListed()
    {
        house.Add("a");
        house.Announce(new FoundThing("t", ThingRoad.Tuya, ThingKind.Other, "192.0.2.5"));
        var desk = Desk();
        var found = await desk.FindAsync(null, CancellationToken.None);

        Assert.Equal(2, found.Count);
        Assert.Equal("Wiz:a", Assert.Single(desk.Book.Entries).Thing.Key);
        Assert.Contains("FOUND 1 over Wiz, 1 over Tuya", log);
    }

    [Fact]
    public async Task AThingWithNoKeyJoinsOnceItsKeyIsFound()
    {
        house.Announce(new FoundThing("t", ThingRoad.Tuya, ThingKind.Other, "192.0.2.5"));
        newKeys = _ =>
        {
            house.Keyed = true;
            return Task.FromResult(true);
        };
        var desk = Desk();
        await desk.FindAsync(null, CancellationToken.None);
        Assert.Equal("Tuya:t", Assert.Single(desk.Book.Entries).Thing.Key);
    }

    [Fact]
    public async Task AThingSetUpAgainIsAskedWithItsNewKey()
    {
        house.Announce(new FoundThing("t", ThingRoad.Tuya, ThingKind.Plug, "192.0.2.5"));
        (house.Keyed, house.OldKey) = (true, true);
        newKeys = _ =>
        {
            house.OldKey = false;
            return Task.FromResult(true);
        };
        var desk = Desk();
        await desk.FindAsync(null, CancellationToken.None);
        Assert.Null(await desk.TryMendAsync("Tuya:t", CancellationToken.None));
        Assert.Contains("MEND Plug over Tuya: asked with a new key, answers", log);
    }

    [Fact]
    public async Task ASilentThingIsAskedTwiceBeforeItIsCalledSilent()
    {
        house.Add("a").Silent = true;
        house.Add("b");
        var desk = Desk();
        await desk.FindAsync(null, CancellationToken.None);
        await desk.AskAllAsync(CancellationToken.None);

        Assert.Equal(ThingHealth.NotAnswering, desk.Book.For("Wiz:a")!.Health(desk.Now));
        Assert.Equal(ThingHealth.Steady, desk.Book.For("Wiz:b")!.Health(desk.Now));
        Assert.Equal((1, 1), desk.Others("Wiz:a"));
    }

    [Fact]
    public async Task BlinkingEndsAsItBegan()
    {
        var light = house.Add("a");
        light.On = true;
        var desk = Desk();
        await desk.FindAsync(null, CancellationToken.None);

        Assert.True(await desk.BlinkAsync("Wiz:a", CancellationToken.None));
        Assert.Equal([false, true, false, true], light.Told);
    }

    [Fact]
    public async Task AThingAtANewAddressMendsItself()
    {
        var light = house.Add("a");
        var desk = Desk();
        await desk.FindAsync(null, CancellationToken.None);
        light.Host = "192.0.2.77";
        await desk.AskAllAsync(CancellationToken.None);

        Assert.Null(await desk.TryMendAsync("Wiz:a", CancellationToken.None));
        Assert.Equal("192.0.2.77", desk.Book.Entries[0].Thing.Host);
        Assert.Single(desk.Book.Entries[0].Mended);
        Assert.Contains("MEND Light over Wiz: found again, answers", log);
    }

    [Fact]
    public async Task AThingThatIsGoneSaysWhatWasTried()
    {
        house.Add("a");
        var desk = Desk();
        await desk.FindAsync(null, CancellationToken.None);
        house.Remove("a");
        await desk.AskAllAsync(CancellationToken.None);

        Assert.Equal(new TriedAlready(false), await desk.TryMendAsync("Wiz:a", CancellationToken.None));
        Assert.Empty(desk.Book.Entries[0].Mended);
    }

    [Fact]
    public async Task WaitingForAThingIsNotCountedAgainstIt()
    {
        var light = house.Add("a");
        light.Silent = true;
        var desk = Desk();
        await desk.FindAsync(null, CancellationToken.None);
        await desk.AskAllAsync(CancellationToken.None);

        Assert.False(await desk.IsBackAsync("Wiz:a", CancellationToken.None));
        Assert.Equal(2, desk.Book.Entries[0].Record.Asks.Count);

        light.Silent = false;
        Assert.True(await desk.IsBackAsync("Wiz:a", CancellationToken.None));
        Assert.Equal(3, desk.Book.Entries[0].Record.Asks.Count);
        Assert.Single(desk.Book.Entries[0].Mended);
    }

    [Fact]
    public void AListThatWillNotReadIsSetAsideNotWrittenOver()
    {
        File.WriteAllText(FilePath, "{ not json");
        Assert.Empty(Desk().Book.Entries);
        Assert.Equal("{ not json", File.ReadAllText(FilePath + ".unread"));
        Assert.Contains(log, line => line.StartsWith("THINGS couldn’t be read", StringComparison.Ordinal));
    }

    public void Dispose() => Directory.Delete(folder, recursive: true);

    private sealed class FakeLight(string id)
    {
        public string Id { get; } = id;

        public string Host { get; set; } = "192.0.2.10";

        public bool On { get; set; }

        public bool Silent { get; set; }

        public List<bool> Told { get; } = [];
    }

    private sealed class FakeHouse : IThingRoads
    {
        private readonly List<FakeLight> lights = [];
        private readonly List<FoundThing> others = [];

        public FakeLight Add(string id)
        {
            var light = new FakeLight(id);
            lights.Add(light);
            return light;
        }

        public void Remove(string id) => lights.RemoveAll(light => light.Id == id);

        public void Announce(FoundThing thing) => others.Add(thing);

        /// <summary>Whether Binding holds the Smart Life things' keys, and whether they are the ones from before a new set-up.</summary>
        public bool Keyed { get; set; }

        public bool OldKey { get; set; }

        public IThing? Open(HouseThing thing) => thing.Road == ThingRoad.Tuya ? Keyed ? new Plug(OldKey) : null : thing.Road == ThingRoad.Wiz
            ? new Line(lights.FirstOrDefault(light => light.Id == thing.Id && light.Host == thing.Host))
            : null;

        public Task FindAsync(Action<FoundThing> found, TimeSpan time, CancellationToken cancel)
        {
            lights.ForEach(light => found(new FoundThing(light.Id, ThingRoad.Wiz, ThingKind.Light, light.Host)));
            others.ForEach(found);
            return Task.CompletedTask;
        }

        private sealed class Plug(bool oldKey) : IThing
        {
            public Task<ThingAnswer> ReadAsync(CancellationToken cancel) => Task.FromResult(oldKey
                ? new ThingAnswer(ThingOutcome.Refused, TimeSpan.Zero)
                : new ThingAnswer(ThingOutcome.Answered, TimeSpan.Zero, new ThingState(false)));

            public Task<ThingAnswer> SetAsync(ThingChange change, CancellationToken cancel) => ReadAsync(cancel);
        }

        private sealed class Line(FakeLight? light) : IThing
        {
            public Task<ThingAnswer> ReadAsync(CancellationToken cancel) => Task.FromResult(Answer());

            public Task<ThingAnswer> SetAsync(ThingChange change, CancellationToken cancel)
            {
                if (light is { Silent: false } && change.On is { } on)
                {
                    light.On = on;
                    light.Told.Add(on);
                }

                return Task.FromResult(Answer());
            }

            private ThingAnswer Answer() => light is { Silent: false }
                ? new ThingAnswer(ThingOutcome.Answered, TimeSpan.FromMilliseconds(120), new ThingState(light.On))
                : ThingBookTests.Silent;
        }
    }

    // Blinking waits between turns; here it doesn't.
    private sealed class QuickClock : TimeProvider
    {
        public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period) =>
            base.CreateTimer(callback, state, TimeSpan.Zero, Timeout.InfiniteTimeSpan);
    }
}
