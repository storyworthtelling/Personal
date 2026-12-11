using Foreword.Domain.Models;
using Foreword.Domain.Tasks;
using Foreword.Infrastructure.Calendar;

namespace Foreword.Infrastructure.Tasks;

/// <summary>
/// One person's day shape from the settings the app already keeps.
///
/// <para>The start is the person's own weekday shift, the same on every day of the week: a weekend
/// or a day off still means "before work" by the normal start, so a task's band does not change
/// because the calendar has no work block that day. The bedtime is the household's, from the
/// rhythm Foreword owns.</para>
/// </summary>
public static class DayShapes
{
    public static DayShape For(WorkScheduleOptions work, PersonColumn person, TimeOnly? bedtime) =>
        new(StartOf(work, person), bedtime);

    private static TimeOnly? StartOf(WorkScheduleOptions work, PersonColumn person)
    {
        var shift = work.Shifts.FirstOrDefault(candidate => candidate.Person == person && candidate.Enabled);

        return shift is not null && TimeOnly.TryParseExact(shift.Start, "HH:mm", out var start)
            ? start
            : null;
    }
}
