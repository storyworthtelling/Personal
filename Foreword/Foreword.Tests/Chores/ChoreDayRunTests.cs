using Foreword.Domain.Chores;
using Foreword.Domain.Models;
using Foreword.Domain.Tasks;
using Foreword.Infrastructure.Chores;
using Storyworthtelling.Household;
using Storyworthtelling.People;
using Xunit;

namespace Foreword.Tests.Chores;

/// <summary>The day's run, end to end over a phone's own chore file and a fake calendar. Invented names throughout.</summary>
public sealed class ChoreDayRunTests : IDisposable
{
    private static readonly DateOnly Monday = new(2026, 12, 14);
    private static readonly DateTimeOffset Morning = new(2026, 12, 14, 6, 0, 0, TimeSpan.Zero);

    private readonly string root = Path.Combine(Path.GetTempPath(), "chore-run-" + Guid.NewGuid().ToString("N"));
    private readonly FakeCalendar calendar = new();

    public void Dispose()
    {
        if (Directory.Exists(root))
        {
            Directory.Delete(root, recursive: true);
        }
    }

    private static DateTime At(int hour, int minute = 0) => Monday.ToDateTime(new TimeOnly(hour, minute));

    private ChoreFile NewFile(string name, DateTimeOffset? now = null) => new(
        new LocalHouseholdStore(Path.Combine(root, name), ChoreFile.FileName),
        new DriveHouseholdStore(new FakeDrive(), ChoreFile.FileName, () => "invented", () => true),
        new PeopleInstallStore(Path.Combine(root, name)),
        new ChoreFileSeams(() => true, () => true, () => now ?? Morning));

    private static SharedChore Chore(string id, int minutes, string? assignee = null) => new()
    {
        Task = new ForewordTask { Id = id, Title = "Chore " + id, Kind = TaskKind.Once, Minutes = minutes },
        AssigneeId = assignee,
    };

    private sealed class Inputs(IReadOnlyList<ChoreParticipant> people) : IChoreDayInputs
    {
        public ChoreRhythm Rhythm { get; init; } = new(new TimeOnly(17, 30), TimeSpan.FromMinutes(60), new TimeOnly(19, 30));

        public Task<IReadOnlyList<ChoreParticipant>> ParticipantsAsync(DateOnly date, CancellationToken cancellationToken) => Task.FromResult(people);
    }

    private sealed class FakeCalendar : ITaskTimeCalendar
    {
        public Dictionary<string, List<ExistingTaskTime>> Held { get; } = [];
        public HashSet<string> Refuses { get; } = [];
        private int next = 1;

        private List<ExistingTaskTime> On(string id) => Held.TryGetValue(id, out var list) ? list : Held[id] = [];

        public Task<IReadOnlyList<ExistingTaskTime>> ReadAsync(string calendarId, DateOnly from, DateOnly to) =>
            Task.FromResult<IReadOnlyList<ExistingTaskTime>>([.. On(calendarId)]);

        public Task CreateAsync(string calendarId, TaskTimeBlock block)
        {
            if (Refuses.Contains(calendarId))
            {
                throw new InvalidOperationException("no write access to " + calendarId);
            }

            On(calendarId).Add(new ExistingTaskTime("e" + next++, block.Key, block.Start, block.End, block.Summary, block.Description));
            return Task.CompletedTask;
        }

        public Task UpdateAsync(string calendarId, string eventId, TaskTimeBlock block)
        {
            var list = On(calendarId);
            list[list.FindIndex(h => h.EventId == eventId)] = new ExistingTaskTime(eventId, block.Key, block.Start, block.End, block.Summary, block.Description);
            return Task.CompletedTask;
        }

        public Task DeleteAsync(string calendarId, string eventId)
        {
            On(calendarId).RemoveAll(h => h.EventId == eventId);
            return Task.CompletedTask;
        }
    }

    private ChoreDayRun Run(ChoreFile file, IChoreDayInputs inputs) => new(file, inputs, new TaskTimeWriter(calendar));

    private static ChoreParticipant Sam(params CalendarEvent[] events) => new("sam", "sam-cal", events);

    private static ChoreParticipant Lee(params CalendarEvent[] events) => new("lee", "lee-cal", events);

    [Fact]
    public async Task TheOwnerPlansAssignsAndWritesBlocksForEveryone()
    {
        var file = NewFile("owner");
        await file.SaveAsync(Chore("a", 20), default);
        await file.SaveAsync(Chore("b", 20), default);

        var result = await Run(file, new Inputs([Sam(), Lee()])).RunAsync(Monday, PlanRole.Owner, "sam", Morning, default);

        Assert.Equal(ChoreRunOutcome.Planned, result.Outcome);
        Assert.Empty(result.Failures);
        Assert.Single(calendar.Held["sam-cal"]);
        Assert.Single(calendar.Held["lee-cal"]);
        var book = await file.ReadAsync(default);
        Assert.All(book.Chores, chore => Assert.NotNull(chore.AssigneeId));
        Assert.NotEqual(book.Chores[0].AssigneeId, book.Chores[1].AssigneeId);
    }

