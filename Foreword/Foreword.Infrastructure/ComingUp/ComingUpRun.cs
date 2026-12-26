using Foreword.Domain.Calendar;
using Foreword.Domain.ComingUp;
using Foreword.Domain.Interfaces;
using Foreword.Infrastructure.Calendar;
using Foreword.Infrastructure.Chores;
using Storyworthtelling.People;

namespace Foreword.Infrastructure.ComingUp;

/// <summary>What one look did, in counts.</summary>
public sealed record ComingUpResult(int Birthdays, int Events, int GiftsAsked, int GiftsGone, bool ReadAll, bool ContactsRead)
{
    public string LogLine() =>
        $"COMING UP {Birthdays} birthdays, {Events} events; {GiftsAsked} gifts asked for or moved, {GiftsGone} taken away" // not copy: a log line
        + (ReadAll ? string.Empty : "; a calendar wouldn’t open")
        + (ContactsRead ? string.Empty : "; no contacts");
}

/// <summary>
/// One morning's look at what is coming up: the household's and the contacts' birthdays, and the school events and parties on
/// the calendars. It asks for the gifts a week ahead, before the chores are planned so a shared one is planned the same
/// morning, and leaves the page's lines in <see cref="ComingUpFile"/>.
/// </summary>
/// <param name="contacts">The phone's contacts' birthdays, or null when they can't be read.</param>
public sealed class ComingUpRun(
    IGoogleCalendarClient calendar,
    CalendarColumnMapper mapper,
    ISchoolReader reader,
    ITaskStore tasks,
    ChoreFile chores,
    ComingUpFile file,
    Func<HouseholdPeople> people,
    Func<string?> me,
    Func<IReadOnlyList<ContactBirthday>?> contacts)
{
    public async Task<ComingUpResult> RunAsync(DateOnly today, CancellationToken cancellationToken)
    {
        var household = new OccasionHousehold(
            [.. people().People.Select(person => new HouseholdBirthday(person.Id, person.Name, person.Birthdate, person.IsChild))], me());
        var known = contacts();
        var birthdays = Occasions.Birthdays(household, known ?? [], today);
        var (events, readAll) = await EventsAsync(household, today, cancellationToken);

        var book = file.Book.Heard([.. birthdays, .. events], today);
        var held = (await chores.ReadAsync(cancellationToken)).Chores;
        var plan = GiftTasks.Plan(book, tasks.All(), held, today, household.Me, readAll);

        foreach (var task in plan.Tasks)
        {
            tasks.Save(task);
        }

        foreach (var chore in plan.Chores)
        {
            await chores.SaveAsync(chore, cancellationToken);
        }

        foreach (var gone in plan.Gone)
        {
            if (gone.Shared)
            {
                await chores.DeleteAsync(gone.Id, cancellationToken);
            }
            else
            {
                tasks.Delete(gone.Id);
            }
        }

        // Last, so a gift that couldn't be saved is asked for again.
        file.Change(_ => plan.Book);
        return new ComingUpResult(birthdays.Count, events.Count, plan.Tasks.Count + plan.Chores.Count, plan.Gone.Count, readAll, known is not null);
    }

    private async Task<(IReadOnlyList<Occasion> Events, bool ReadAll)> EventsAsync(OccasionHousehold household, DateOnly today, CancellationToken cancellationToken)
    {
        var before = file.Book.Found.Where(occasion => occasion.Kind != OccasionKind.Birthday && occasion.On >= today).ToList();
        CalendarRead read;
        try
        {
            read = await calendar.GetEventsInRange(today, today.AddDays(Occasions.DaysAhead));
        }
        catch (Exception exception) when (exception is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
        {
            // No network or no sign-in: the birthdays still stand, and so does what the last look found.
            return (before, false);
        }

        var look = new OccasionCalendar(mapper.Assign(read.Events), IsHouseholds, id => !mapper.IsNotPrinted(id));
        var judged = file.Book.Judged;
        var asked = Occasions.ToRead(look, title => judged.TryGetValue(title, out var said) ? said : null, today);
        if (asked.Count > 0)
        {
            var answers = await reader.ReadAsync(asked, cancellationToken);
            var titles = read.Events.Select(e => e.Title).ToHashSet();
            file.Change(book => book.WithJudged(answers.ToDictionary(answer => asked[answer.Key], answer => answer.Value), titles));
            judged = file.Book.Judged;
        }

        var found = Occasions.Events(look, household, title => judged.TryGetValue(title, out var said) ? said : null, today);
        return read.Unreadable.Count == 0
            ? (found, true)
            : ([.. found.Concat(before).DistinctBy(occasion => occasion.Source)], false);
    }

    /// <summary>The family's calendar, a child's, or one the owner shares out among everybody.</summary>
    private bool IsHouseholds(string calendarId)
    {
        var household = people();
        return calendarId == household.Rhythm.FamilyCalendarId || household.ChildrenCalendarIds.Contains(calendarId) || mapper.IsShared(calendarId);
    }
}
