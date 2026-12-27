using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Moq;
using Foreword.Domain.Calendar;
using Foreword.Domain.Document;
using Foreword.Domain.Interfaces;
using Foreword.Domain.Tasks;
using Foreword.Domain.Weather;
using Foreword.Domain.Models;
using Foreword.Infrastructure.Calendar;
using Foreword.Infrastructure.Delivery;
using Foreword.Infrastructure.Google;
using Foreword.Infrastructure.Handwriting;
using Storyworthtelling.Paper;
using Storyworthtelling.Remarkable;
// Foreword's own ParsedNote (Foreword.Domain.Models, PersonColumn and all — via the plain
// "using Foreword.Domain.Models;" above) and the shared extractor's generic ParsedNote share a
// name, so the shared one is aliased here rather than imported unqualified.
using SharedParsedNote = Storyworthtelling.Handwriting.ParsedNote;
using SharedHandwritingExtractor = Storyworthtelling.Handwriting.IHandwritingExtractor;
using Foreword.Tests.Calendar;
using Xunit;

namespace Foreword.Tests.Delivery;

public class DailyDeliveryServiceTests
{
    private static readonly DateOnly Date = new(2026, 6, 2);
    private const string YesterdayCalendar = "Daily Calendar 2026-06-01";
    private const string YesterdayChecklist = "Daily Checklist 2026-06-01";

    private readonly Mock<IGoogleCalendarClient> calendar = new();
    private readonly Mock<IGoogleTasksClient> tasks = new();
    private readonly Mock<IDayPdfComposer> dayComposer = new();
    private readonly Mock<IWeatherClient> weather = new();
    private readonly Mock<IRouteClient> routes = new();
    private readonly Mock<SharedHandwritingExtractor> handwriting = new();
    private readonly Mock<IRemarkableClient> remarkable = new();
    private readonly Mock<ITaskReadingClient> taskReader = new();
    private readonly FakeTaskStore taskStore = new();

    public DailyDeliveryServiceTests()
    {
        calendar.Setup(c => c.GetEventsForDay(It.IsAny<DateOnly>())).ReturnsAsync(CalendarRead.Nothing);
        calendar.Setup(c => c.GetEventsInRange(It.IsAny<DateOnly>(), It.IsAny<DateOnly>())).ReturnsAsync(CalendarRead.Nothing);
        tasks.Setup(t => t.GetMyTasks()).ReturnsAsync([]);
        dayComposer.Setup(c => c.Compose(It.IsAny<DayDocument>())).Returns([1]);
        weather.Setup(w => w.GetReport(It.IsAny<DateOnly>())).ReturnsAsync(WeatherReport.Nothing);
        routes.Setup(r => r.Measure(
                It.IsAny<IReadOnlyList<(string, string)>>(), It.IsAny<DateTime>()))
            .ReturnsAsync(TravelLegs.None);
        // No prior documents by default.
        remarkable.Setup(r => r.DownloadByTitle(It.IsAny<string>())).ReturnsAsync((RemarkableDoc?)null);
        taskReader.Setup(r => r.Read(It.IsAny<string>())).ReturnsAsync((ForewordTask?)null);
    }

    // The columns this account prints: the invented household every test uses.
    private static readonly List<ColumnChoice> HouseholdColumns =
        [.. Household.Layout.People.Select(p => new ColumnChoice { Name = p.Name, HasAccount = Household.Layout.HasAccount(p) })];

    private List<WorkShift> shifts = [];

    private DailyDeliveryService CreateService() =>
        new(calendar.Object, tasks.Object,
            new CalendarColumnMapper(
                Options.Create(new CalendarMappingOptions { Columns = HouseholdColumns }),
                Options.Create(new Foreword.Infrastructure.Install.InstallOptions())),
            new WorkScheduleAugmenter(Options.Create(new WorkScheduleOptions { Shifts = shifts })),
            new OutlookSelector(),
            taskStore,
            taskReader.Object, dayComposer.Object, weather.Object, routes.Object,
            handwriting.Object, remarkable.Object, new PaperDelivery(remarkable.Object),
            Options.Create(new AnthropicOptions { ConfidenceThreshold = 0.6 }),
            NullLogger<DailyDeliveryService>.Instance,
            voice,
            sharedChores: sharedChores,
            postAdded: postAdded,
            undoMarks: undoMarks,
            undoRequests: undoRequests,
            checklistShown: checklistShown,
            tickReader: tickReader,
            comingUp: comingUp,
            readingPlan: readingPlan,
            ownReadings: ownReadings);

    private Foreword.Domain.Interfaces.IOwnReadings? ownReadings;

    private Foreword.Domain.Interfaces.IComingUpLines? comingUp;

    private Foreword.Domain.Interfaces.IReadingPlan? readingPlan;