    [Fact]
    public async Task TheOwnerLeavesAHeartbeatForThePartnerToRead()
    {
        var file = NewFile("owner");

        await Run(file, new Inputs([Sam()])).RunAsync(Monday, PlanRole.Owner, "sam", Morning, default);

        Assert.Equal(Morning, (await file.ReadAsync(default)).OwnerLastHeard);
    }

    [Fact]
    public async Task TheBlockSitsInTheGapAroundTheDaysEventsAndDinner()
    {
        var file = NewFile("owner");
        await file.SaveAsync(Chore("a", 20), default);
        var work = new CalendarEvent { Title = "Work", Start = At(9), End = At(17, 15), Kind = EventKind.WorkBlock };

        await Run(file, new Inputs([Sam(work)])).RunAsync(Monday, PlanRole.Owner, "sam", Morning, default);

        // 7:00–9:00 is the longest gap (two hours), longer than the 15 minutes before dinner and the hour after it.
        Assert.Equal(At(7), Assert.Single(calendar.Held["sam-cal"]).Start);
    }

    [Fact]
    public async Task ADayWithNoRoomWritesNothingAndKeepsTheChore()
    {
        var file = NewFile("owner");
        await file.SaveAsync(Chore("a", 20), default);
        var allDay = new CalendarEvent { Title = "Trip", Start = At(7), End = At(20) };

        var result = await Run(file, new Inputs([Sam(allDay)])).RunAsync(Monday, PlanRole.Owner, "sam", Morning, default);

        Assert.Empty(calendar.Held.GetValueOrDefault("sam-cal") ?? []);
        Assert.Single(result.Plan!.Unplanned);
        Assert.Single((await file.ReadAsync(default)).Chores);
    }

    [Fact]
    public async Task ADoneChoreLeavesThePlanAndItsBlockGoes()
    {
        var file = NewFile("owner");
        await file.SaveAsync(Chore("a", 20), default);
        var inputs = new Inputs([Sam()]);
        await Run(file, inputs).RunAsync(Monday, PlanRole.Owner, "sam", Morning, default);
        Assert.Single(calendar.Held["sam-cal"]);

        var book = await file.ReadAsync(default);
        await file.SaveAsync(SharedChores.Complete(book.Chores[0], Monday), default);
        await Run(file, inputs).RunAsync(Monday, PlanRole.Owner, "sam", Morning, default);

        Assert.Empty(calendar.Held["sam-cal"]);
    }

    [Fact]
    public async Task APlanRunTwiceWritesTheSameCalendar()
    {
        var file = NewFile("owner");
        await file.SaveAsync(Chore("a", 20), default);
        var inputs = new Inputs([Sam()]);

        await Run(file, inputs).RunAsync(Monday, PlanRole.Owner, "sam", Morning, default);
        await Run(file, inputs).RunAsync(Monday, PlanRole.Owner, "sam", Morning, default);

        Assert.Single(calendar.Held["sam-cal"]);
    }

    [Fact]
    public async Task APartnerFollowsWritingOnlyHerOwnBlocksForWhatIsAssignedToHer()
    {
        var file = NewFile("partner");
        await file.SaveAsync(Chore("a", 20, assignee: "lee"), default);
        await file.SaveAsync(Chore("b", 20, assignee: "sam"), default);
        await file.SaveAsync(Chore("c", 20), default);
        var heardRecently = Morning.AddHours(-3);
        await file.RecordOwnerBeatAsync(heardRecently, default);

        var result = await Run(file, new Inputs([Sam(), Lee()])).RunAsync(Monday, PlanRole.Partner, "lee", Morning, default);

        Assert.Equal(ChoreRunOutcome.Followed, result.Outcome);
        Assert.False(calendar.Held.ContainsKey("sam-cal"));
        var block = Assert.Single(calendar.Held["lee-cal"]);
        Assert.Contains("Chore a", block.Description);
        Assert.DoesNotContain("Chore c", block.Description);
        Assert.Equal(["a", "b", "c"], (await file.ReadAsync(default)).Chores.Select(c => c.Id));
        Assert.Null((await file.ReadAsync(default)).Chores[2].AssigneeId);
    }

    [Fact]
    public async Task APartnerPlansForEveryoneOnceTheOwnerHasGoneQuiet()
    {
        var file = NewFile("partner");
        await file.SaveAsync(Chore("a", 20), default);
        await file.RecordOwnerBeatAsync(Morning.AddHours(-60), default);

        var result = await Run(file, new Inputs([Sam(), Lee()])).RunAsync(Monday, PlanRole.Partner, "lee", Morning, default);

        Assert.Equal(ChoreRunOutcome.Planned, result.Outcome);
        Assert.NotNull((await file.ReadAsync(default)).Chores[0].AssigneeId);
    }

