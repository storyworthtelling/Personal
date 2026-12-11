using Foreword.Domain.Models;
using Storyworthtelling.People;

namespace Foreword.Infrastructure.Chores;

/// <summary>The household's adults as the run needs them: where their blocks go, and what is already on their day.</summary>
public static class ChoreParticipants
{
    /// <summary>
    /// Children are not given chores here. An adult's blocks go on their own calendar, else on the one at their
    /// Google address, and one with neither has nowhere to write and is left out rather than guessed at.
    /// <paramref name="events"/> are the day's events with their columns assigned (and work blocks added); a
    /// shared event is in each of its people's days.
    /// </summary>
    public static IReadOnlyList<ChoreParticipant> From(HouseholdPeople people, IReadOnlyList<CalendarEvent> events) =>
    [
        .. people.Adults
            .Where(adult => (adult.CalendarId ?? adult.GoogleAddress) is not null)
            .Select(adult => new ChoreParticipant(
                adult.Id,
                (adult.CalendarId ?? adult.GoogleAddress)!,
                [.. events.Where(e => e.Columns.Contains(new PersonColumn(adult.Name)))])),
    ];
}
