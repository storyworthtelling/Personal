using Codex.Domain.Post;
using Codex.Infrastructure.Calendar;
using Xunit;

namespace Codex.Tests.Post;

public class MailEventServiceTests
{
    private static readonly TimeZoneInfo Zone = TimeZoneInfo.FindSystemTimeZoneById("America/Chicago");
    private static readonly DateTimeOffset Now = new(2026, 9, 1, 8, 0, 0, TimeSpan.FromHours(-5));
    private static readonly DateOnly Day = new(2026, 9, 17);

    private static readonly EventHousehold Household = new(
        [new ChildCalendar(new ChildProfile("Ada", ["Otters"]), "ada-cal@example.com"), new ChildCalendar(new ChildProfile("Bea", ["Sprouts"]), "bea-cal@example.com")],
        "family@example.com", Zone);

    private static ExtractedEvent Event(string title = "Picture day", TimeOnly? at = null, EventConfidence confidence = EventConfidence.High, string? who = null) =>
        new(title, Day, at, null, null, null, null, who, confidence);

    private static IncomingMessage Message(string id = "m1", string subject = "Ada: picture day") => new(id, "office@example.com", subject, "Details.");

    private static (MailEventService Service, FakeEventCalendar Calendar, List<(bool Problem, string Line)> Lines) Make()
    {
        var calendar = new FakeEventCalendar();
        var lines = new List<(bool, string)>();
        return (new MailEventService(calendar, () => Now, (problem, line) => lines.Add((problem, line))), calendar, lines);
    }

    [Fact]
    public async Task ANewOccasionIsWrittenToTheNamedGirlsCalendarAndRecorded()
    {
        var (service, calendar, _) = Make();

        var run = await service.ApplyAsync(PostChangeBook.Empty, Message(), [Event()], Household);

        var outcome = Assert.Single(run.Outcomes);
        Assert.Equal(EventResult.Created, outcome.Result);
        Assert.Equal("ada-cal@example.com", Assert.Single(calendar.Inserts).CalendarId);
        var entry = Assert.Single(run.Book.Entries);
        Assert.Equal(ChangeKind.Created, entry.Kind);
        Assert.Equal(outcome.ChangeId, entry.Id);
        Assert.True(run.Book.WasSeen("m1"));
    }

    [Fact]
    public async Task AMessageNamingNobodyGoesOnTheFamilyCalendar()
    {
        var (service, calendar, _) = Make();

        await service.ApplyAsync(PostChangeBook.Empty, Message(subject: "Bake sale"), [Event()], Household);

        Assert.Equal("family@example.com", Assert.Single(calendar.Inserts).CalendarId);
    }

    [Fact]
    public async Task AMessageReadTwiceChangesNothingTheSecondTime()
    {
        var (service, calendar, _) = Make();
        var first = await service.ApplyAsync(PostChangeBook.Empty, Message(), [Event()], Household);

        var second = await service.ApplyAsync(first.Book, Message(), [Event()], Household);

        Assert.Empty(second.Outcomes);
        Assert.Single(calendar.Inserts);
    }

    [Fact]
    public async Task ACopyOfWhatIsThereChangesNothingButIsStillRemembered()
    {
        var (service, calendar, _) = Make();
        calendar.Add("ada-cal@example.com", new ExistingEvent("x1", "ada-cal@example.com", "Picture day", Day,
            EventSlot.Resolve(Event(), Zone).Start, EventSlot.Resolve(Event(), Zone).End, true, null, false));

        var run = await service.ApplyAsync(PostChangeBook.Empty, Message(), [Event()], Household);

        Assert.Equal(EventResult.Unchanged, Assert.Single(run.Outcomes).Result);
        Assert.Empty(calendar.Inserts);
        Assert.Empty(calendar.Updates);
        Assert.True(run.Book.WasSeen("m1"));
    }

    [Fact]
    public async Task AChangedTimeUpdatesTheEventAndKeepsWhatItWas()
    {
        var (service, calendar, _) = Make();
        var old = Event("Practice", new TimeOnly(16, 30));
        var oldSlot = EventSlot.Resolve(old, Zone);
        calendar.Add("ada-cal@example.com", new ExistingEvent("x1", "ada-cal@example.com", "Practice", Day, oldSlot.Start, oldSlot.End, false, null, false));

        var run = await service.ApplyAsync(PostChangeBook.Empty, Message(subject: "Ada: practice moved"), [Event("Otters practice", new TimeOnly(17, 0))], Household);

        Assert.Equal(EventResult.Updated, Assert.Single(run.Outcomes).Result);
        Assert.Equal("x1", Assert.Single(calendar.Updates).EventId);
        var entry = Assert.Single(run.Book.Entries);
        Assert.Equal(ChangeKind.Updated, entry.Kind);
        Assert.Equal(oldSlot.Start, entry.Before!.Start);
        Assert.Equal(oldSlot.Start.AddMinutes(30), entry.After.Start);
    }