    [Fact]
    public async Task AnUnknownRoleDoesNothing()
    {
        var file = NewFile("nobody");
        await file.SaveAsync(Chore("a", 20), default);

        var result = await Run(file, new Inputs([Sam()])).RunAsync(Monday, PlanRole.Unknown, "sam", Morning, default);

        Assert.Equal(ChoreRunOutcome.NotThisPhone, result.Outcome);
        Assert.Empty(calendar.Held);
    }

    [Fact]
    public async Task ACalendarThatRefusesIsReportedAndTheOthersStillGetTheirBlocks()
    {
        var file = NewFile("owner");
        await file.SaveAsync(Chore("a", 20), default);
        await file.SaveAsync(Chore("b", 20), default);
        calendar.Refuses.Add("lee-cal");

        var result = await Run(file, new Inputs([Sam(), Lee()])).RunAsync(Monday, PlanRole.Owner, "sam", Morning, default);

        Assert.Single(result.Failures);
        Assert.Contains("lee", result.Failures[0]);
        Assert.Single(calendar.Held["sam-cal"]);
    }

    [Fact]
    public async Task ABlockIsNotPutInThePast()
    {
        var file = NewFile("owner");
        await file.SaveAsync(Chore("a", 20), default);
        var noon = new DateTimeOffset(2026, 12, 14, 12, 0, 0, TimeSpan.Zero);
        var morningMeeting = new CalendarEvent { Title = "Meeting", Start = At(13), End = At(17) };

        await Run(file, new Inputs([Sam(morningMeeting)])).RunAsync(Monday, PlanRole.Owner, "sam", noon, default);

        Assert.True(Assert.Single(calendar.Held["sam-cal"]).Start >= noon.DateTime);
    }

    [Fact]
    public async Task WhileItsPersonIsAwayAChoreIsLentAndComesBackByItself()
    {
        var file = NewFile("owner");
        await file.SaveAsync(Chore("bins", 10, assignee: "sam"), default);
        Assert.True(await file.SetAwayAsync("sam", [new AwayDays(Monday, Monday.AddDays(2))], default));

        await Run(file, new Inputs([Sam(), Lee()])).RunAsync(Monday, PlanRole.Owner, "sam", Morning, default);

        var book = await file.ReadAsync(default);
        var lent = Assert.Single(book.Chores);
        Assert.Equal(("sam", "lee", (DateOnly?)Monday.AddDays(2)), (lent.AssigneeId, lent.StandInId, lent.StandInUntil));
        Assert.Single(calendar.Held["lee-cal"]);
        Assert.Single(ChoreLines.For(book.Chores, Monday, "lee", book.Away));
        Assert.Empty(ChoreLines.For(book.Chores, Monday, "sam", book.Away));
        Assert.Single(ChoreLines.For(book.Chores, Monday.AddDays(3), "sam", book.Away));
    }

    [Fact]
    public async Task ATripCalledOffGivesTheChoreBackTheNextMorning()
    {
        var file = NewFile("owner");
        await file.SaveAsync(SharedChores.StandIn(Chore("bins", 10, assignee: "sam"), "lee", Monday.AddDays(2)), default);

        await Run(file, new Inputs([Sam(), Lee()])).RunAsync(Monday, PlanRole.Owner, "sam", Morning, default);

        Assert.Null(Assert.Single((await file.ReadAsync(default)).Chores).StandInId);
        Assert.Single(calendar.Held["sam-cal"]);
    }

    [Fact]
    public async Task AFollowerWritesTheTimeForAChoreLentToHer()
    {
        var file = NewFile("partner");
        await file.SaveAsync(SharedChores.StandIn(Chore("bins", 10, assignee: "sam"), "lee", Monday), default);
        await file.SetAwayAsync("sam", [new AwayDays(Monday, Monday)], default);
        await file.RecordOwnerBeatAsync(Morning.AddHours(-3), default);

        await Run(file, new Inputs([Sam(), Lee()])).RunAsync(Monday, PlanRole.Partner, "lee", Morning, default);

        Assert.Single(calendar.Held["lee-cal"]);
        Assert.False(calendar.Held.ContainsKey("sam-cal"));
    }

    [Fact]
    public async Task SayingTheSameDaysAgainIsNotAnEdit()
    {
        var file = NewFile("owner");
        AwayDays[] days = [new(Monday, Monday.AddDays(2)), new(Monday.AddDays(20), Monday.AddDays(21))];

        Assert.True(await file.SetAwayAsync("sam", days, default));
        Assert.False(await file.SetAwayAsync("SAM", days, default));
        Assert.Equal(days, (await file.ReadAsync(default)).Away.DaysOf("sam"));
        Assert.True(await file.SetAwayAsync("sam", [], default));
        Assert.False((await file.ReadAsync(default)).Away.IsAway("sam", Monday));
    }
}
