using Foreword.Domain.Calendar;
using Foreword.Domain.ComingUp;
using Foreword.Domain.Interfaces;
using Foreword.Domain.Models;
using Foreword.Domain.Tasks;
using Foreword.Infrastructure.Calendar;
using Foreword.Infrastructure.Chores;
using Foreword.Infrastructure.ComingUp;
using Foreword.Infrastructure.Install;
using Foreword.Tests.Calendar;
using Foreword.Tests.Chores;
using Microsoft.Extensions.Options;
using Moq;
using Storyworthtelling.Household;
using Storyworthtelling.People;
using Xunit;

namespace Foreword.Tests.ComingUp;

/// <summary>A morning's look end to end: the lines it leaves and the gifts it asks for. Invented people throughout.</summary>
public sealed class ComingUpRunTests : IDisposable
{
    private static readonly DateOnly Today = new(2025, 12, 27);

    private readonly string root = Path.Combine(Path.GetTempPath(), "coming-" + Guid.NewGuid().ToString("N"));
    private readonly Mock<IGoogleCalendarClient> calendar = new();
    private readonly Mock<ISchoolReader> reader = new();
    private readonly Store store = new();
    private readonly ChoreFile chores;
    private readonly ComingUpFile file;
    private IReadOnlyList<ContactBirthday>? contacts = [];
    private IReadOnlyList<PostAsk> asks = [];

    public ComingUpRunTests()
    {
        Directory.CreateDirectory(root);
        var folder = Path.Combine(root, "chores");
        chores = new ChoreFile(
            new LocalHouseholdStore(folder, ChoreFile.FileName),
            new DriveHouseholdStore(new FakeDrive(), ChoreFile.FileName, () => "invented-passphrase", () => true),
            new PeopleInstallStore(folder),
            new ChoreFileSeams(() => true, () => true, () => DateTimeOffset.UnixEpoch.AddDays(20000)));
        file = new ComingUpFile(Path.Combine(root, ComingUpFile.FileName));
        Reads();
        reader.Setup(r => r.ReadAsync(It.IsAny<IReadOnlyList<string>>(), It.IsAny<CancellationToken>())).ReturnsAsync(new Dictionary<int, bool>());
    }

    public void Dispose() => Directory.Delete(root, recursive: true);

    private static readonly HouseholdPeople People = new(
    [
        new HouseholdPerson("alex", "Alex", false, null, "alex@example.com", "alex-cal"),
        new HouseholdPerson("sam", "Sam", false, null, "sam@example.com", "sam-cal"),
        new HouseholdPerson("riley", "Riley", true, new DateOnly(2017, 1, 3), null, "riley-cal"),
    ], new HouseholdRhythm { FamilyCalendarId = "family" }, []);

    private void Reads(params CalendarEvent[] events) => Reads(new CalendarRead(events, []));

    private void Reads(CalendarRead read) =>
        calendar.Setup(c => c.GetEventsInRange(It.IsAny<DateOnly>(), It.IsAny<DateOnly>())).ReturnsAsync(read);

    private static CalendarEvent Event(string id, string title, int daysAhead, string from) => new()
    {
        EventId = id,
        Title = title,
        SourceCalendarId = from,
        Start = Today.AddDays(daysAhead).ToDateTime(new TimeOnly(14, 0)),
        End = Today.AddDays(daysAhead).ToDateTime(new TimeOnly(15, 0)),
    };

    private ComingUpRun Run() => new(
        calendar.Object,
        new CalendarColumnMapper(
            Options.Create(new CalendarMappingOptions
            {
                Columns = [.. Household.Layout.People.Select(p => new ColumnChoice { Name = p.Name, HasAccount = Household.Layout.HasAccount(p) })],
                CalendarColumns = new() { ["alex-cal"] = Household.Alex, ["riley-cal"] = Household.Riley },
                EveryoneCalendars = ["family"],
            }),
            Options.Create(new InstallOptions())),
        reader.Object, store, chores, file, () => People, () => "alex", () => contacts, () => asks);

    [Fact]
    public async Task AMorningLeavesItsLinesAndAsksForTheGiftsOnce()
    {
        contacts = [new ContactBirthday("Jordan Sample", 1, 3, Starred: true)];
        Reads(Event("e1", "Spelling bee", 7, "riley-cal"));

        var result = await Run().RunAsync(Today, default);
        await Run().RunAsync(Today, default);

        Assert.Equal(["Riley turns 9", "Spelling bee, 2:00 pm · Riley", "Jordan Sample’s birthday"], file.For(Today, 6).Select(line => line.Text));
        var asked = (await chores.ReadAsync(default)).Chores;
        Assert.Equal(["Get a gift for Jordan Sample", "Get a gift for Riley"], asked.Select(chore => chore.Task.Title));
        Assert.Equal("alex", asked[0].AssigneeId);
        Assert.Equal((2, 1, 2), (result.Birthdays, result.Events, result.GiftsAsked));
        Assert.DoesNotContain("Riley", result.LogLine());
    }

