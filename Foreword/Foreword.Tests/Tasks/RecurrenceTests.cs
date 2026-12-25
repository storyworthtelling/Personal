using Foreword.Domain.Document;
using Foreword.Domain.Tasks;
using Foreword.Infrastructure.Calendar;
using Xunit;

namespace Foreword.Tests.Tasks;

/// <summary>
/// The repeating-task editor (Release 2, the owner's approved mock-up): a rule repeats every so many
/// days, weeks, months or years, on several weekdays, by a month's date, weekday or last day, or a
/// while after it was last done. Every case is a rule said out loud, checked on a real calendar.
/// </summary>
public class RecurrenceTests
{
    private static ForewordTask Rule(Repeat repeat, int every = 1, DateOnly? starts = null) => new()
    {
        Id = "r",
        Title = "Water the ferns",
        Kind = TaskKind.Rule,
        Repeat = repeat,
        Every = every,
        Starts = starts,
    };

    private static DateOnly D(int month, int day, int year = 2026) => new(year, month, day);

    [Fact]
    public void ADailyRuleWithoutAnIntervalFallsEveryDay()
    {
        var rule = Rule(Repeat.Daily);

        Assert.True(Recurrence.Prints(rule, D(12, 21)));
        Assert.True(Recurrence.Prints(rule, D(12, 22)));
    }

    [Fact]
    public void EveryThreeDaysCountsFromTheDayItStarted()
    {
        var rule = Rule(Repeat.Daily, every: 3, starts: D(12, 20));

        Assert.Equal([D(12, 20), D(12, 23), D(12, 26)], Recurrence.Next(rule, D(12, 20), 3));
        Assert.False(Recurrence.Prints(rule, D(12, 19)));
    }

    [Fact]
    public void EveryOtherSundayCountsWholeWeeksFromItsStart()
    {
        var rule = Rule(Repeat.Weekly, every: 2, starts: D(12, 20)) with { Days = [DayOfWeek.Sunday] };

        Assert.Equal([D(12, 20), D(1, 3, 2027), D(1, 17, 2027)], Recurrence.Next(rule, D(12, 19), 3));
    }

    [Fact]
    public void AWeekCanHoldSeveralDaysAndIsStillOneTask()
    {
        var rule = Rule(Repeat.Weekly) with { Days = [DayOfWeek.Tuesday, DayOfWeek.Thursday] };

        Assert.Equal([D(12, 22), D(12, 24), D(12, 29)], Recurrence.Next(rule, D(12, 21), 3));
    }

    /// <summary>A weekly rule stored before several days existed still fires on its one day.</summary>
    [Fact]
    public void AnOldWeeklyRuleKeepsItsOneDay()
    {
        var rule = Rule(Repeat.Weekly) with { On = DayOfWeek.Friday };

        Assert.Equal([DayOfWeek.Friday], Recurrence.WeekDays(rule));
        Assert.True(Recurrence.Prints(rule, D(12, 25)));
        Assert.False(Recurrence.Prints(rule, D(12, 24)));
    }

    [Fact]
    public void MonthlyByDateKeepsTheDate()
    {
        var rule = Rule(Repeat.Monthly, starts: D(12, 26)) with { MonthlyBy = MonthlyBy.Date };

        Assert.Equal([D(12, 26), D(1, 26, 2027), D(2, 26, 2027)], Recurrence.Next(rule, D(12, 20), 3));
    }

    /// <summary>"The 31st" never quietly skips a short month: it lands on that month's last day.</summary>
    [Fact]
    public void TheThirtyFirstLandsOnAShortMonthsLastDay()
    {
        var rule = Rule(Repeat.Monthly, starts: D(1, 31, 2027)) with { MonthlyBy = MonthlyBy.Date };

        Assert.Equal([D(1, 31, 2027), D(2, 28, 2027), D(3, 31, 2027)], Recurrence.Next(rule, D(1, 1, 2027), 3));
    }

    [Fact]
    public void TheLastFridayOfTheMonth()
    {
        // 26 December 2025 is a Friday in the month's last seven days.
        var rule = Rule(Repeat.Monthly, starts: D(12, 26, 2025)) with { MonthlyBy = MonthlyBy.Weekday };

        Assert.Equal([D(12, 26, 2025), D(1, 30), D(2, 27)], Recurrence.Next(rule, D(12, 1, 2025), 3));
    }

    [Fact]
    public void TheSecondTuesdayOfEveryOtherMonth()
    {
        var rule = Rule(Repeat.Monthly, every: 2, starts: D(12, 8)) with { MonthlyBy = MonthlyBy.Weekday };

        Assert.Equal([D(12, 8), D(2, 9, 2027), D(4, 13, 2027)], Recurrence.Next(rule, D(12, 1), 3));
    }

    [Fact]
    public void TheLastDayOfTheMonth()
    {
        var rule = Rule(Repeat.Monthly, starts: D(11, 10)) with { MonthlyBy = MonthlyBy.LastDay };

        Assert.Equal([D(11, 30), D(12, 31), D(1, 31, 2027)], Recurrence.Next(rule, D(11, 1), 3));
    }