    private sealed class FakePlan(Func<Foreword.Domain.Reading.PlanDay?> day) : Foreword.Domain.Interfaces.IReadingPlan
    {
        public Task<Foreword.Domain.Reading.PlanDay?> ForAsync(DateOnly date, CancellationToken cancellationToken) => Task.FromResult(day());
    }

    private sealed class FakeComingUp : Foreword.Domain.Interfaces.IComingUpLines
    {
        public int Most { get; private set; }

        public int SaidCount { get; private set; }

        public IReadOnlyList<Foreword.Domain.ComingUp.ComingUpLine> For(DateOnly today, int most)
        {
            Most = most;
            return [new("a", "Sat 3", "Riley turns 9")];
        }

        public void Said(IReadOnlyList<Foreword.Domain.ComingUp.ComingUpLine> lines, DateOnly today) => SaidCount += lines.Count;
    }

    private Foreword.Domain.Interfaces.IChecklistShownBook? checklistShown;
    private Foreword.Domain.Interfaces.IChecklistTickReader? tickReader;

    private sealed class FakeShownBook : Foreword.Domain.Interfaces.IChecklistShownBook
    {
        public ChecklistShown? Page { get; set; }

        public void Shown(ChecklistShown page) => Page = page;

        public ChecklistShown? ShownOn(DateOnly date) => Page is { } page && page.Date == date ? page : null;
    }

    private sealed class FakeTickReader(string reply) : Foreword.Domain.Interfaces.IChecklistTickReader
    {
        public string? Question { get; private set; }

        public Task<string> ReadAsync(byte[] page, string question, CancellationToken cancellationToken)
        {
            Question = question;
            return Task.FromResult(reply);
        }
    }

    private Foreword.Domain.Interfaces.ISharedChoreLines? sharedChores;
    private Foreword.Domain.Interfaces.IPostAddedLines? postAdded;

    private Foreword.Domain.Interfaces.IUndoMarkReader? undoMarks;
    private Foreword.Domain.Interfaces.IPostUndoRequests? undoRequests;

    private sealed class FakeUndoMarks(string reply) : Foreword.Domain.Interfaces.IUndoMarkReader
    {
        public int Boxes { get; private set; }

        public Task<string> ReadAsync(byte[] page, int boxes, CancellationToken cancellationToken)
        {
            Boxes = boxes;
            return Task.FromResult(reply);
        }
    }

    private sealed class FakeUndoRequests : Foreword.Domain.Interfaces.IPostUndoRequests
    {
        public List<string> Asked { get; } = [];

        public void Request(IReadOnlyList<string> changeIds) => Asked.AddRange(changeIds);
    }

    private sealed class FakePostAdded(params string[] texts) : Foreword.Domain.Interfaces.IPostAddedLines
    {
        public List<string> PrintedIds { get; } = [];

        public IReadOnlyList<Foreword.Domain.Post.PostAddedLine> Waiting() =>
            [.. texts.Select((text, index) => new Foreword.Domain.Post.PostAddedLine("p" + index, text))];

        public void Printed(IEnumerable<string> ids) => PrintedIds.AddRange(ids);

        public Foreword.Domain.Post.ShownPostLines? ShownPage { get; set; }

        public bool WasReadBack { get; private set; }

        public void Shown(DateOnly date, IReadOnlyList<string> undoableIds) => ShownPage = new(date, undoableIds);

        public Foreword.Domain.Post.ShownPostLines? ShownOn(DateOnly date) => ShownPage is { } page && page.Date == date ? page : null;

        public void ReadBack() => WasReadBack = true;
    }

    [Fact]
    public async Task WhatPostAddedIsOnTheDayAndIsMarkedPrintedOnlyOnceItReachedTheTablet()
    {
        var fake = new FakePostAdded("Added: Recital, Wed Dec 16, 6:00 pm", "Added: Picture day, Tue Dec 15");
        postAdded = fake;
        DayDocument? composed = null;
        dayComposer.Setup(c => c.Compose(It.IsAny<DayDocument>())).Callback<DayDocument>(d => composed = d).Returns([1]);

        await CreateService().DeliverDailyDocuments(Date);

        Assert.Equal(["Added: Recital, Wed Dec 16, 6:00 pm", "Added: Picture day, Tue Dec 15"], composed!.AddedByPost.Select(line => line.Text));
        Assert.Equal(["p0", "p1"], fake.PrintedIds);
    }

    [Fact]
    public async Task EachChangePostMadeGetsABoxNumberAndThePageIsRememberedForTheNextReadBack()
    {
        var fake = new FakePostAdded("Added: Recital, Wed Dec 16, 6:00 pm", "Added: Picture day, Tue Dec 15");
        postAdded = fake;
        DayDocument? composed = null;
        dayComposer.Setup(c => c.Compose(It.IsAny<DayDocument>())).Callback<DayDocument>(d => composed = d).Returns([1]);

        await CreateService().DeliverDailyDocuments(Date);

        Assert.Equal([1, 2], composed!.AddedByPost.Select(line => line.Box));
        Assert.Equal(["p0", "p1"], fake.ShownOn(Date)!.Ids);
    }