    [Fact]
    public async Task AGuessIsKeptForAskingAndNothingIsWritten()
    {
        var (service, calendar, _) = Make();

        var run = await service.ApplyAsync(PostChangeBook.Empty, Message(), [Event(confidence: EventConfidence.Low)], Household);

        Assert.Equal(EventResult.NeedsConfirmation, Assert.Single(run.Outcomes).Result);
        Assert.Empty(calendar.Inserts);
        Assert.Equal(ConfirmReason.Unsure, Assert.Single(run.Book.Pending).Reason);
    }

    [Fact]
    public async Task ConfirmingAnAskWritesItAndClosesIt()
    {
        var (service, calendar, _) = Make();
        var asked = await service.ApplyAsync(PostChangeBook.Empty, Message(), [Event(confidence: EventConfidence.Low)], Household);

        var run = await service.ConfirmAsync(asked.Book, asked.Book.Pending[0].Id, Household);

        Assert.Equal(EventResult.Created, Assert.Single(run.Outcomes).Result);
        Assert.Single(calendar.Inserts);
        Assert.Empty(run.Book.Pending);
        Assert.Single(run.Book.Entries);
    }

    [Fact]
    public async Task AConfirmThatFailsLeavesTheAskToTryAgain()
    {
        var (service, calendar, _) = Make();
        var asked = await service.ApplyAsync(PostChangeBook.Empty, Message(), [Event(confidence: EventConfidence.Low)], Household);
        calendar.FailWrites = true;

        var run = await service.ConfirmAsync(asked.Book, asked.Book.Pending[0].Id, Household);

        Assert.Equal(EventResult.Failed, Assert.Single(run.Outcomes).Result);
        Assert.Single(run.Book.Pending);
    }

    [Fact]
    public async Task DismissingAnAskWritesNothing()
    {
        var (service, calendar, _) = Make();
        var asked = await service.ApplyAsync(PostChangeBook.Empty, Message(), [Event(confidence: EventConfidence.Low)], Household);

        var book = service.Dismiss(asked.Book, asked.Book.Pending[0].Id);

        Assert.Empty(book.Pending);
        Assert.Empty(calendar.Inserts);
    }

    private sealed class FakeClashSources : IClashSources
    {
        public List<IReadOnlyList<ExistingEvent>> Parents { get; } = [];
        public Dictionary<(string, string), int> Drives { get; } = [];

        public Task<IReadOnlyList<IReadOnlyList<ExistingEvent>>> ParentDaysAsync(DateOnly day, TimeZoneInfo zone, CancellationToken cancellation) =>
            Task.FromResult<IReadOnlyList<IReadOnlyList<ExistingEvent>>>(Parents);

        public Task<int?> DriveMinutesAsync(string from, string to, DateTimeOffset arriveBy, CancellationToken cancellation) =>
            Task.FromResult(Drives.TryGetValue((from, to), out var minutes) ? minutes : (int?)null);
    }

    [Fact]
    public async Task AnOccasionOverAnotherEventIsHeldWithWhatItRanInto()
    {
        var calendar = new FakeEventCalendar();
        var service = new MailEventService(calendar, () => Now, null, new FakeClashSources());
        var other = Event("Piano", new TimeOnly(16, 30));
        var slot = EventSlot.Resolve(other, Zone);
        calendar.Add("ada-cal@example.com", new ExistingEvent("p1", "ada-cal@example.com", "Piano", Day, slot.Start, slot.End, false, null, false));

        var run = await service.ApplyAsync(PostChangeBook.Empty, Message(), [Event("Recital", new TimeOnly(16, 45))], Household);

        Assert.Equal(EventResult.NeedsConfirmation, Assert.Single(run.Outcomes).Result);
        Assert.Empty(calendar.Inserts);
        var ask = Assert.Single(run.Book.Pending);
        Assert.Equal(ConfirmReason.Clash, ask.Reason);
        Assert.Equal("Piano", ask.Clash!.Title);
    }

