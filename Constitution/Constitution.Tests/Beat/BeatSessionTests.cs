using Constitution.Infrastructure.Beat;
using Watch.Domain.Beat;
using static Constitution.Tests.Beat.BeatFakes;

namespace Constitution.Tests.Beat;

/// <summary>
/// P14 D2, W-8.1.1 (A29, A66): a finished session from the wrist, kept in Constitution's own store and written to this phone's
/// Health Connect. <c>kept</c> is the only word that lets the watch delete it, so it is answered only once the store holds the
/// session; Health Connect is the second copy, and its failure is logged and retried, never a reason to leave the session on the
/// watch.
/// </summary>
public class BeatSessionTests
{
    private static readonly string StrengthId = BeatTodayPlan.WorkoutId(Sam, Day, BeatKind.Strength);

    private static readonly BeatSession Recorded = Session("beat-1", StrengthId, Morning.AddHours(11), 38, Heart(96, 120, 131, 128));

    private sealed class MemoryStore : IBeatSessionStore
    {
        public KeptSessionsRead Stored { get; set; } = new KeptSessionsRead.NothingYet();

        public bool Refuses { get; set; }

        public int Saves { get; private set; }

        public KeptSessionsRead Load() => Stored;

        public void Save(IReadOnlyList<KeptSession> sessions)
        {
            if (Refuses)
            {
                throw new IOException("The disk is full.");
            }

            Saves++;
            Stored = new KeptSessionsRead.Held(sessions);
        }

        public IReadOnlyList<KeptSession> Held => Stored is KeptSessionsRead.Held held ? held.Sessions : [];
    }

    private sealed class FakeHealth(BeatHealthWrite answer) : IBeatHealthWriter
    {
        public List<BeatHealthRecords> Written { get; } = [];

        /// <summary>Runs inside a write, as a session arriving from the wrist while Health Connect is busy would.</summary>
        public Action? During { get; set; }

        public Task<BeatHealthWrite> WriteAsync(BeatHealthRecords records, CancellationToken cancellationToken)
        {
            Written.Add(records);
            During?.Invoke();
            return Task.FromResult(answer);
        }
    }

    private static BeatSessionIntake Intake(MemoryStore store, IBeatHealthWriter health) => new(store, health, () => Morning.AddHours(12), Zone, Sam);

    [Fact]
    public async Task DeletedOnlyWhenConfirmed()
    {
        var store = new MemoryStore { Refuses = true };
        var health = new FakeHealth(BeatHealthWrite.Written);

        var refused = await Intake(store, health).TakeAsync(Recorded, CancellationToken.None);

        Assert.Equal(BeatOutcome.NotKept, refused.Outcome);
        Assert.Null(refused.Reply);
        Assert.Empty(health.Written);

        store.Refuses = false;
        var kept = await Intake(store, health).TakeAsync(Recorded, CancellationToken.None);

        Assert.Equal(BeatOutcome.Kept, kept.Outcome);
        Assert.Equal(new SessionKept("beat-1"), kept.Reply);
        Assert.Equal(Recorded, Assert.Single(store.Held).Session);
    }

    [Fact]
    public async Task AKeptSessionIsKeptOnceAndAnsweredAgain()
    {
        var store = new MemoryStore();
        var health = new FakeHealth(BeatHealthWrite.Written);
        await Intake(store, health).TakeAsync(Recorded, CancellationToken.None);
        var saves = store.Saves;

        var again = await Intake(store, health).TakeAsync(Recorded, CancellationToken.None);

        Assert.Equal(BeatOutcome.AlreadyKept, again.Outcome);
        Assert.Equal(new SessionKept("beat-1"), again.Reply);
        Assert.Single(store.Held);
        Assert.Equal(saves, store.Saves);
        Assert.Single(health.Written);
    }

    [Fact]
    public async Task TheSessionIsFiledUnderItsDayOnTheOwnersClock()
    {
        var store = new MemoryStore();
        await Intake(store, new FakeHealth(BeatHealthWrite.Written)).TakeAsync(Recorded, CancellationToken.None);

        var kept = Assert.Single(store.Held);
        Assert.Equal(Day, kept.Day);
        Assert.Equal(Morning.AddHours(12), kept.KeptAt);
        Assert.True(kept.InHealthConnect);
    }

