using Constitution.Domain.Workouts;
using Constitution.Infrastructure.Beat;
using Constitution.Infrastructure.Workouts;
using Watch.Domain.Beat;
using static Constitution.Tests.Beat.BeatFakes;

namespace Constitution.Tests.Beat;

/// <summary>
/// P14 D2, W-7.1.2's phone half: today's workout from the saved week, as <c>beat/today</c> carries it (A25, A26). The morning's
/// swap is the run's own word for today against the placed session; a skip is the run's empty day, or the owner's skip on the tab.
/// </summary>
public class BeatTodayPlanTests
{
    private static readonly ZoneLimits Limits = new([90, 108, 126, 144, 162], 180);

    private static ExerciseDose? NoDose(string name) => null;

    private static BeatToday? Today(WorkoutWeekRecordRead record, bool skipped = false, Func<string, ExerciseDose?>? dose = null, ZoneLimits? limits = null) =>
        BeatTodayPlan.For(record, Sam, Morning, Zone, skipped, dose ?? NoDose, limits ?? Limits);

    [Fact]
    public void TheDaysPlacedSessionIsToday()
    {
        var today = Today(Week([Placed(Sam, Day, "Strength", 35, "Goblet squat", "Push-up")], []));

        var workout = Assert.IsType<BeatWorkout>(today!.Workout);
        Assert.Equal(Day, today.Day);
        Assert.Equal(MorningChange.None, today.Change);
        Assert.Equal(BeatKind.Strength, workout.Kind);
        Assert.Equal(TimeSpan.FromMinutes(35), workout.Length);
        Assert.Equal(["Goblet squat", "Push-up"], workout.Exercises.Select(exercise => exercise.Name));
        Assert.Equal(Limits, workout.Limits);
        Assert.Equal(BeatTodayPlan.WorkoutId(Sam, Day, BeatKind.Strength), workout.Id);
        Assert.True(BeatIds.IsWorkout(workout.Id));
    }

    [Fact]
    public void AnotherPersonsSessionIsNotToday()
    {
        var today = Today(Week([Placed(Lee, Day, "Strength", 35, "Goblet squat")], []));

        Assert.Equal(new BeatToday(Day, null, MorningChange.None), today);
    }

    [Fact]
    public void ARestDayIsTheDayAlone()
    {
        Assert.Equal(new BeatToday(Day, null, MorningChange.None), Today(Week([Placed(Sam, Day.AddDays(1), "Strength", 35, "Plank")], [])));
        Assert.Equal(new BeatToday(Day, null, MorningChange.None), Today(Week([], [Said(Sam, Day, null, null, null)])));
    }

    [Fact]
    public void TheMorningsSwapSaysWhatItWasSwappedFrom()
    {
        var record = Week(
            [Placed(Sam, Day, "Strength", 35, "Goblet squat")],
            [Said(Sam, Day, "Mobility", 20, 107, ["Cat-cow", "Hip circles"])]);

        var today = Today(record)!;

        Assert.Equal(new MorningChange(ChangeKind.Swapped, BeatKind.Strength), today.Change);
        var workout = today.Workout!;
        Assert.Equal(BeatKind.Mobility, workout.Kind);
        Assert.Equal(TimeSpan.FromMinutes(20), workout.Length);
        Assert.Equal(["Cat-cow", "Hip circles"], workout.Exercises.Select(exercise => exercise.Name));
        Assert.Equal(BeatTodayPlan.WorkoutId(Sam, Day, BeatKind.Mobility), workout.Id);
    }

    [Fact]
    public void ASwapWithNoExercisesSavedIsOnePartNamedForItsKind()
    {
        // A week saved before the run kept the swapped session's exercises: the session is still sent, as one part.
        var today = Today(Week([Placed(Sam, Day, "Strength", 35, "Goblet squat")], [Said(Sam, Day, "Mobility", 20, 107)]))!;

        var part = Assert.Single(today.Workout!.Exercises);
        Assert.Equal(BeatWords.Title(BeatKind.Mobility), part.Name);
        Assert.Equal(TimeSpan.FromMinutes(20), part.Length);
    }

    [Fact]
    public void TheRunsEmptyDaySkipsThePlacedSession()
    {
        var today = Today(Week([Placed(Sam, Day, "OutdoorCardio", 30, "Easy run")], [Said(Sam, Day, null, null, null)]));

        Assert.Equal(new BeatToday(Day, null, new MorningChange(ChangeKind.Skipped, BeatKind.Run)), today);
    }

    [Fact]
    public void ASkipOnTheTabSkipsIt()
    {
        var today = Today(Week([Placed(Sam, Day, "GentleWalk", 30, "Walk")], []), skipped: true);

        Assert.Equal(new BeatToday(Day, null, new MorningChange(ChangeKind.Skipped, BeatKind.Walk)), today);
    }

    [Fact]
    public void ASkipOnARestDayIsStillARestDay()
    {
        Assert.Equal(new BeatToday(Day, null, MorningChange.None), Today(Week([], []), skipped: true));
    }

    [Fact]
    public void AnUnreadableWeekIsNotAnswered()
    {
        // The wrist asks again; a guess would be a wrong workout.
        Assert.Null(Today(new WorkoutWeekRecordRead.Unreadable("The saved week couldn’t be read.")));
    }

    [Fact]
    public void NoWeekYetIsARestDay()
    {
        Assert.Equal(new BeatToday(Day, null, MorningChange.None), Today(new WorkoutWeekRecordRead.NothingYet()));
    }

    [Fact]
    public void AKindThisAppNeverWroteIsNotAnswered()
    {
        Assert.Null(Today(Week([Placed(Sam, Day, "Juggling", 30, "Three balls")], [])));
    }

