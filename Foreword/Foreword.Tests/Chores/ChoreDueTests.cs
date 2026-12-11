using Foreword.Domain.Chores;
using Foreword.Domain.Tasks;
using Xunit;

namespace Foreword.Tests.Chores;

public class ChoreDueTests
{
    private static readonly DateOnly Monday = new(2026, 12, 14);

    private static SharedChore Chore(string id, TaskKind kind, DayOfWeek? on = null, DateOnly? due = null, DateOnly? doneOn = null) => new()
    {
        Task = new ForewordTask { Id = id, Title = id, Kind = kind, Repeat = on is null ? Repeat.Daily : Repeat.Weekly, On = on, Due = due },
        DoneOn = doneOn,
    };

    [Fact]
    public void OnlyWhatPrintsTodayAndIsNotDoneIsDue()
    {
        var chores = new[]
        {
            Chore("once", TaskKind.Once),
            Chore("future", TaskKind.Once, due: Monday.AddDays(3)),
            Chore("finished", TaskKind.Once, doneOn: Monday.AddDays(-2)),
            Chore("mondays", TaskKind.Rule, on: DayOfWeek.Monday),
            Chore("fridays", TaskKind.Rule, on: DayOfWeek.Friday),
            Chore("bins", TaskKind.Rule, doneOn: Monday),
        };

        var due = ChoreDue.On(chores, Monday, _ => 0, AwayPause.None);

        Assert.Equal(["once", "mondays"], due.Select(c => c.Id));
    }

    [Fact]
    public void ARepeatingChoreIsOneEntryHoweverManyDaysItHasBeenMissed()
    {
        var overdue = Chore("mondays", TaskKind.Rule, on: DayOfWeek.Monday, doneOn: Monday.AddDays(-21));

        var due = ChoreDue.On([overdue], Monday, _ => 0, AwayPause.None);

        Assert.Single(due);
    }
}