    [Theory]
    [InlineData(BeatHealthWrite.Denied, BeatOutcome.HealthDenied)]
    [InlineData(BeatHealthWrite.Unsupported, BeatOutcome.HealthUnsupported)]
    [InlineData(BeatHealthWrite.Failed, BeatOutcome.HealthFailed)]
    public async Task AHealthConnectFailureStillAnswersKept(BeatHealthWrite answer, BeatOutcome logged)
    {
        // The store is the record (A66's second copy is Health Connect's): the watch may let go, and the write waits.
        var store = new MemoryStore();

        var result = await Intake(store, new FakeHealth(answer)).TakeAsync(Recorded, CancellationToken.None);

        Assert.Equal(BeatOutcome.Kept, result.Outcome);
        Assert.Equal(new SessionKept("beat-1"), result.Reply);
        Assert.Equal(logged, result.Health);
        Assert.False(Assert.Single(store.Held).InHealthConnect);
    }

    [Fact]
    public async Task AWriteThatWaitedIsTriedWithTheNextSession()
    {
        var store = new MemoryStore();
        await Intake(store, new FakeHealth(BeatHealthWrite.Failed)).TakeAsync(Recorded, CancellationToken.None);
        var health = new FakeHealth(BeatHealthWrite.Written);

        var next = Session("beat-2", StrengthId, Morning.AddHours(12), 30, Heart(100, 110));
        var result = await Intake(store, health).TakeAsync(next, CancellationToken.None);

        Assert.Equal(BeatOutcome.HealthWritten, result.Health);
        Assert.Equal(2, result.Written);
        Assert.Equal(["beat-2", "beat-1"], health.Written.Select(records => records.Session));
        Assert.All(store.Held, kept => Assert.True(kept.InHealthConnect));
    }

    [Fact]
    public async Task ADeniedWriteStopsTheRestOfTheBatch()
    {
        var store = new MemoryStore();
        await Intake(store, new FakeHealth(BeatHealthWrite.Failed)).TakeAsync(Recorded, CancellationToken.None);
        var health = new FakeHealth(BeatHealthWrite.Denied);

        await Intake(store, health).TakeAsync(Session("beat-2", StrengthId, Morning.AddHours(12), 30, Heart(100, 110)), CancellationToken.None);

        Assert.Single(health.Written);
    }

    [Fact]
    public async Task AnEmptySessionHasNothingToWriteAndIsSettled()
    {
        var store = new MemoryStore();
        var health = new FakeHealth(BeatHealthWrite.Written);

        await Intake(store, health).TakeAsync(Session("beat-3", StrengthId, Morning, 0), CancellationToken.None);

        Assert.Empty(health.Written);
        Assert.True(Assert.Single(store.Held).InHealthConnect);
    }

    [Fact]
    public async Task AnUnreadableStoreIsSetAsideAndTheSessionKept()
    {
        // A damaged file must not strand every later session on the watch; the file store keeps the damaged copy beside.
        var store = new MemoryStore { Stored = new KeptSessionsRead.Unreadable("The kept sessions couldn’t be read.") };

        var result = await Intake(store, new FakeHealth(BeatHealthWrite.Written)).TakeAsync(Recorded, CancellationToken.None);

        Assert.Equal(BeatOutcome.Kept, result.Outcome);
        Assert.Single(store.Held);
    }

    [Fact]
    public void KeptIsAnsweredBeforeHealthConnectIsTouched()
    {
        // The answer goes straight after the save: Health Connect's writes take what is left of the turn, never the answer's time.
        var store = new MemoryStore();
        var health = new FakeHealth(BeatHealthWrite.Written);

        var kept = Intake(store, health).Keep(Recorded);

        Assert.Equal(BeatOutcome.Kept, kept.Outcome);
        Assert.Equal(new SessionKept("beat-1"), kept.Reply);
        Assert.Empty(health.Written);
        Assert.False(Assert.Single(store.Held).InHealthConnect);
    }

    [Fact]
    public void AStoreThatRefusesIsNotAnswered()
    {
        var store = new MemoryStore { Refuses = true };

        var refused = Intake(store, new FakeHealth(BeatHealthWrite.Written)).Keep(Recorded);

        Assert.Equal(BeatOutcome.NotKept, refused.Outcome);
        Assert.Null(refused.Reply);
        Assert.IsType<IOException>(refused.Failure);
    }

    [Fact]
    public async Task TheWaitingWritesRunOnTheirOwn()
    {
        // At open and on the Body pass, not only when a new session arrives: a refusal granted later is acted on.
        var store = new MemoryStore();
        Intake(store, new FakeHealth(BeatHealthWrite.Denied)).Keep(Recorded);
        var health = new FakeHealth(BeatHealthWrite.Written);

        var pass = await Intake(store, health).WriteWaitingAsync(CancellationToken.None);

        Assert.Equal(BeatOutcome.HealthWritten, pass.Health);
        Assert.Equal(1, pass.Written);
        Assert.True(Assert.Single(store.Held).InHealthConnect);
    }