    [Fact]
    public async Task AMarkedBoxOnYesterdaysPageAsksPostToUndoThatChange()
    {
        var fake = new FakePostAdded { ShownPage = new(Date.AddDays(-1), ["c1", "c2", "c3"]) };
        postAdded = fake;
        var reader = new FakeUndoMarks("""{"marked":[2]}""");
        undoMarks = reader;
        var requests = new FakeUndoRequests();
        undoRequests = requests;
        SetupYesterdayDoc("The Day 2026-06-01", "day-y", []);

        await CreateService().DeliverDailyDocuments(Date);

        Assert.Equal(3, reader.Boxes);
        Assert.Equal(["c2"], requests.Asked);
        Assert.True(fake.WasReadBack);
    }

    [Fact]
    public async Task APageWithNoBoxesShownIsNotReadForMarks()
    {
        postAdded = new FakePostAdded();
        var reader = new FakeUndoMarks("""{"marked":[1]}""");
        undoMarks = reader;
        var requests = new FakeUndoRequests();
        undoRequests = requests;
        SetupYesterdayDoc("The Day 2026-06-01", "day-y", []);

        await CreateService().DeliverDailyDocuments(Date);

        Assert.Equal(0, reader.Boxes);
        Assert.Empty(requests.Asked);
    }

    [Fact]
    public async Task NothingIsMarkedPrintedWhenTheUploadFails()
    {
        var fake = new FakePostAdded("Added: Recital, Wed Dec 16, 6:00 pm");
        postAdded = fake;
        remarkable.Setup(r => r.Upload(It.IsAny<string>(), It.IsAny<byte[]>(), null, It.IsAny<CancellationToken>())).ThrowsAsync(new HttpRequestException("down"));

        var result = await CreateService().DeliverDailyDocuments(Date);

        Assert.False(result.Uploaded);
        Assert.Empty(fake.PrintedIds);
    }

    [Fact]
    public async Task WhatIsComingUpPrintsAndIsSaidOnlyOnceThePageLands()
    {
        var fake = new FakeComingUp();
        comingUp = fake;
        DayDocument? composed = null;
        dayComposer.Setup(c => c.Compose(It.IsAny<DayDocument>())).Callback<DayDocument>(d => composed = d).Returns([1]);

        await CreateService().DeliverDailyDocuments(Date);
        Assert.Equal("Riley turns 9", Assert.Single(composed!.ComingUp).Text);
        Assert.Equal((6, 1), (fake.Most, fake.SaidCount));

        remarkable.Setup(r => r.Upload(It.IsAny<string>(), It.IsAny<byte[]>(), null, It.IsAny<CancellationToken>())).ThrowsAsync(new HttpRequestException("down"));
        await CreateService().DeliverDailyDocuments(Date);
        Assert.Equal(1, fake.SaidCount);
    }

    [Fact]
    public async Task ThereIsOneReadBibleLineADayAndAPlanThatFailsCostsOnlyIt()
    {
        var passage = Foreword.Domain.Reading.BiblePassage.Read("John 1:1–18")![0];
        readingPlan = new FakePlan(() => new("Wellspring", "", [new(passage.Name, passage, true)]));
        DayDocument? composed = null;
        dayComposer.Setup(c => c.Compose(It.IsAny<DayDocument>())).Callback<DayDocument>(d => composed = d).Returns([1]);

        await CreateService().DeliverDailyDocuments(Date);
        var line = Assert.Single(composed!.Tasks, task => task.Task.Id == Foreword.Domain.Reading.ReadBible.Id);
        Assert.Equal(("Read Bible", "Wellspring: John 1:1–18"), (line.Task.Title, line.Note));

        readingPlan = new FakePlan(() => throw new IOException("no plan"));
        Assert.True((await CreateService().DeliverDailyDocuments(Date)).Uploaded);
        Assert.DoesNotContain(composed!.Tasks, task => task.Task.Id == Foreword.Domain.Reading.ReadBible.Id);
    }

    [Fact]
    public async Task ACheckedReadBibleMovesTheOwnersReadingOn()
    {
        var own = new Foreword.Tests.Reading.FakeOwnReadings();
        ownReadings = own;
        DayDocument? composed = null;
        dayComposer.Setup(c => c.Compose(It.IsAny<DayDocument>())).Callback<DayDocument>(d => composed = d).Returns([1]);
        var shown = new FakeShownBook();
        checklistShown = shown;
        await CreateService().DeliverDailyDocuments(Date.AddDays(-1));

        Assert.Equal("Ruth 2, day one", Assert.Single(composed!.Tasks).Note);
        Assert.Empty(own.CheckedOn);

        tickReader = new FakeTickReader("""{"checked":[1]}""");
        SetupYesterdayDoc("The Day 2026-06-01", "day-y", []);
        await CreateService().DeliverDailyDocuments(Date);

        Assert.Equal([Date.AddDays(-1)], own.CheckedOn);
    }