    [Fact]
    public void TodayIsTheOwnersDayNotUtcs()
    {
        // Half past one in the morning in Auckland is still yesterday in UTC.
        var auckland = TimeZoneInfo.CreateCustomTimeZone("Plus13", TimeSpan.FromHours(13), "Plus13", "Plus13");
        var lateUtc = new DateTimeOffset(2026, 3, 10, 12, 30, 0, TimeSpan.Zero);

        var today = BeatTodayPlan.For(Week([Placed(Sam, Day, "Strength", 35, "Plank")], []), Sam, lateUtc, auckland, false, NoDose, Limits);

        Assert.Equal(Day, today!.Day);
        Assert.NotNull(today.Workout);
    }

    [Fact]
    public void StrengthTakesItsDoseAndRests()
    {
        var dose = new Dictionary<string, ExerciseDose> { ["Goblet squat"] = new(3, 10, 15) };
        var today = Today(Week([Placed(Sam, Day, "Strength", 35, "Goblet squat", "Push-up")], []), dose: name => dose.GetValueOrDefault(name));

        var squat = today!.Workout!.Exercises[0];
        Assert.Equal((3, 10), (squat.Sets, squat.Reps));
        Assert.Equal(BeatTodayPlan.StrengthRest, squat.Rest);
        Assert.Equal(TimeSpan.Zero, squat.Length);
        var pushUp = today.Workout.Exercises[1];
        Assert.Equal((BeatTodayPlan.StartingDose.Sets, BeatTodayPlan.StartingDose.Reps), (pushUp.Sets, pushUp.Reps));
    }

    [Fact]
    public void ARunIsItsLengthInEqualParts()
    {
        var today = Today(Week([Placed(Sam, Day, "Treadmill", 30, "Warm-up walk", "Easy jog")], []));

        Assert.All(today!.Workout!.Exercises, part =>
        {
            Assert.Equal((1, 0), (part.Sets, part.Reps));
            Assert.Equal(TimeSpan.FromMinutes(15), part.Length);
            Assert.Equal(TimeSpan.Zero, part.Rest);
        });
        Assert.Equal(BeatKind.Treadmill, today.Workout.Kind);
    }

    [Fact]
    public void TheTempoBandIsScoresBandForTheHeadline()
    {
        // The saved headline 137 is Score's steady band: 125 to 150 (A85).
        var today = Today(Week([Placed(Sam, Day, "Strength", 35, "Plank")], []));

        Assert.All(today!.Workout!.Exercises, part => Assert.Equal((125, 150), (part.TempoLow, part.TempoHigh)));
    }

    [Fact]
    public void NoLimitsTravelsWithoutThem()
    {
        var today = BeatTodayPlan.For(Week([Placed(Sam, Day, "Strength", 35, "Plank")], []), Sam, Morning, Zone, false, NoDose, null);

        Assert.Null(today!.Workout!.Limits);
    }

    [Fact]
    public void ALongNameIsCutAndManyAreCapped()
    {
        var names = Enumerable.Range(1, BeatLimits.Exercises + 5).Select(index => $"Exercise number {index} with a very long name indeed").ToArray();

        var today = Today(Week([Placed(Sam, Day, "Mobility", 40, names)], []));

        Assert.Equal(BeatLimits.Exercises, today!.Workout!.Exercises.Count);
        Assert.All(today.Workout.Exercises, part => Assert.True(part.Name.Length <= BeatLimits.Name));
    }

    [Fact]
    public void WhatItAnswersTheCodecReads()
    {
        var swapped = Today(Week([Placed(Sam, Day, "Strength", 35, "Goblet squat")], [Said(Sam, Day, "Mobility", 20, 107, ["Cat-cow"])]))!;
        var skipped = Today(Week([Placed(Sam, Day, "Strength", 35, "Goblet squat")], []), skipped: true)!;

        foreach (var answer in new[] { swapped, skipped, Today(Week([], []))! })
        {
            Assert.Equal(answer, BeatCodec.Decode(answer.Path, BeatCodec.Encode(answer)).Message);
        }
    }

    [Fact]
    public void EachKindHasItsWatchKindAndZone()
    {
        Assert.Equal(BeatKind.Strength, BeatTodayPlan.KindOf(SessionKind.Strength));
        Assert.Equal(BeatKind.Run, BeatTodayPlan.KindOf(SessionKind.OutdoorCardio));
        Assert.Equal(BeatKind.Treadmill, BeatTodayPlan.KindOf(SessionKind.Treadmill));
        Assert.Equal(BeatKind.Mobility, BeatTodayPlan.KindOf(SessionKind.Mobility));
        Assert.Equal(BeatKind.Walk, BeatTodayPlan.KindOf(SessionKind.GentleWalk));
        Assert.Equal([3, 3, 2, 3, 3, 3, 1], Enum.GetValues<BeatKind>().Select(BeatTodayPlan.ZoneFor));
    }

    [Fact]
    public void AWorkoutsIdNamesNoPersonOrDay()
    {
        var id = BeatTodayPlan.WorkoutId(Sam, Day, BeatKind.Run);

        Assert.DoesNotContain(Sam, id, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("2026", id, StringComparison.Ordinal);
        Assert.Equal(id, BeatTodayPlan.WorkoutId(" sam ", Day, BeatKind.Run));
        Assert.NotEqual(id, BeatTodayPlan.WorkoutId(Lee, Day, BeatKind.Run));
        Assert.Equal(BeatKind.Run, BeatTodayPlan.KindOfWorkout(id, Sam, Day));
        Assert.Null(BeatTodayPlan.KindOfWorkout(id, Lee, Day));
    }
}
