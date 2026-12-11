using Foreword.Domain.Interfaces;
using Foreword.Domain.Tasks;
using Foreword.Infrastructure.Calendar;
using Foreword.Infrastructure.Tasks;

namespace Foreword.Android;

/// <summary>
/// The owner's day shape, read from the settings the calendar screen writes and the household
/// rhythm Foreword keeps — never a copy, so changing a shift or the bedtime changes the next task
/// that is read.
/// </summary>
public sealed class OwnDayShape(IServiceProvider services) : IDayShapeSource
{
    public DayShape Current()
    {
        var settings = new CalendarSettings();
        settings.Reload();

        var owner = services.GetRequiredService<CalendarColumnMapper>().Owner;
        var bedtime = ForewordHousehold.FileFrom(services).People.Rhythm.Bedtime;

        return DayShapes.For(settings.Work, owner, bedtime);
    }
}
