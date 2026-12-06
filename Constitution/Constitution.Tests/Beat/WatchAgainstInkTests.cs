using Constitution.Domain.Workouts;
using Constitution.Infrastructure.Beat;
using Watch.Domain.Beat;
using static Constitution.Tests.Beat.BeatFakes;

namespace Constitution.Tests.Beat;

/// <summary>
/// W-8.1.2 (A25, A24): the watch is secondary evidence beside the ink. Where the two disagree the digest says so calmly, once per
/// finding, in words and counts only; a session the watch asked the owner to ease off in feeds the next week's plan. Invented week:
/// Sam's, starting Sunday 8 March 2026.
/// </summary>
public class WatchAgainstInkTests
{
    private static readonly DateOnly Monday = WeekStart.AddDays(1);

    private static readonly DateOnly Tuesday = WeekStart.AddDays(2);

    private static readonly DateOnly Thursday = WeekStart.AddDays(4);

    private static KeptSession Kept(string person, DateOnly day, SessionKind kind, SessionEnd ended = SessionEnd.Done, int easeOffs = 0)
    {
        var start = new DateTimeOffset(day.ToDateTime(new TimeOnly(18, 0)), TimeSpan.Zero);
        var marks = Enumerable.Range(0, easeOffs).Select(index => new EaseOffMark(TimeSpan.FromMinutes(5 + index), EaseOffReason.AboveMaximum)).ToList();
        var session = Session($"beat-{day:MMdd}-{person}", BeatTodayPlan.WorkoutId(person, day, BeatTodayPlan.KindOf(kind)), start, 30) with { Ended = ended, EaseOffs = marks };
        return new KeptSession(day, start.AddMinutes(31), true, session);
    }

    private static WatchBesideInk Compare(IReadOnlyList<InkDay> ink, params KeptSession[] kept) => WatchAgainstInk.Compare(Sam, WeekStart, ink, kept);

    [Fact]
    public void AgreementSaysNothing()
    {
        var result = Compare([new InkDay(Monday, SessionKind.Strength, SessionOutcome.Done)], Kept(Sam, Monday, SessionKind.Strength));
        Assert.Empty(result.Lines);
        Assert.Equal(0, result.EaseOffSessions);
    }

    [Fact]
    public void ATickTheWatchHasNothingForIsACalmLine()
    {
        var result = Compare(
            [new InkDay(Monday, SessionKind.Strength, SessionOutcome.Done), new InkDay(Thursday, SessionKind.Mobility, SessionOutcome.Done)],
            Kept(Sam, Monday, SessionKind.Strength));
        Assert.Equal(["Thursday’s mobility is checked off on the page; the watch has nothing for it."], result.Lines);
    }

    [Fact]
    public void AWeekTheWatchWasNotWornSaysNothing()
    {
        var result = Compare([new InkDay(Monday, SessionKind.Strength, SessionOutcome.Done), new InkDay(Thursday, SessionKind.Mobility, SessionOutcome.Done)]);
        Assert.Empty(result.Lines);
    }

    [Fact]
    public void AStruckOutDayTheWatchHasIsACalmLine()
    {
        var result = Compare([new InkDay(Tuesday, SessionKind.OutdoorCardio, SessionOutcome.Skipped)], Kept(Sam, Tuesday, SessionKind.OutdoorCardio));
        Assert.Equal(["Tuesday’s outdoor cardio is crossed out on the page, but the watch has it."], result.Lines);
    }

    [Fact]
    public void ATickedDayTheWatchStoppedEarlyIsACalmLine()
    {
        var result = Compare([new InkDay(Monday, SessionKind.Strength, SessionOutcome.Done)], Kept(Sam, Monday, SessionKind.Strength, SessionEnd.Stopped));
        Assert.Equal(["Monday’s strength is checked off on the page; the watch was stopped before the end."], result.Lines);
    }