    [Fact]
    public async Task ConfirmingAClashWritesItBecauseTheOwnerDecided()
    {
        var calendar = new FakeEventCalendar();
        var service = new MailEventService(calendar, () => Now, null, new FakeClashSources());
        var other = Event("Piano", new TimeOnly(16, 30));
        var slot = EventSlot.Resolve(other, Zone);
        calendar.Add("ada-cal@example.com", new ExistingEvent("p1", "ada-cal@example.com", "Piano", Day, slot.Start, slot.End, false, null, false));
        var held = await service.ApplyAsync(PostChangeBook.Empty, Message(), [Event("Recital", new TimeOnly(16, 45))], Household);

        var run = await service.ConfirmAsync(held.Book, held.Book.Pending[0].Id, Household);

        Assert.Equal(EventResult.Created, Assert.Single(run.Outcomes).Result);
        Assert.Single(calendar.Inserts);
    }

    [Fact]
    public async Task BothParentsBusyHoldsTheOccasion()
    {
        var calendar = new FakeEventCalendar();
        var sources = new FakeClashSources();
        var busy = EventSlot.Resolve(Event("x", new TimeOnly(16, 0)), Zone);
        var meeting = new ExistingEvent("m", "mum@example.com", "Meeting", Day, busy.Start, busy.End, false, null, false);
        sources.Parents.Add([meeting]);
        sources.Parents.Add([meeting with { Id = "n", Title = "Clinic" }]);
        var service = new MailEventService(calendar, () => Now, null, sources);

        var run = await service.ApplyAsync(PostChangeBook.Empty, Message(), [Event("Practice", new TimeOnly(16, 0))], Household);

        Assert.Equal(ClashKind.NobodyCanTake, Assert.Single(run.Book.Pending).Clash!.Kind);
    }

    [Fact]
    public async Task ATooLongDriveHoldsTheOccasion()
    {
        var calendar = new FakeEventCalendar();
        var sources = new FakeClashSources();
        sources.Drives[("Field A", "Gym B")] = 45;
        var earlier = EventSlot.Resolve(Event("x", new TimeOnly(15, 0)), Zone);
        calendar.Add("ada-cal@example.com", new ExistingEvent("s", "ada-cal@example.com", "Soccer", Day, earlier.Start, earlier.End, false, "Field A", false));
        var service = new MailEventService(calendar, () => Now, null, sources);

        var run = await service.ApplyAsync(PostChangeBook.Empty, Message(), [Event("Practice", new TimeOnly(16, 0)) with { Location = "Gym B" }], Household);

        Assert.Equal(ClashKind.TooFarApart, Assert.Single(run.Book.Pending).Clash!.Kind);
    }

    [Fact]
    public async Task AFreeDayIsWrittenEvenWithClashSourcesGiven()
    {
        var calendar = new FakeEventCalendar();
        var service = new MailEventService(calendar, () => Now, null, new FakeClashSources());

        var run = await service.ApplyAsync(PostChangeBook.Empty, Message(), [Event("Practice", new TimeOnly(16, 0))], Household);

        Assert.Equal(EventResult.Created, Assert.Single(run.Outcomes).Result);
    }

    [Fact]
    public async Task AFailedWriteIsReportedAndTheMessageIsReadAgainNextTime()
    {
        var (service, calendar, lines) = Make();
        calendar.FailWrites = true;

        var run = await service.ApplyAsync(PostChangeBook.Empty, Message(), [Event()], Household);

        Assert.Equal(EventResult.Failed, Assert.Single(run.Outcomes).Result);
        Assert.False(run.Book.WasSeen("m1"));
        Assert.Contains(lines, line => line.Problem);
    }

    // "failed=1" was all the log said, so nobody could tell a refused calendar from a lost connection. The sentence is the
    // calendar adapter's own and quotes nothing.
    [Fact]
    public async Task AFailedWriteSaysWhyInTheLogAndNeverWhat()
    {
        var (service, calendar, lines) = Make();
        calendar.FailWrites = true;

        await service.ApplyAsync(PostChangeBook.Empty, Message(), [Event(), Event("Pajama day")], Household);

        var line = Assert.Single(lines).Line;
        Assert.EndsWith(" because 2x The calendar didn’t take the event.", line);
        Assert.DoesNotContain("Picture day", line);
        Assert.DoesNotContain("example.com", line);
    }

    [Fact]
    public async Task NoFamilyCalendarAndNobodyNamedIsSaidNotWrittenAnywhere()
    {
        var (service, calendar, _) = Make();

        var run = await service.ApplyAsync(PostChangeBook.Empty, Message(subject: "Bake sale"), [Event()], Household with { FamilyCalendarId = null });

        Assert.Equal(EventResult.NoCalendar, Assert.Single(run.Outcomes).Result);
        Assert.Empty(calendar.Inserts);
    }