    [Fact]
    public void AYearlyRuleKeepsItsMonth()
    {
        var rule = Rule(Repeat.Yearly, starts: D(3, 14)) with { MonthlyBy = MonthlyBy.Date };

        Assert.Equal([D(3, 14, 2027), D(3, 14, 2028)], Recurrence.Next(rule, D(12, 20), 2));
    }

    [Fact]
    public void AMonthlyRuleWithNoStartNeverFalls()
    {
        Assert.Empty(Recurrence.Next(Rule(Repeat.Monthly), D(12, 20), 3));
    }

    [Fact]
    public void TheSeasonStillHolds()
    {
        var rule = Rule(Repeat.Daily) with { Season = new SeasonRange(4, 10) };

        Assert.False(Recurrence.Prints(rule, D(12, 20)));
        Assert.True(Recurrence.Prints(rule, D(4, 1, 2027)));
    }

    // ---- after it's done ----

    private static ForewordTask Filter(DateOnly? done, DateOnly? starts = null) =>
        Rule(Repeat.Monthly, every: 3, starts: starts ?? D(9, 1)) with { FromDone = true, DoneOn = done };

    [Fact]
    public void AfterItsDoneCountsFromTheLastTick()
    {
        var rule = Filter(done: D(10, 4));

        Assert.Equal(D(1, 4, 2027), Recurrence.NextAfterDone(rule));
        Assert.False(Recurrence.Prints(rule, D(1, 3, 2027)));
        Assert.True(Recurrence.Prints(rule, D(1, 4, 2027)));
    }

    /// <summary>It keeps printing every morning until the pen ticks it.</summary>
    [Fact]
    public void AfterItsDoneKeepsPrintingUntilTicked()
    {
        Assert.True(Recurrence.Prints(Filter(done: D(10, 4)), D(2, 20, 2027)));
    }

    [Fact]
    public void NeverTickedCountsFromTheDayItStarted()
    {
        Assert.Equal(D(12, 1), Recurrence.NextAfterDone(Filter(done: null, starts: D(9, 1))));
    }

    [Fact]
    public void ATickRestartsTheClock()
    {
        var ticked = TaskTicks.Close(Filter(done: D(10, 4)), D(1, 9, 2027));

        Assert.Equal(D(1, 9, 2027), ticked!.DoneOn);
        Assert.Equal(D(4, 9, 2027), Recurrence.NextAfterDone(ticked));
    }

    [Fact]
    public void AFixedRuleHasNothingToClose()
    {
        Assert.Null(TaskTicks.Close(Rule(Repeat.Daily), D(12, 20)));
    }

    [Fact]
    public void AfterItsDoneOffersOnlyItsNextDate()
    {
        Assert.Equal([D(1, 4, 2027)], Recurrence.Next(Filter(done: D(10, 4)), D(12, 20), 3));
    }

    // ---- the placement and the post-it ----

    [Fact]
    public void ThePageUsesTheRule()
    {
        var rule = Rule(Repeat.Weekly) with { Days = [DayOfWeek.Tuesday, DayOfWeek.Thursday] };
        var away = new AwayPause();

        Assert.Single(TaskPlacement.ForToday([rule], D(12, 24), _ => 0, away));
        Assert.Empty(TaskPlacement.ForToday([rule], D(12, 23), _ => 0, away));
    }

    [Fact]
    public void AnOverdueFilterSaysSinceWhen()
    {
        var printed = TaskPlacement.ForToday([Filter(done: D(10, 4))], D(1, 8, 2027), _ => 0, new AwayPause());

        Assert.Equal("due Monday", Assert.Single(printed).Note);
    }

    [Fact]
    public void ARuleTickedAfterItsDoneIsNotStruckOnTheBoard()
    {
        var note = TaskBoard.Lay([Filter(done: D(10, 4))]).Single().Notes.Single();

        Assert.False(note.Done);
    }

    [Theory]
    [InlineData(Repeat.Daily, 1, "Every day")]
    [InlineData(Repeat.Daily, 3, "Every 3 days")]
    [InlineData(Repeat.Weekly, 1, "Every Sunday")]
    [InlineData(Repeat.Weekly, 2, "Every other Sunday")]
    [InlineData(Repeat.Weekly, 3, "Every 3 weeks on Sunday")]
    public void TheRuleInWords(Repeat repeat, int every, string words)
    {
        var rule = Rule(repeat, every, D(12, 21)) with { Days = [DayOfWeek.Sunday] };

        Assert.Equal(words, Recurrence.Words(rule));
    }

    [Fact]
    public void SeveralDaysInWords()
    {
        var rule = Rule(Repeat.Weekly) with { Days = [DayOfWeek.Thursday, DayOfWeek.Tuesday] };

        Assert.Equal("Every Tuesday and Thursday", Recurrence.Words(rule));
    }