    [Fact]
    public async Task NothingWaitingIsNoPass()
    {
        var health = new FakeHealth(BeatHealthWrite.Written);

        var empty = await Intake(new MemoryStore(), health).WriteWaitingAsync(CancellationToken.None);
        var unreadable = await Intake(new MemoryStore { Stored = new KeptSessionsRead.Unreadable("The kept sessions couldn’t be read.") }, health)
            .WriteWaitingAsync(CancellationToken.None);

        Assert.Null(empty.Health);
        Assert.Null(unreadable.Health);
        Assert.Empty(health.Written);
    }

    [Fact]
    public async Task TheMarksNeverDropASessionKeptMeanwhile()
    {
        // The marks are put on the sessions as they stand after the writes, so one kept while Health Connect was busy stays kept.
        var store = new MemoryStore();
        Intake(store, new FakeHealth(BeatHealthWrite.Failed)).Keep(Recorded);
        var later = Session("beat-2", StrengthId, Morning.AddHours(12), 30, Heart(100, 110));
        var health = new FakeHealth(BeatHealthWrite.Written);
        health.During = () =>
        {
            health.During = null;
            Intake(store, new FakeHealth(BeatHealthWrite.Failed)).Keep(later);
        };

        await Intake(store, health).WriteWaitingAsync(CancellationToken.None);

        Assert.Equal(["beat-1", "beat-2"], store.Held.Select(kept => kept.Session.Id));
        Assert.True(store.Held[0].InHealthConnect);
        Assert.False(store.Held[1].InHealthConnect);
    }

    [Fact]
    public void WritesOnlyBeatsOwnRecords()
    {
        // A66: an exercise session, its heart rate, its distance and its step cadence, each named by the watch's own id, so a
        // write repeated is the same record and nothing else of the person's is touched.
        var run = Session("beat-9", BeatTodayPlan.WorkoutId(Sam, Day, BeatKind.Run), Morning, 30, Heart(120, 150), 4200,
            [new CadencePoint(TimeSpan.Zero, 160), new CadencePoint(TimeSpan.FromSeconds(5), 166)]);

        var records = HealthWritePlan.For(run, BeatKind.Run)!;

        Assert.Equal(HealthWritePlan.Running, records.ExerciseType);
        Assert.Equal(["beat-9-session", "beat-9-heart", "beat-9-distance", "beat-9-cadence"],
            HealthWritePlan.Parts.Select(records.ClientId));
        Assert.Equal([Morning, Morning.AddSeconds(5)], records.Heart.Select(sample => sample.At));
        Assert.Equal([120, 150], records.Heart.Select(sample => sample.Bpm));
        Assert.Equal(4200, records.Metres);
        Assert.Equal([160, 166], records.Cadence.Select(sample => sample.PerMinute));
        Assert.Equal(["Session", "Heart", "Distance", "Cadence"], HealthWritePlan.Parts);
    }

    [Fact]
    public void StrengthWritesNoDistanceAndNoStepCadence()
    {
        var records = HealthWritePlan.For(Recorded, BeatKind.Strength)!;

        Assert.Equal(HealthWritePlan.StrengthTraining, records.ExerciseType);
        Assert.Null(records.Metres);
        Assert.Empty(records.Cadence);
        Assert.Equal(4, records.Heart.Count);
    }

    [Fact]
    public void AnUnknownWorkoutIsAnOtherWorkout()
    {
        Assert.Equal(HealthWritePlan.OtherWorkout, HealthWritePlan.For(Recorded, null)!.ExerciseType);
    }

    [Fact]
    public void TheExerciseTypesAreThePlatformsNumbers()
    {
        // Read out of Mono.Android's metadata (Microsoft.Android.Ref.36, ExerciseSessionTypeEnum), not typed from memory.
        Assert.Equal(45, HealthWritePlan.StrengthTraining);
        Assert.Equal(33, HealthWritePlan.Running);
        Assert.Equal(34, HealthWritePlan.RunningTreadmill);
        Assert.Equal(53, HealthWritePlan.Walking);
        Assert.Equal(4, HealthWritePlan.Biking);
        Assert.Equal(61, HealthWritePlan.RowingMachine);
        Assert.Equal(46, HealthWritePlan.Stretching);
        Assert.Equal(58, HealthWritePlan.OtherWorkout);
        Assert.Equal(
            [45, 33, 53, 34, 4, 61, 46],
            Enum.GetValues<BeatKind>().Select(kind => HealthWritePlan.For(Recorded, kind)!.ExerciseType));
    }

    [Fact]
    public void ASessionWithNoLengthIsNothingToWrite()
    {
        Assert.Null(HealthWritePlan.For(Session("beat-3", StrengthId, Morning, 0), BeatKind.Strength));
    }
}