    [Fact]
    public async Task TwoGirlsGetTheirOwnCopyEach()
    {
        var (service, calendar, _) = Make();

        var run = await service.ApplyAsync(PostChangeBook.Empty, Message(subject: "Ada and Bea: pictures"), [Event()], Household);

        Assert.Equal(2, run.Outcomes.Count);
        Assert.Equal(["ada-cal@example.com", "bea-cal@example.com"], calendar.Inserts.Select(insert => insert.CalendarId));
    }

    [Fact]
    public async Task TheLogCarriesCountsAndNeverATitleOrAnAddress()
    {
        var (service, _, lines) = Make();

        await service.ApplyAsync(PostChangeBook.Empty, Message(), [Event("Secret recital")], Household);

        var line = Assert.Single(lines).Line;
        Assert.Equal("POST EVENTS read: events=1 created=1 updated=0 same=0 asked=0 nowhere=0 failed=0 asks=0", line);
    }

    [Fact]
    public async Task AnUndoDeletesWhatWasCreatedAndPutsBackWhatWasChanged()
    {
        var (service, calendar, _) = Make();
        var run = await service.ApplyAsync(PostChangeBook.Empty, Message(), [Event()], Household);
        var changeId = run.Book.Entries.Single().Id;

        var undone = await service.UndoAsync(run.Book, changeId, Household);

        Assert.Equal(("ada-cal@example.com", calendar.Inserts.Single().NewId), Assert.Single(calendar.Deletes));
        Assert.True(undone.Entries.Single().Undone);
        Assert.Equal(run.Book.Entries.Count, undone.Entries.Count);
    }

    [Fact]
    public async Task AnUndoOfAnEventAlreadyGoneFromTheCalendarStillCompletes()
    {
        var (service, calendar, _) = Make();
        var run = await service.ApplyAsync(PostChangeBook.Empty, Message(), [Event()], Household);
        calendar.GoneAlready = true;

        var undone = await service.UndoAsync(run.Book, run.Book.Entries.Single().Id, Household);

        Assert.True(undone.Entries.Single().Undone);
    }
}

internal sealed class FakeEventCalendar : IEventCalendar
{
    private readonly Dictionary<string, List<ExistingEvent>> events = [];
    private int next;

    public bool FailWrites { get; set; }
    public bool GoneAlready { get; set; }
    public List<(string CalendarId, string NewId)> Inserts { get; } = [];
    public List<(string CalendarId, string EventId)> Updates { get; } = [];
    public List<(string CalendarId, string EventId)> Deletes { get; } = [];

    public void Add(string calendarId, ExistingEvent item) => (events.TryGetValue(calendarId, out var list) ? list : events[calendarId] = []).Add(item);

    public Task<IReadOnlyList<ExistingEvent>> EventsOnAsync(string calendarId, DateOnly day, TimeZoneInfo zone, CancellationToken cancellation) =>
        Task.FromResult<IReadOnlyList<ExistingEvent>>(events.TryGetValue(calendarId, out var list) ? list.Where(item => item.Day == day).ToList() : []);

    public Task<string> InsertAsync(string calendarId, ExtractedEvent item, EventSlot slot, TimeZoneInfo zone, CancellationToken cancellation)
    {
        if (FailWrites)
        {
            throw new EventCalendarException("The calendar didn’t take the event.");
        }

        var id = "new" + ++next;
        Inserts.Add((calendarId, id));
        Add(calendarId, new ExistingEvent(id, calendarId, item.Title, item.StartsOn, slot.Start, slot.End, slot.AllDay, item.Location, false));
        return Task.FromResult(id);
    }

    public Task UpdateAsync(string calendarId, string eventId, EventSlot slot, string? location, string? title, TimeZoneInfo zone, CancellationToken cancellation)
    {
        Updates.Add((calendarId, eventId));
        return Task.CompletedTask;
    }

    public Task RestoreAsync(string calendarId, string eventId, EventSnapshot before, TimeZoneInfo zone, CancellationToken cancellation) => Task.CompletedTask;

    public Task DeleteAsync(string calendarId, string eventId, CancellationToken cancellation)
    {
        if (GoneAlready)
        {
            throw new EventGoneException();
        }

        Deletes.Add((calendarId, eventId));
        return Task.CompletedTask;
    }
}
