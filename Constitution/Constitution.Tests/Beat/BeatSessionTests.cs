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

        public Task<BeatHealthWrite> WriteAsync(BeatHealthRecords records, CancellationToken cancellationToken)
        {
            Written.Add(records);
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