    [Fact]
    public void AnUnreadDayIsNoDisagreement()
    {
        var result = Compare(
            [new InkDay(Monday, SessionKind.Strength, SessionOutcome.Unsettled), new InkDay(Thursday, SessionKind.Mobility, SessionOutcome.Unsettled)],
            Kept(Sam, Monday, SessionKind.Strength, SessionEnd.Stopped));
        Assert.Empty(result.Lines);
    }

    [Fact]
    public void EaseOffIsCountedInWordsAndFeedsThePlan()
    {
        var result = Compare(
            [new InkDay(Monday, SessionKind.Strength, SessionOutcome.Done), new InkDay(Thursday, SessionKind.Mobility, SessionOutcome.Done)],
            Kept(Sam, Monday, SessionKind.Strength, easeOffs: 2),
            Kept(Sam, Thursday, SessionKind.Mobility, easeOffs: 1));
        Assert.Equal(["Monday’s strength: the watch said Ease off twice.", "Thursday’s mobility: the watch said Ease off once."], result.Lines);
        Assert.Equal(2, result.EaseOffSessions);
    }

    [Fact]
    public void AnotherPersonsSessionIsNotTheirs()
    {
        var result = Compare(
            [new InkDay(Monday, SessionKind.Strength, SessionOutcome.Done), new InkDay(Tuesday, SessionKind.OutdoorCardio, SessionOutcome.Skipped)],
            Kept(Sam, Monday, SessionKind.Strength),
            Kept(Lee, Tuesday, SessionKind.OutdoorCardio, easeOffs: 3));
        Assert.Empty(result.Lines);
        Assert.Equal(0, result.EaseOffSessions);
    }

    [Fact]
    public void ASessionOutsideTheWeekIsNotCompared()
    {
        var result = Compare([new InkDay(Monday, SessionKind.Strength, SessionOutcome.Skipped)], Kept(Sam, WeekStart.AddDays(8), SessionKind.Strength, easeOffs: 2));
        Assert.Empty(result.Lines);
        Assert.Equal(0, result.EaseOffSessions);
    }

    [Fact]
    public void NoLineCarriesAReadingOrAMinute()
    {
        var result = Compare(
            [new InkDay(Monday, SessionKind.Strength, SessionOutcome.Done), new InkDay(Tuesday, SessionKind.OutdoorCardio, SessionOutcome.Skipped)],
            Kept(Sam, Monday, SessionKind.Strength, SessionEnd.Stopped, easeOffs: 5),
            Kept(Sam, Tuesday, SessionKind.OutdoorCardio));
        Assert.NotEmpty(result.Lines);
        Assert.Contains("Monday’s strength: the watch said Ease off 5 times.", result.Lines);
        Assert.All(result.Lines, line => Assert.DoesNotMatch("30|bpm|minute|zone|heart", line));
    }

    [Fact]
    public void LastWeeksEaseOffSessionsAreReadForTheNextWeek()
    {
        var next = WeekStart.AddDays(7);
        var read = new KeptSessionsRead.Held([
            Kept(Sam, Monday, SessionKind.Strength, easeOffs: 1),
            Kept(Sam, Thursday, SessionKind.Mobility, easeOffs: 2),
            Kept(Sam, Tuesday, SessionKind.OutdoorCardio),
            Kept(Lee, Tuesday, SessionKind.OutdoorCardio, easeOffs: 1),
            Kept(Sam, next.AddDays(1), SessionKind.Strength, easeOffs: 1),
        ]);
        Assert.Equal(2, WatchAgainstInk.EaseOffSessions(read, Sam, next));
    }

    [Fact]
    public void AnUnreadableOrEmptyFileFeedsNothing()
    {
        Assert.Equal(0, WatchAgainstInk.EaseOffSessions(new KeptSessionsRead.Unreadable("x"), Sam, WeekStart.AddDays(7)));
        Assert.Equal(0, WatchAgainstInk.EaseOffSessions(new KeptSessionsRead.NothingYet(), Sam, WeekStart.AddDays(7)));
    }
}
