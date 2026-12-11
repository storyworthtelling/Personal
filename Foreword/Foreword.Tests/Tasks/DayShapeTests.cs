using Foreword.Domain.Models;
using Foreword.Domain.Tasks;
using Foreword.Infrastructure.Calendar;
using Foreword.Infrastructure.Tasks;
using Xunit;

namespace Foreword.Tests.Tasks;

/// <summary>
/// The shape of one person's day: when their own work starts and when the children go to bed.
/// Each person's list consults their own start (Phase 0), and a weekend uses the normal one.
/// </summary>
public class DayShapeTests
{
    private static readonly PersonColumn Sam = new("Sam");
    private static readonly PersonColumn Lee = new("Lee");

    private static WorkScheduleOptions Work() => new()
    {
        Shifts =
        [
            new WorkShift { Person = Sam, Start = "08:00", End = "16:00" },
            new WorkShift { Person = Lee, Start = "09:30", End = "17:30" },
        ],
    };

    [Fact]
    public void EachPersonUsesTheirOwnStart()
    {
        Assert.Equal(new TimeOnly(8, 0), DayShapes.For(Work(), Sam, null).WorkStart);
        Assert.Equal(new TimeOnly(9, 30), DayShapes.For(Work(), Lee, null).WorkStart);
    }

    [Fact]
    public void TheBedtimeIsTheHouseholds()
    {
        var shape = DayShapes.For(Work(), Sam, new TimeOnly(19, 30));

        Assert.Equal(new TimeOnly(19, 30), shape.Bedtime);
    }

    [Fact]
    public void ASwitchedOffShiftIsNoStart()
    {
        var work = Work();
        work.Shifts[0].Enabled = false;

        Assert.Null(DayShapes.For(work, Sam, null).WorkStart);
    }

    [Fact]
    public void SomeoneWithNoShiftHasNoStart()
    {
        Assert.Null(DayShapes.For(Work(), new PersonColumn("Robin"), null).WorkStart);
    }

    [Fact]
    public void AStoredStartThatIsNotATimeIsNoStart()
    {
        var work = Work();
        work.Shifts[0].Start = "early";

        Assert.Null(DayShapes.For(work, Sam, null).WorkStart);
    }
}
