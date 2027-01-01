using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Foreword.Domain.Interfaces;
using Foreword.Domain.Post;
using Foreword.Domain.Calendar;
using Foreword.Domain.Document;
using Foreword.Domain.Models;
using Foreword.Domain.Tasks;
using Foreword.Infrastructure.Calendar;
using Foreword.Infrastructure.Handwriting;
using Foreword.Infrastructure.Tasks;
using Storyworthtelling.Paper;
using Storyworthtelling.Remarkable;

namespace Foreword.Infrastructure.Delivery;

// Orchestrates the morning delivery: reads back yesterday's hand-written notes, builds today's
// agenda, outlook, tasks, weather and travel, uploads ONE four-page document, and trashes
// yesterday's once today's upload succeeds.
public class DailyDeliveryService(
    IGoogleCalendarClient googleCalendar,
    IGoogleTasksClient googleTasks,
    CalendarColumnMapper columnMapper,
    WorkScheduleAugmenter workAugmenter,
    IOutlookSelector outlookSelector,
    ITaskStore taskStore,
    ITaskReadingClient taskReader,
    IDayPdfComposer dayComposer,
    IWeatherClient weather,
    IRouteClient routes,
    Storyworthtelling.Handwriting.IHandwritingExtractor handwriting,
    IRemarkableClient remarkable,
    IPaperDelivery delivery,
    IOptions<AnthropicOptions> anthropicOptions,
    ILogger<DailyDeliveryService> logger,
    IMorningVoice? voice = null,
    IDayShapeSource? dayShape = null,
    ISharedChoreLines? sharedChores = null,
    IPostAddedLines? postAdded = null,
    IUndoMarkReader? undoMarks = null,
    IPostUndoRequests? undoRequests = null,
    IChecklistShownBook? checklistShown = null,
    IChecklistTickReader? tickReader = null,
    PutOffBlocks? putOffs = null,
    IComingUpLines? comingUp = null,
    IReadingPlan? readingPlan = null,
    IOwnReadings? ownReadings = null)
{
    /// <summary>The most the week-ahead page lists; the rest wait for the next morning rather than being cut.</summary>
    public const int MostPostLines = 10;

    private const int FootLines = 8;

    /// <summary>How long The Day waits for the books to come down from Drive; the prayer document asks again.</summary>
    private static readonly TimeSpan ReadingPatience = TimeSpan.FromMinutes(3);

    private const int MostComingUp = 6;

    private const int OutlookDays = 6; // today + 6 = a seven-day window

    /// <summary>
    /// Whether The Day reached the tablet, the failure if it did not, and the calendars that could not be read this
    /// morning so the caller can say what was skipped. A failed upload used to be swallowed here and the morning recorded
    /// as delivered (audit 11 §6); now the caller is told and can retry.
    /// </summary>
    public sealed record DayResult(bool Uploaded, Exception? Failure, IReadOnlyList<UnreadableCalendar> UnreadableCalendars);

    public async Task<DayResult> DeliverDailyDocuments(DateOnly date)
    {
        var (carryovers, yesterdayDocIds, report) = await ReadBackYesterday(date);
        report = await GivePutOffsATime(date, report);
        logger.LogInformation("{Line}", report.LogLine(carryovers.Count));

        var agenda = await BuildAgenda(date);
        agenda.Travel = await MeasureTravel(agenda);
        var outlook = await BuildOutlook(date);
        var weather = await ReadWeather(date);
        IReadOnlyList<PrintedTask> tasks = [.. await ReadBibleLine(date), .. await PlaceTasks(date, weather)];
        var shared = await SharedChoreLines(date);
        var added = WaitingFromPost();
        var coming = ComingUp(date, report.Lines().Count + carryovers.Count + agenda.HeldCalendars.Count);

        var document = new DayDocument
        {
            Date = date,
            Agenda = agenda,
            Outlook = outlook,
            Tasks = tasks,
            SharedTasks = shared,
            AddedByPost = PrintedLines(added),
            ComingUp = coming,
            Weather = weather,
            UnreadableCarryovers = carryovers,
            YesterdaysPage = report,
            Columns = columnMapper.Layout.Printed,
            Voice = await LineAsync("day-narrator", Foreword.Domain.Voice.MorningVoiceFacts.Day(agenda)),
            ChecklistVoice = await LineAsync("checklist-coach", Foreword.Domain.Voice.MorningVoiceFacts.Checklist(tasks.Count)),
        };

        var failure = await TryUpload(DayTitles.Document(date), dayComposer.Compose(document));
        if (failure is null)
        {
            MarkPostLinesPrinted(added, date);
            MarkComingUpSaid(coming, date);
            RememberChecklist(ChecklistShown.From(date, tasks, shared));
            await TrashDocs(yesterdayDocIds);
        }
        else
            logger.LogWarning("Skipping trash of yesterday’s documents because the upload failed for {Date}", date);

        return new DayResult(failure is null, failure, agenda.UnreadableCalendars);
    }

    // Post's own lines carry a numbered box, counted in the order printed; a balance a statement set has none.
    private static IReadOnlyList<PrintedPostLine> PrintedLines(IReadOnlyList<PostAddedLine> lines)
    {
        var box = 0;
        return [.. lines.Select(line => new PrintedPostLine(line.Text, line.Source == PostAddedSources.Post ? ++box : null))];
    }

    // The boxes marked on yesterday's page become requests to Post. Best effort, and once: the page is marked read either way.
    private async Task ReadUndoMarks(DateOnly page, byte[] pdf)
    {
        if (postAdded is null || undoMarks is null || undoRequests is null)
            return;
        try
        {
            if (postAdded.ShownOn(page) is not { } shown)
                return;
            var reply = await undoMarks.ReadAsync(pdf, shown.Ids.Count, CancellationToken.None);
            postAdded.ReadBack();
            var ids = UndoMarks.Parse(reply, shown);
            if (ids.Count > 0)
                undoRequests.Request(ids);
            logger.LogInformation("Undo marks read: {Count} asked", ids.Count);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning("Reading the undo marks failed ({Kind})", ex.GetType().Name);
        }
    }

    // What Post added is a courtesy on the page: if its list cannot be read the day goes without it.
    private IReadOnlyList<PostAddedLine> WaitingFromPost()
    {
        if (postAdded is null)
            return [];
        try
        {
            return [.. postAdded.Waiting().Take(MostPostLines)];
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning("The list of what Post added was left off The Day ({Kind})", ex.GetType().Name);
            return [];
        }
    }

    // The foot's left column holds about nine lines: Coming up takes what the lists under it leave, never fewer than three.
    private IReadOnlyList<Foreword.Domain.ComingUp.ComingUpLine> ComingUp(DateOnly date, int linesBelow)
    {
        if (comingUp is null)
            return [];
        try
        {
            return comingUp.For(date, Math.Clamp(FootLines - (linesBelow == 0 ? 0 : linesBelow + 2), 3, MostComingUp));
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning("What is coming up was left off The Day ({Kind})", ex.GetType().Name);
            return [];
        }
    }

    // Only once the page is on the tablet, so a morning that never landed says it the next one.
    private void MarkComingUpSaid(IReadOnlyList<Foreword.Domain.ComingUp.ComingUpLine> lines, DateOnly date)
    {
        if (comingUp is null || lines.Count == 0)
            return;
        try
        {
            comingUp.Said(lines, date);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning("What is coming up couldn’t be marked said ({Kind})", ex.GetType().Name);
        }
    }

    // Only once the page is on the tablet, so a failed upload lists the same lines on the retry.
    private void MarkPostLinesPrinted(IReadOnlyList<PostAddedLine> printed, DateOnly date)
    {
        if (postAdded is null || printed.Count == 0)
            return;
        try
        {
            postAdded.Printed(printed.Select(line => line.Id));
            var undoable = UndoMarks.Undoable(printed);
            if (undoable.Count > 0)
                postAdded.Shown(date, [.. undoable.Select(line => line.Id)]);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning("Marking what Post added as printed failed ({Kind})", ex.GetType().Name);
        }
    }

    // The shared chores are another file's and another phone's business: if they cannot be read the day goes
    // without them, and says so in the log, rather than not going.
    private async Task<IReadOnlyList<PrintedTask>> SharedChoreLines(DateOnly date)
    {
        if (sharedChores is null)
            return [];
        try
        {
            return await sharedChores.ForAsync(date);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning(ex, "The shared chores were left off The Day for {Date}", date);
            return [];
        }
    }

    // One line a day while there is something to read. What can't be read this morning costs only its part of the line.
    private async Task<IReadOnlyList<PrintedTask>> ReadBibleLine(DateOnly date)
    {
        async Task<T?> Try<T>(Func<CancellationToken, Task<T?>> read)
            where T : class
        {
            using var enough = new CancellationTokenSource(ReadingPatience);
            try
            {
                return await read(enough.Token);
            }
            catch (Exception ex)
            {
                logger.LogWarning("The Read Bible line couldn’t say all of it ({Kind})", ex.GetType().Name);
                return null;
            }
        }

        var day = readingPlan is null ? null : await Try(token => readingPlan.ForAsync(date, token));
        var own = ownReadings is null ? null : await Try(token => ownReadings.LineAsync(date, token));
        return Foreword.Domain.Reading.ReadBible.Line(day, own) is { } line ? [line] : [];
    }

    // A line in the owner's voice, or nothing (audit W10.4): never a reason The Day does not go.
    private async Task<string> LineAsync(string seat, IReadOnlyList<string> facts)
    {
        if (voice is null)
            return string.Empty;
        try
        {
            return await voice.LineAsync(seat, facts, CancellationToken.None);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning("The {Seat} line was not written ({Kind})", seat, ex.GetType().Name);
            return string.Empty;
        }
    }

    // Gives each column whose person has no Google account of their own a calendar to be filled
    // from, named for the column, if it does not exist yet. Their days can only reach the page on a
    // calendar somebody else owns, so setting up the column is not finished until there is one.
    // Called at startup; EnsureCalendar finds an existing calendar by name rather than duplicating it.
    public async Task EnsureColumnCalendars()
    {
        var layout = columnMapper.Layout;
        foreach (var name in layout.People.Where(p => !layout.HasAccount(p)).Select(p => p.Name))
        {
            try
            {
                var id = await googleCalendar.EnsureCalendar(name);
                logger.LogInformation("Ensured calendar {Name} ({Id})", name, id);
            }
            catch (Exception ex)
            {
                logger.LogWarning(ex, "Could not ensure calendar {Name}", name);
            }
        }
    }

    private async Task<DayAgenda> BuildAgenda(DateOnly date)
    {
        var read = await googleCalendar.GetEventsForDay(date);
        foreach (var skipped in read.Unreadable)
        {
            logger.LogWarning("Skipped unreadable calendar {Name}: {Reason}", skipped.Name, skipped.Reason);
        }
        var events = read.Events;

        // An unmapped calendar is held rather than printed into the default column (D34), and named
        // on the page. Held BEFORE the columns are assigned: a calendar nobody has mapped has no
        // column to be assigned to, and the old fallback is exactly the bug.
        // A calendar the owner has answered with "not printed" is dropped SILENTLY. That is the
        // difference between it and an unmapped one: this has been looked at and decided, so saying
        // so every morning would be nagging about a settled question.
        var wanted = events.Where(e => !columnMapper.IsNotPrinted(e.SourceCalendarId)).ToList();

        var split = HeldCalendars.Split(wanted, columnMapper.KnownCalendars());
        if (split.Held.Count > 0)
        {
            logger.LogInformation(
                "Holding {Count} unmapped calendar(s): {Calendars}",
                split.Held.Count, string.Join(", ", split.Held));
        }

        var augmented = WithoutWorkWhileAway(workAugmenter.Augment(columnMapper.Assign(split.Printed), date), date);
        return new DayAgenda
        {
            Date = date,
            Events = augmented,
            HeldCalendars = split.Held,
            UnreadableCalendars = read.Unreadable,
        };
    }

    /// <summary>This phone's person's work block is left off a day they are away, unless they said to print it. Nobody else's moves.</summary>
    private IReadOnlyList<CalendarEvent> WithoutWorkWhileAway(IReadOnlyList<CalendarEvent> events, DateOnly date)
    {
        var away = taskStore.Away;
        return away.PauseWorkBlocks && away.Covers(date)
            ? [.. events.Where(e => e.Kind != EventKind.WorkBlock || !e.Columns.Contains(columnMapper.Owner))]
            : events;
    }

    private async Task<IReadOnlyList<CalendarEvent>> BuildOutlook(DateOnly date)
    {
        var read = await googleCalendar.GetEventsInRange(date, date.AddDays(OutlookDays));
        var events = columnMapper.Assign(read.Events);
        workAugmenter.MarkOffDays(events);
        return outlookSelector.SelectNonRoutine(events);
    }

    private async Task<(IReadOnlyList<ParsedNote> Carryovers, IReadOnlyList<string> DocIds, ReadBackReport Report)> ReadBackYesterday(DateOnly date)
    {
        var yesterday = date.AddDays(-1);
        var carryovers = new List<ParsedNote>();
        var docIds = new List<string>();
        var report = ReadBackReport.Nothing;
        var threshold = anthropicOptions.Value.ConfidenceThreshold;

        // Best-effort: a failure here (e.g. the reMarkable read path) must not block today's
        // document. Every title yesterday's sheets might be under, including the two the old
        // build used — see DayTitles.ToReadBack, which is what stops the merge silently
        // abandoning whatever was written on the morning it ships. A page that was there and could
        // not be read is said on today's page rather than only in the log.
        foreach (var title in DayTitles.ToReadBack(yesterday))
        {
            try
            {
                var doc = await remarkable.DownloadByTitle(title);
                if (doc is null)
                    continue;
                docIds.Add(doc.Id);

                if (title == DayTitles.Document(yesterday))
                {
                    await ReadUndoMarks(yesterday, doc.PdfBytes);
                    report = await ReadTicks(yesterday, doc.PdfBytes, report);
                }

                foreach (var note in await handwriting.Extract(doc.PdfBytes))
                {
                    if (note.Confidence >= threshold)
                        report = await ApplyNote(note, report);
                    else
                        carryovers.Add(ToCarryover(note));
                }
            }
            catch (HttpRequestException ex) when (ex.StatusCode == System.Net.HttpStatusCode.MethodNotAllowed)
            {
                // The cloud refuses the listing request itself (the read path has never been verified live), so
                // every other title would get the same refusal. Say so once, plainly, and stop asking.
                logger.LogWarning(
                    ex, "Handwriting read-back is unavailable: the reMarkable cloud refused the list request (405). Not trying the other titles");
                report = report.WithPageUnread();
                break;
            }
            catch (Exception ex)
            {
                logger.LogWarning(ex, "Handwriting read-back failed for {Title}", title);
                report = report.WithPageUnread();
            }
        }

        return (carryovers, docIds, report);
    }

    // The boxes ticked on yesterday's checklist: a once task is closed, a chore completed in the shared file, and every
    // tick said on today's page. Best effort: a reading that fails leaves the boxes as they were and says so.
    private async Task<ReadBackReport> ReadTicks(DateOnly page, byte[] pdf, ReadBackReport report)
    {
        if (checklistShown is null || tickReader is null || checklistShown.ShownOn(page) is not { Lines.Count: > 0 } shown)
            return report;

        IReadOnlyList<ChecklistLine> ticked;
        try
        {
            ticked = ChecklistTicks.Parse(await tickReader.ReadAsync(pdf, ChecklistTicks.Question(shown), CancellationToken.None), shown);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning("Reading the checklist’s ticks failed ({Kind})", ex.GetType().Name);
            return report.WithPageUnread();
        }

        foreach (var line in ticked)
            report = line.Chore ? await TickChore(line, page, report) : TickTask(line, page, report);

        // Every once task the page printed and the pen left alone has been put off another morning.
        PutOffBlocks.Count(taskStore, shown, ticked);
        return report;
    }

    private ReadBackReport TickTask(ChecklistLine line, DateOnly page, ReadBackReport report)
    {
        if (line.Id == Foreword.Domain.Reading.ReadBible.Id)
            ownReadings?.Checked(page);
        if (taskStore.All().FirstOrDefault(task => task.Id == line.Id) is { } task && TaskTicks.Close(task, page) is { } done)
            taskStore.Save(done);
        return report.WithTick(line.Title);
    }

    private async Task<ReadBackReport> TickChore(ChecklistLine line, DateOnly page, ReadBackReport report)
    {
        if (sharedChores is null)
            return report.WithTickNotLanded(line.Title);
        try
        {
            await sharedChores.CompleteAsync(line.Id, page);
            return report.WithTick(line.Title);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning("A chore ticked on the page couldn’t be marked done ({Kind})", ex.GetType().Name);
            return report.WithTickNotLanded(line.Title);
        }
    }

    // A task put off three mornings is given a time on the owner's calendar before the agenda is read, so it prints.
    private async Task<ReadBackReport> GivePutOffsATime(DateOnly date, ReadBackReport report)
    {
        if (putOffs is null)
            return report;
        try
        {
            report = await putOffs.RunAsync(date, report);
            logger.LogInformation("{Line}", putOffs.LastLine);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning("Put-off tasks weren’t given a time this morning ({Kind})", ex.GetType().Name);
        }

        return report;
    }

    // Only once the page is on the tablet: a checklist that never arrived has no boxes to read.
    private void RememberChecklist(ChecklistShown page)
    {
        if (checklistShown is null)
            return;
        try
        {
            checklistShown.Shown(page);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning("The printed checklist couldn’t be remembered, so tomorrow’s ticks won’t be read ({Kind})", ex.GetType().Name);
        }
    }

    // One note's failure is that note's: an event the calendar refused is said on today's page, and the rest still land.
    private async Task<ReadBackReport> ApplyNote(Storyworthtelling.Handwriting.ParsedNote note, ReadBackReport report)
    {
        if (note.IsTask)
        {
            taskStore.Save(new ForewordTask
            {
                Id = Guid.NewGuid().ToString("N"),
                Title = note.Text,
                Kind = TaskKind.Once,
                Due = note.When is { } w ? DateOnly.FromDateTime(w) : null,
                Written = note.Text,
            });
            logger.LogInformation("Added a task from handwriting");
            return report.WithTask(note.Text);
        }

        var start = note.When ?? DateTime.Today;
        var isAllDay = note.When is null || note.When.Value.TimeOfDay == TimeSpan.Zero;
        try
        {
            await googleCalendar.AddEvent(new CalendarEvent
            {
                Title = note.Text,
                // Nobody named on it means whoever wrote it — which is whoever this phone belongs to,
                // not whoever the app was first written for (Release I).
                Columns = [ParseColumn(note.Column) ?? columnMapper.Owner],
                Start = start,
                End = isAllDay ? start.Date.AddDays(1) : start.AddHours(1),
                IsAllDay = isAllDay
            });
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning(ex, "An event written on the page couldn’t be added to the calendar");
            return report.WithEventNotAdded(note.Text);
        }

        logger.LogInformation("Added an event from handwriting");
        return report.WithEvent(note.Text);
    }

    // Yesterday's low-confidence notes are carried into today's document as Foreword's own
    // ParsedNote (PersonColumn and all) so the timeline page can print them for re-entry — the
    // shared extractor's ParsedNote.Column is a raw string precisely because the shared library
    // does not know about PersonColumn.
    private ParsedNote ToCarryover(Storyworthtelling.Handwriting.ParsedNote note) => new()
    {
        Text = note.Text,
        When = note.When,
        Column = ParseColumn(note.Column),
        IsTask = note.IsTask,
        Confidence = note.Confidence
    };

    // Only one of this account's printed columns. A name the model offers that is not one reads as
    // no column, and the note goes where an unnamed note goes, rather than into a column the page
    // does not print.
    private PersonColumn? ParseColumn(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
            return null;

        var named = new PersonColumn(value);
        var printed = columnMapper.Layout.Printed;
        return printed.Contains(named) ? printed.First(c => c == named) : null;
    }

    // Null when the upload landed; the failure otherwise, for the caller to report and retry on.
    private async Task<Exception?> TryUpload(string title, byte[] pdf)
    {
        try
        {
            await delivery.DeliverToRemarkableRoot(title, pdf);
            logger.LogInformation("Uploaded {Title}", title);
            return null;
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Upload failed for {Title}", title);
            return ex;
        }
    }

    private async Task TrashDocs(IReadOnlyList<string> docIds)
    {
        foreach (var id in docIds)
        {
            try
            {
                await remarkable.MoveToTrash(id);
                logger.LogInformation("Moved previous document {Id} to trash", id);
            }
            catch (Exception ex)
            {
                logger.LogWarning(ex, "Could not trash previous document {Id}", id);
            }
        }
    }

    /// <summary>
    /// What prints on the checklist this morning.
    ///
    /// <para>Every task is Foreword's own, one list (T3's "one list, not three" as a fact about the
    /// data rather than an arrangement on a page), placed: the
    /// smart ones choose their own day from the forecast, the season and their preference, and the
    /// recurring ones sit out the mornings the owner is away.</para>
    /// </summary>
    private async Task<IReadOnlyList<PrintedTask>> PlaceTasks(
        DateOnly date, Domain.Weather.WeatherReport weather)
    {
        await AbsorbGoogleTasks(date);

        await ReadWhatCouldNotBeReadBefore();

        return TaskPlacement.ForToday(
            taskStore.All(), date, DryHoursForecast.From(weather), taskStore.Away);
    }

    /// <summary>
    /// Google Tasks is read once and brought across; after that this does nothing. A failure is
    /// logged and tried again next morning, and never costs the owner's own tasks, which are on the
    /// phone.
    /// </summary>
    private async Task AbsorbGoogleTasks(DateOnly date)
    {
        try
        {
            await new GoogleTaskAbsorber(googleTasks, taskStore).AbsorbOnce();
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Could not absorb Google tasks for {Date}", date);
        }
    }

    /// <summary>
    /// Reads again the sentences that could not be read when they were written.
    ///
    /// <para>A rule typed on a dead network is kept as the owner wrote it and prints as a plain
    /// once task, so the morning it was written for is not lost. This is the other half of that
    /// promise: on the next run that reaches Claude it becomes the rule they meant, without anyone
    /// retyping it.</para>
    ///
    /// <para>The id is carried across rather than replaced, so the task the owner has been looking
    /// at on the list screen is the one that changes, rather than one quietly vanishing and another
    /// appearing beside it.</para>
    /// </summary>
    private async Task ReadWhatCouldNotBeReadBefore()
    {
        foreach (var unparsed in taskStore.All().Where(task => task.Unparsed))
        {
            if (string.IsNullOrWhiteSpace(unparsed.Written))
            {
                continue;
            }

            try
            {
                if (await taskReader.Read(unparsed.Written, dayShape?.Current()) is { } read)
                {
                    taskStore.Save(read with { Id = unparsed.Id, Unparsed = false });
                    logger.LogInformation("Read a task that could not be read before: {Title}", read.Title);
                }
            }
            catch (Exception ex)
            {
                // Still unreadable. It keeps printing as written and is tried again tomorrow, which
                // is the whole point of keeping the sentence.
                logger.LogWarning(ex, "Could not read task {Id} again", unparsed.Id);
            }
        }
    }

    /// <summary>
    /// The weather, or nothing. Four calls behind one seam, none of which is worth the morning: a
    /// document with no weather page content still carries the day, and the day is the point.
    /// </summary>
    private async Task<Domain.Weather.WeatherReport> ReadWeather(DateOnly date)
    {
        try
        {
            return await weather.GetReport(date);
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Weather read failed for {Date}", date);
            return Domain.Weather.WeatherReport.Nothing;
        }
    }

    /// <summary>
    /// The drives today's columns actually need, measured once.
    ///
    /// <para>TravelPlan works out which legs a person's day requires; this asks the router for
    /// exactly those. Every column is walked separately, because a drive starts where THAT person's
    /// day has left them — the parent coming in from work and the child coming out of school are
    /// making two different journeys to the same field.</para>
    /// </summary>
    private async Task<TravelTable> MeasureTravel(DayAgenda agenda)
    {
        try
        {
            var home = TravelTable.NothingMeasured.Home;
            var legs = new List<(string From, string To)>();

            foreach (var column in columnMapper.Layout.People)
            {
                var day = agenda.Events.Where(e => e.Columns.Contains(column)).ToList();

                // Asked with no route table, so every located event reports the leg it would need.
                foreach (var travel in TravelPlan.For(day, home, (_, _) => 1))
                {
                    legs.Add((travel.From, travel.Event.Location!.Trim()));
                }
            }

            if (legs.Count == 0)
            {
                return TravelTable.NothingMeasured;
            }

            var measured = await routes.Measure(legs, agenda.Date.ToDateTime(TimeOnly.MinValue));
            return measured.AsTable(home);
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Travel times could not be measured for {Date}", agenda.Date);
            return TravelTable.NothingMeasured;
        }
    }
}