    [Fact]
    public async Task APostListThatCannotBeReadDoesNotStopTheDay()
    {
        postAdded = new ThrowingPostAdded();

        var result = await CreateService().DeliverDailyDocuments(Date);

        Assert.True(result.Uploaded);
    }

    private sealed class ThrowingPostAdded : Foreword.Domain.Interfaces.IPostAddedLines
    {
        public IReadOnlyList<Foreword.Domain.Post.PostAddedLine> Waiting() => throw new IOException("cannot open");

        public void Printed(IEnumerable<string> ids) => throw new IOException("cannot open");

        public void Shown(DateOnly date, IReadOnlyList<string> undoableIds) => throw new IOException("cannot open");

        public Foreword.Domain.Post.ShownPostLines? ShownOn(DateOnly date) => throw new IOException("cannot open");

        public void ReadBack() => throw new IOException("cannot open");
    }

    private sealed class FakeChoreLines(Func<IReadOnlyList<PrintedTask>> answer) : Foreword.Domain.Interfaces.ISharedChoreLines
    {
        public List<(string Id, DateOnly Date)> Completed { get; } = [];

        public bool RefuseCompletion { get; init; }

        public Task<IReadOnlyList<PrintedTask>> ForAsync(DateOnly date) => Task.FromResult(answer());

        public Task CompleteAsync(string choreId, DateOnly date)
        {
            if (RefuseCompletion)
                throw new InvalidOperationException("the chore file would not open");
            Completed.Add((choreId, date));
            return Task.CompletedTask;
        }
    }

    [Fact]
    public async Task TheDayCarriesThisPersonsSharedChoresApartFromTheirOwnTasks()
    {
        var chore = new PrintedTask(new ForewordTask { Id = "c1", Title = "Wipe counters", Kind = TaskKind.Once }, "10 min");
        sharedChores = new FakeChoreLines(() => [chore]);
        DayDocument? composed = null;
        dayComposer.Setup(c => c.Compose(It.IsAny<DayDocument>())).Callback<DayDocument>(d => composed = d).Returns([1]);

        await CreateService().DeliverDailyDocuments(Date);

        Assert.Equal([chore], composed!.SharedTasks);
        Assert.DoesNotContain(composed.Tasks, t => t.Task.Id == "c1");
    }

    [Fact]
    public async Task AChoreSourceThatFailsDoesNotStopTheDay()
    {
        sharedChores = new FakeChoreLines(() => throw new InvalidOperationException("the chore file would not open"));
        DayDocument? composed = null;
        dayComposer.Setup(c => c.Compose(It.IsAny<DayDocument>())).Callback<DayDocument>(d => composed = d).Returns([1]);

        var result = await CreateService().DeliverDailyDocuments(Date);

        Assert.Empty(composed!.SharedTasks);
        Assert.NotNull(result);
    }

    private IMorningVoice? voice;

    /// <summary>Answers each seat with its own name and what it was told, so a test can see who was asked what.</summary>
    private sealed class NamingVoice : IMorningVoice
    {
        public List<(string Seat, IReadOnlyList<string> Facts)> Asked { get; } = [];

        public Task<string> LineAsync(string seat, IReadOnlyList<string> facts, CancellationToken cancellationToken)
        {
            Asked.Add((seat, facts));
            return Task.FromResult(facts.Count == 0 ? string.Empty : $"{seat} line");
        }
    }

    /// <summary>
    /// The day's narrator and the checklist's coach are wired (audit W10.4): The Day carries their lines, each told
    /// only its facts in words. With no tasks the coach has nothing to say and its line stays empty.
    /// </summary>
    [Fact]
    public async Task TheDayCarriesItsVoicedLines()
    {
        var naming = new NamingVoice();
        voice = naming;
        DayDocument? composed = null;
        dayComposer.Setup(c => c.Compose(It.IsAny<DayDocument>())).Callback<DayDocument>(d => composed = d).Returns([1]);

        await CreateService().DeliverDailyDocuments(Date);

        Assert.Equal("day-narrator line", composed!.Voice);
        Assert.Equal(string.Empty, composed.ChecklistVoice);
        Assert.Contains(naming.Asked, asked => asked.Seat == "day-narrator"
            && asked.Facts.SequenceEqual(["Nothing is on the calendar today."]));
    }

    [Fact]
    public async Task WithNoVoiceTheDayHasNoLines()
    {
        DayDocument? composed = null;
        dayComposer.Setup(c => c.Compose(It.IsAny<DayDocument>())).Callback<DayDocument>(d => composed = d).Returns([1]);

        await CreateService().DeliverDailyDocuments(Date);

        Assert.Equal(string.Empty, composed!.Voice);
        Assert.Equal(string.Empty, composed.ChecklistVoice);
    }