    [Theory]
    [InlineData(MonthlyBy.Date, 1, "The 26th of every month")]
    [InlineData(MonthlyBy.Weekday, 1, "The last Friday of every month")]
    [InlineData(MonthlyBy.LastDay, 1, "The last day of every month")]
    [InlineData(MonthlyBy.Date, 2, "The 26th of every other month")]
    [InlineData(MonthlyBy.Weekday, 3, "The last Friday of every 3 months")]
    public void AMonthInWords(MonthlyBy by, int every, string words)
    {
        var rule = Rule(Repeat.Monthly, every, D(12, 26, 2025)) with { MonthlyBy = by };

        Assert.Equal(words, Recurrence.Words(rule));
    }

    [Fact]
    public void AYearInWords()
    {
        Assert.Equal("Every year on 14 March",
            Recurrence.Words(Rule(Repeat.Yearly, starts: D(3, 14)) with { MonthlyBy = MonthlyBy.Date }));
        Assert.Equal("Every year on the second Saturday of March",
            Recurrence.Words(Rule(Repeat.Yearly, starts: D(3, 14)) with { MonthlyBy = MonthlyBy.Weekday }));
    }

    [Fact]
    public void AfterItsDoneInWords()
    {
        Assert.Equal("3 months after it’s done", Recurrence.Words(Filter(done: null)));
    }

    [Fact]
    public void TheMonthsThreeChoicesComeFromItsStart()
    {
        Assert.Equal(
            ["The 26th", "The last Friday", "The last day"],
            Recurrence.MonthChoices(D(12, 26, 2025), Repeat.Monthly).Select(choice => choice.Words));
        Assert.Equal(
            ["The 8th", "The second Tuesday", "The last day"],
            Recurrence.MonthChoices(D(12, 8), Repeat.Monthly).Select(choice => choice.Words));
        Assert.Equal(
            ["14 March", "The second Saturday of March", "The last day of March"],
            Recurrence.MonthChoices(D(3, 14), Repeat.Yearly).Select(choice => choice.Words));
    }

    /// <summary>The stepper for "after it's done" walks a ladder of sensible gaps.</summary>
    [Fact]
    public void TheAfterItsDoneLadderStepsThroughUnits()
    {
        var rule = Filter(done: null) with { Repeat = Repeat.Weekly, Every = 3 };

        var up = Recurrence.StepAfterDone(rule, +1);
        Assert.Equal((Repeat.Monthly, 1), (up.Repeat, up.Every));

        var down = Recurrence.StepAfterDone(rule with { Repeat = Repeat.Daily, Every = 1 }, -1);
        Assert.Equal((Repeat.Daily, 1), (down.Repeat, down.Every));
    }

    [Fact]
    public void TheIntervalInWords()
    {
        Assert.Equal("2 weeks", Recurrence.Interval(Rule(Repeat.Weekly, 2)));
        Assert.Equal("1 month", Recurrence.Interval(Rule(Repeat.Monthly)));
    }

    [Fact]
    public void TheNewFieldsAreStoredAsWordsAndAnOldRuleStillReads()
    {
        var rule = Rule(Repeat.Monthly, 2, D(12, 26)) with
        {
            MonthlyBy = MonthlyBy.Weekday, Days = [DayOfWeek.Tuesday], FromDone = false,
        };

        var written = CalendarMappingCodec.Write(rule);
        Assert.Contains("\"Monthly\"", written, StringComparison.Ordinal);
        Assert.Contains("\"Weekday\"", written, StringComparison.Ordinal);
        Assert.Contains("\"Tuesday\"", written, StringComparison.Ordinal);

        var back = CalendarMappingCodec.Read<ForewordTask>(written)!;
        Assert.Equal(2, back.Every);
        Assert.Equal(D(12, 26), back.Starts);
        Assert.Equal([DayOfWeek.Tuesday], back.Days);

        var old = CalendarMappingCodec.Read<ForewordTask>("""{ "Id": "v", "Title": "Vitamins", "Kind": "Rule" }""")!;
        Assert.Equal(1, old.Every);
        Assert.Empty(old.Days);
        Assert.False(old.FromDone);
    }

    [Fact]
    public void TheNextThreeAreSaidUnderTheForm()
    {
        var rule = Rule(Repeat.Weekly, 2, D(12, 20)) with { Days = [DayOfWeek.Sunday] };

        Assert.Equal("Next: Sun 20 Dec · Sun 3 Jan · Sun 17 Jan", Recurrence.NextLine(rule, D(12, 19)));
        Assert.Equal("Next: Mon 4 Jan, then 3 months after you check it off", Recurrence.NextLine(Filter(done: D(10, 4)), D(12, 20)));
        Assert.Equal("It doesn’t come up in the next four years.", Recurrence.NextLine(Rule(Repeat.Monthly), D(12, 20)));
    }

    [Fact]
    public void WhenItWasLastDone()
    {
        Assert.Equal("Checked off on the page, Sun 4 Oct", Recurrence.LastDone(Filter(done: D(10, 4))));
        Assert.Equal("Not checked off yet; counting from Tue 1 Sep", Recurrence.LastDone(Filter(done: null, starts: D(9, 1))));
    }
}