    [Fact]
    public async Task ATitleIsAskedAboutOnce()
    {
        Reads(Event("e1", "Bridge build night", 7, "family"), Event("e2", "Dentist", 7, "family"), Event("e3", "Budget call", 7, "alex-cal"));
        reader.Setup(r => r.ReadAsync(It.IsAny<IReadOnlyList<string>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(new Dictionary<int, bool> { [0] = true, [1] = false });

        await Run().RunAsync(Today, default);
        await Run().RunAsync(Today, default);

        reader.Verify(r => r.ReadAsync(It.Is<IReadOnlyList<string>>(t => t.SequenceEqual(new[] { "Bridge build night", "Dentist" })), It.IsAny<CancellationToken>()), Times.Once);
        Assert.Contains(file.For(Today, 6), line => line.Text.StartsWith("Bridge build night", StringComparison.Ordinal));
        Assert.DoesNotContain(file.For(Today, 6), line => line.Text.StartsWith("Dentist", StringComparison.Ordinal));
    }

    [Fact]
    public async Task ACalendarThatWontOpenKeepsTheBirthdaysAndWhatWasFoundBefore()
    {
        Reads(Event("e1", "Casey’s birthday party", 5, "family"));
        await Run().RunAsync(Today, default);
        calendar.Setup(c => c.GetEventsInRange(It.IsAny<DateOnly>(), It.IsAny<DateOnly>())).ThrowsAsync(new HttpRequestException("offline"));

        var result = await Run().RunAsync(Today.AddDays(1), default);

        Assert.False(result.ReadAll);
        Assert.Contains((await chores.ReadAsync(default)).Chores, chore => chore.Task.Title == "Get a gift for Casey");
        Assert.Contains(file.Book.Found, occasion => occasion.Kind == OccasionKind.Party);
    }

    [Fact]
    public async Task APartyCalledOffTakesItsGiftAway()
    {
        Reads(Event("e1", "Casey’s birthday party", 5, "family"));
        await Run().RunAsync(Today, default);
        Reads();

        var result = await Run().RunAsync(Today.AddDays(1), default);

        Assert.Equal(1, result.GiftsGone);
        Assert.DoesNotContain((await chores.ReadAsync(default)).Chores, chore => chore.Task.Title == "Get a gift for Casey");
    }

    [Fact]
    public async Task ASlipFromSchoolMailGoesOnThisPhonesTasksAndItsEventIsSaidWithoutAsking()
    {
        asks = [new PostAsk("a1", "e1", "Bridge build night", Today.AddDays(6), "Sign the bridge night slip", null, "school")];
        Reads(Event("e1", "Bridge build night", 6, "riley-cal"));

        var result = await Run().RunAsync(Today, default);

        Assert.Equal("Sign the bridge night slip", Assert.Single(store.All()).Title);
        Assert.Empty((await chores.ReadAsync(default)).Chores.Where(chore => chore.Task.Title.StartsWith("Sign", StringComparison.Ordinal)));
        Assert.Contains(file.For(Today, 6), line => line.Text.StartsWith("Bridge build night", StringComparison.Ordinal));
        reader.Verify(r => r.ReadAsync(It.IsAny<IReadOnlyList<string>>(), It.IsAny<CancellationToken>()), Times.Never);
        Assert.Equal((1, 0), (result.AsksMade, result.AsksGone));
        Assert.DoesNotContain("ridge", result.LogLine(), StringComparison.Ordinal);

        Reads();
        Assert.Equal(1, (await Run().RunAsync(Today, default)).AsksGone);
        Assert.Empty(store.All());
    }

    private sealed class Store : ITaskStore
    {
        private readonly List<ForewordTask> tasks = [];

        public IReadOnlyList<ForewordTask> All() => tasks;

        public void Save(ForewordTask task)
        {
            Delete(task.Id);
            tasks.Add(task);
        }

        public void Delete(string id) => tasks.RemoveAll(task => task.Id == id);

        public AwayPause Away { get; set; } = AwayPause.None;

        public bool GoogleAbsorbed { get; set; }
    }
}