    /// <summary>Foreword's own rules. Empty unless a test puts something in it.</summary>
    private sealed class FakeTaskStore : ITaskStore
    {
        private readonly Dictionary<string, ForewordTask> tasks = [];

        public IReadOnlyList<ForewordTask> All() => [.. tasks.Values];

        public void Save(ForewordTask task) => tasks[task.Id] = task;

        public void Delete(string id) => tasks.Remove(id);

        public AwayPause Away { get; set; } = AwayPause.None;

        public bool GoogleAbsorbed { get; set; } = true;
    }

    private void SetupYesterdayDoc(string title, string id, IReadOnlyList<SharedParsedNote> notes)
    {
        // Distinct bytes per document. Moq matches a byte[] argument STRUCTURALLY, so two documents
        // with the same content would make the second Extract setup shadow the first — and a test
        // that set up two sheets would silently only ever read one of them.
        var doc = new RemarkableDoc { Id = id, Title = title, PdfBytes = [37, 80, 68, 70, .. System.Text.Encoding.ASCII.GetBytes(id)] };
        remarkable.Setup(r => r.DownloadByTitle(title)).ReturnsAsync(doc);
        handwriting.Setup(h => h.Extract(doc.PdfBytes)).ReturnsAsync(notes);
    }

    /// <summary>One document now, not two. The whole point of the merge.</summary>
    [Fact]
    public async Task UploadsOneDocument()
    {
        await CreateService().DeliverDailyDocuments(Date);

        remarkable.Verify(r => r.Upload("The Day 2026-06-02", It.IsAny<byte[]>(), null, It.IsAny<CancellationToken>()), Times.Once);
        remarkable.Verify(r => r.Upload(It.IsAny<string>(), It.IsAny<byte[]>(), null, It.IsAny<CancellationToken>()), Times.Once);
    }

    /// <summary>
    /// The morning the merge ships, what is on the tablet is yesterday's calendar and yesterday's
    /// checklist under the OLD names. A read-back that only looked for the new name would find
    /// nothing, file nothing of what was written on them, and trash nothing — silently, on the one
    /// morning the owner would least expect the app to have changed its mind about what it is
    /// called.
    /// </summary>
    [Fact]
    public async Task StillReadsBackWhatTheOldBuildLeftOnTheTablet()
    {
        SetupYesterdayDoc(YesterdayCalendar, "cal-y",
            [new SharedParsedNote { Text = "Jo recital", When = new DateTime(2026, 6, 10, 18, 0, 0), Column = Household.Jo.Name, IsTask = false, Confidence = 0.95 }]);
        SetupYesterdayDoc(YesterdayChecklist, "chk-y",
            [new SharedParsedNote { Text = "renew passport", IsTask = true, Confidence = 0.9 }]);

        await CreateService().DeliverDailyDocuments(Date);

        calendar.Verify(c => c.AddEvent(It.Is<CalendarEvent>(e => e.Title == "Jo recital")), Times.Once);
        Assert.Contains(taskStore.All(), t => t.Title == "renew passport" && t.Kind == TaskKind.Once);
        remarkable.Verify(r => r.MoveToTrash("cal-y"), Times.Once);
        remarkable.Verify(r => r.MoveToTrash("chk-y"), Times.Once);
    }

    /// <summary>
    /// And the day after, when yesterday's is a merged document under the new name.
    /// </summary>
    [Fact]
    public async Task ReadsBackYesterdaysMergedDocument()
    {
        SetupYesterdayDoc("The Day 2026-06-01", "day-y",
            [new SharedParsedNote { Text = "renew passport", IsTask = true, Confidence = 0.9 }]);

        await CreateService().DeliverDailyDocuments(Date);

        Assert.Contains(taskStore.All(), t => t.Title == "renew passport" && t.Kind == TaskKind.Once);
        remarkable.Verify(r => r.MoveToTrash("day-y"), Times.Once);
    }

    /// <summary>
    /// A rule typed on a dead network becomes a rule on the next run that reaches Claude, without
    /// anyone retyping it — and it keeps its id, so the task the owner has been looking at on the
    /// list screen is the one that changes rather than one vanishing and another appearing.
    /// </summary>
    [Fact]
    public async Task ASentenceThatCouldNotBeReadBeforeIsReadAgain()
    {
        taskStore.Save(new ForewordTask
        {
            Id = "kept",
            Title = "mow the lawn this weekend if dry",
            Kind = TaskKind.Once,
            Unparsed = true,
            Written = "mow the lawn this weekend if dry",
        });

        taskReader.Setup(r => r.Read("mow the lawn this weekend if dry"))
            .ReturnsAsync(new ForewordTask
            {
                Id = "fresh", Title = "Mow the lawn", Kind = TaskKind.Smart,
                Window = TaskWindow.Weekend, DryHoursNeeded = 3,
            });

        await CreateService().DeliverDailyDocuments(Date);

        var stored = Assert.Single(taskStore.All());
        Assert.Equal("kept", stored.Id);
        Assert.Equal(TaskKind.Smart, stored.Kind);
        Assert.False(stored.Unparsed);
    }

