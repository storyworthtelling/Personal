using Foreword.Domain.Interfaces;
using Foreword.Infrastructure.Calendar;
using Storyworthtelling.People;

namespace Foreword.Infrastructure.Chores;

/// <summary>
/// The run's inputs from the real calendars: the day's events as the morning reads them (columns assigned, work
/// blocks added), cut down to each adult by <see cref="ChoreParticipants"/>.
/// </summary>
public sealed class HouseholdChoreInputs(
    IGoogleCalendarClient googleCalendar,
    CalendarColumnMapper columnMapper,
    WorkScheduleAugmenter workAugmenter,
    Func<HouseholdPeople> people) : IChoreDayInputs
{
    public ChoreRhythm Rhythm => ChoreRhythm.From(people().Rhythm);

    public async Task<IReadOnlyList<ChoreParticipant>> ParticipantsAsync(DateOnly date, CancellationToken cancellationToken)
    {
        var read = await googleCalendar.GetEventsForDay(date);
        var wanted = read.Events.Where(e => !columnMapper.IsNotPrinted(e.SourceCalendarId)).ToList();
        var events = workAugmenter.Augment(columnMapper.Assign(wanted), date);
        return ChoreParticipants.From(people(), events);
    }
}