    /// <summary>
    /// And when it still cannot be read, it stays exactly as written and is tried again tomorrow.
    /// Losing it here would lose the sentence on the second bad morning rather than the first.
    /// </summary>
    [Fact]
    public async Task ASentenceThatStillCannotBeReadIsKept()
    {
        taskStore.Save(new ForewordTask
        {
            Id = "kept", Title = "mow the lawn", Kind = TaskKind.Once,
            Unparsed = true, Written = "mow the lawn",
        });

        taskReader.Setup(r => r.Read(It.IsAny<string>())).ThrowsAsync(new HttpRequestException("down"));

        await CreateService().DeliverDailyDocuments(Date);

        var stored = Assert.Single(taskStore.All());
        Assert.True(stored.Unparsed);
        Assert.Equal("mow the lawn", stored.Written);
    }

    /// <summary>
    /// A weather service that falls over does not cost the morning. The day is the point; the
    /// forecast is a page of it.
    /// </summary>
    [Fact]
    public async Task AFailedWeatherCallStillDelivers()
    {
        weather.Setup(w => w.GetReport(It.IsAny<DateOnly>()))
            .ThrowsAsync(new HttpRequestException("weather is down"));

        await CreateService().DeliverDailyDocuments(Date);

        remarkable.Verify(r => r.Upload("The Day 2026-06-02", It.IsAny<byte[]>(), null, It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task AFailedRouteCallStillDelivers()
    {
        routes.Setup(r => r.Measure(It.IsAny<IReadOnlyList<(string, string)>>(), It.IsAny<DateTime>()))
            .ThrowsAsync(new HttpRequestException("routes is down"));

        await CreateService().DeliverDailyDocuments(Date);

        remarkable.Verify(r => r.Upload("The Day 2026-06-02", It.IsAny<byte[]>(), null, It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task HighConfidenceEventNote_IsAddedToCalendar()
    {
        SetupYesterdayDoc(YesterdayCalendar, "cal-y",
            [new SharedParsedNote { Text = "Jo recital", When = new DateTime(2026, 6, 10, 18, 0, 0), Column = Household.Jo.Name, IsTask = false, Confidence = 0.95 }]);

        await CreateService().DeliverDailyDocuments(Date);

        calendar.Verify(c => c.AddEvent(It.Is<CalendarEvent>(e => e.Title == "Jo recital" && e.Columns.Contains(Household.Jo))), Times.Once);
    }

    /// <summary>
    /// The model answered with a name this account does not print. It reads as no column, so the
    /// note goes where an unnamed note goes, not into a column the page never shows.
    /// </summary>
    [Fact]
    public async Task EventNote_NamingAColumnTheAccountDoesNotPrint_GoesToTheOwnersColumn()
    {
        SetupYesterdayDoc(YesterdayCalendar, "cal-y",
            [new SharedParsedNote { Text = "stranger recital", When = new DateTime(2026, 6, 10, 18, 0, 0), Column = "Nobody", IsTask = false, Confidence = 0.95 }]);

        await CreateService().DeliverDailyDocuments(Date);

        calendar.Verify(c => c.AddEvent(It.Is<CalendarEvent>(e =>
            e.Title == "stranger recital" && !e.Columns.Contains(new PersonColumn("Nobody")))), Times.Once);
    }

    [Fact]
    public async Task HighConfidenceTaskNote_IsAddedToTasks()
    {
        SetupYesterdayDoc(YesterdayChecklist, "chk-y",
            [new SharedParsedNote { Text = "renew passport", IsTask = true, Confidence = 0.9 }]);

        await CreateService().DeliverDailyDocuments(Date);

        Assert.Contains(taskStore.All(), t => t.Title == "renew passport" && t.Kind == TaskKind.Once);
    }

    [Fact]
    public async Task LowConfidenceNote_IsCarriedOverNotAdded()
    {
        SetupYesterdayDoc(YesterdayCalendar, "cal-y",
            [new SharedParsedNote { Text = "illegible", IsTask = false, Confidence = 0.2 }]);

        IReadOnlyList<ParsedNote>? captured = null;
        dayComposer.Setup(c => c.Compose(It.IsAny<DayDocument>()))
            .Callback<DayDocument>(document => captured = document.UnreadableCarryovers)
            .Returns([1]);

        await CreateService().DeliverDailyDocuments(Date);

        calendar.Verify(c => c.AddEvent(It.IsAny<CalendarEvent>()), Times.Never);
        Assert.NotNull(captured);
        Assert.Contains(captured!, n => n.Text == "illegible");
    }

    [Fact]
    public async Task TrashesYesterdayDocuments_WhenTheUploadSucceeds()
    {
        SetupYesterdayDoc(YesterdayCalendar, "cal-y", []);
        SetupYesterdayDoc(YesterdayChecklist, "chk-y", []);

        await CreateService().DeliverDailyDocuments(Date);

        remarkable.Verify(r => r.MoveToTrash("cal-y"), Times.Once);
        remarkable.Verify(r => r.MoveToTrash("chk-y"), Times.Once);
    }

    /// <summary>
    /// Yesterday's sheets stay put when today's does not land. They are the only copy of whatever
    /// was written on them, and something the app could not read this morning it can read
    /// tomorrow — trashing them on a failed upload would throw away the morning twice.
    /// </summary>
    [Fact]
    public async Task DoesNotTrash_WhenTheUploadFails()
    {
        SetupYesterdayDoc(YesterdayCalendar, "cal-y", []);
        remarkable.Setup(r => r.Upload("The Day 2026-06-02", It.IsAny<byte[]>(), null, It.IsAny<CancellationToken>()))
            .ThrowsAsync(new HttpRequestException("boom"));

        var result = await CreateService().DeliverDailyDocuments(Date);

        remarkable.Verify(r => r.MoveToTrash(It.IsAny<string>()), Times.Never);
        // The run is told, so it can say The Day did not arrive and try again (audit 11 §6).
        Assert.False(result.Uploaded);
        Assert.IsType<HttpRequestException>(result.Failure);
    }

    [Fact]
    public async Task ReadBackFailure_DoesNotBlockDelivery()
    {
        remarkable.Setup(r => r.DownloadByTitle(It.IsAny<string>()))
            .ThrowsAsync(new HttpRequestException("read path broken"));

        await CreateService().DeliverDailyDocuments(Date);

        remarkable.Verify(r => r.Upload("The Day 2026-06-02", It.IsAny<byte[]>(), null, It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task ReadBackRefusedWithMethodNotAllowed_IsNotAskedAgainForTheOtherTitles()
    {
        remarkable.Setup(r => r.DownloadByTitle(It.IsAny<string>()))
            .ThrowsAsync(new HttpRequestException(
                "reMarkable list failed: 405", inner: null, System.Net.HttpStatusCode.MethodNotAllowed));

        var result = await CreateService().DeliverDailyDocuments(Date);

        // The listing endpoint refuses the method outright, so each further title would get the same refusal.
        remarkable.Verify(r => r.DownloadByTitle(It.IsAny<string>()), Times.Once);
        remarkable.Verify(r => r.Upload("The Day 2026-06-02", It.IsAny<byte[]>(), null, It.IsAny<CancellationToken>()), Times.Once);
        Assert.True(result.Uploaded);
    }

    private DayDocument Composed()
    {
        DayDocument? composed = null;
        dayComposer.Invocations.Where(i => i.Method.Name == nameof(IDayPdfComposer.Compose))
            .ToList().ForEach(i => composed = (DayDocument)i.Arguments[0]);
        return composed!;
    }

    private void YesterdaysChecklist(params ChecklistLine[] lines) =>
        checklistShown = new FakeShownBook { Page = new ChecklistShown(Date.AddDays(-1), lines) };

    [Fact]
    public async Task ATickedOnceTaskOnYesterdaysPageIsClosedAndTheDaySaysSo()
    {
        taskStore.Save(new ForewordTask { Id = "t1", Title = "Call the plumber", Kind = TaskKind.Once });
        YesterdaysChecklist(new ChecklistLine("t1", "Call the plumber", Chore: false));
        var reader = new FakeTickReader("""{"checked":[1]}""");
        tickReader = reader;
        SetupYesterdayDoc("The Day 2026-06-01", "day-y", []);

        await CreateService().DeliverDailyDocuments(Date);

        Assert.Equal(Date.AddDays(-1), taskStore.All().Single().DoneOn);
        Assert.Contains("1. Call the plumber", reader.Question);
        Assert.DoesNotContain(Composed().Tasks, t => t.Task.Id == "t1");
        Assert.Contains("Checked off: Call the plumber", Composed().YesterdaysPage.Lines());
    }

    [Fact]
    public async Task ATickedChoreIsCompletedInTheChoreFile()
    {
        var chores = new FakeChoreLines(() => []);
        sharedChores = chores;
        YesterdaysChecklist(new ChecklistLine("c1", "Empty the dishwasher", Chore: true));
        tickReader = new FakeTickReader("""{"checked":[1]}""");
        SetupYesterdayDoc("The Day 2026-06-01", "day-y", []);

        await CreateService().DeliverDailyDocuments(Date);

        Assert.Equal([("c1", Date.AddDays(-1))], chores.Completed);
        Assert.Contains("Checked off: Empty the dishwasher", Composed().YesterdaysPage.Lines());
    }

    [Fact]
    public async Task AChoreTickTheFileRefusedIsSaidOnTheDay()
    {
        sharedChores = new FakeChoreLines(() => []) { RefuseCompletion = true };
        YesterdaysChecklist(new ChecklistLine("c1", "Empty the dishwasher", Chore: true));
        tickReader = new FakeTickReader("""{"checked":[1]}""");
        SetupYesterdayDoc("The Day 2026-06-01", "day-y", []);

        var result = await CreateService().DeliverDailyDocuments(Date);

        Assert.True(result.Uploaded);
        Assert.Contains("Couldn’t check off: Empty the dishwasher", Composed().YesterdaysPage.Lines());
    }

    [Fact]
    public async Task WhatThePenAddedIsSaidOnTheNextDay()
    {
        SetupYesterdayDoc("The Day 2026-06-01", "day-y",
        [
            new SharedParsedNote { Text = "Dentist", When = new DateTime(2026, 6, 10, 9, 0, 0), IsTask = false, Confidence = 0.9 },
            new SharedParsedNote { Text = "renew passport", IsTask = true, Confidence = 0.9 },
        ]);

        await CreateService().DeliverDailyDocuments(Date);

        Assert.Equal(
            ["Added to the calendar: Dentist", "Added to your tasks: renew passport"],
            Composed().YesterdaysPage.Lines());
    }

    [Fact]
    public async Task AnEventTheCalendarRefusedIsSaidAndTheRestStillLand()
    {
        calendar.Setup(c => c.AddEvent(It.Is<CalendarEvent>(e => e.Title == "Dentist")))
            .ThrowsAsync(new HttpRequestException("refused"));
        SetupYesterdayDoc("The Day 2026-06-01", "day-y",
        [
            new SharedParsedNote { Text = "Dentist", When = new DateTime(2026, 6, 10, 9, 0, 0), IsTask = false, Confidence = 0.9 },
            new SharedParsedNote { Text = "renew passport", IsTask = true, Confidence = 0.9 },
        ]);

        await CreateService().DeliverDailyDocuments(Date);

        Assert.Contains(taskStore.All(), t => t.Title == "renew passport");
        Assert.Equal(
            ["Added to your tasks: renew passport", "Couldn’t add to the calendar — write it again: Dentist"],
            Composed().YesterdaysPage.Lines());
    }

    [Fact]
    public async Task APageThatCouldNotBeReadIsSaidOnTheDay()
    {
        remarkable.Setup(r => r.DownloadByTitle(It.IsAny<string>())).ThrowsAsync(new HttpRequestException("read path broken"));

        await CreateService().DeliverDailyDocuments(Date);

        Assert.True(Composed().YesterdaysPage.PageUnread);
    }

    [Fact]
    public async Task NoPageYesterdayIsNotAFailure()
    {
        await CreateService().DeliverDailyDocuments(Date);

        Assert.Empty(Composed().YesterdaysPage.Lines());
    }

    [Fact]
    public async Task TheChecklistPrintedIsRememberedOnlyOnceItReachedTheTablet()
    {
        taskStore.Save(new ForewordTask { Id = "t1", Title = "Call the plumber", Kind = TaskKind.Once });
        var book = new FakeShownBook();
        checklistShown = book;

        await CreateService().DeliverDailyDocuments(Date);

        Assert.Equal(Date, book.Page!.Date);
        Assert.Equal(["t1"], book.Page.Lines.Select(line => line.Id));
    }

    [Fact]
    public async Task AChecklistThatNeverReachedTheTabletIsNotRemembered()
    {
        taskStore.Save(new ForewordTask { Id = "t1", Title = "Call the plumber", Kind = TaskKind.Once });
        var book = new FakeShownBook();
        checklistShown = book;
        remarkable.Setup(r => r.Upload(It.IsAny<string>(), It.IsAny<byte[]>(), null, It.IsAny<CancellationToken>())).ThrowsAsync(new HttpRequestException("down"));

        await CreateService().DeliverDailyDocuments(Date);

        Assert.Null(book.Page);
    }

    [Theory]
    [InlineData(true, 1)]
    [InlineData(false, 2)]
    public async Task OnADayAwayOnlyTheOwnersWorkBlockIsLeftOff(bool paused, int blocks)
    {
        shifts = [new WorkShift { Person = Household.Alex }, new WorkShift { Person = Household.Sam }];
        taskStore.Away = new AwayPause { From = Date, Until = Date, PauseWorkBlocks = paused };

        await CreateService().DeliverDailyDocuments(Date);

        Assert.Equal(blocks, Composed().Agenda.Events.Count(e => e.Kind == EventKind.WorkBlock));
    }
}
