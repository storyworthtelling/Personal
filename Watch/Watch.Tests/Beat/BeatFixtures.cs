using Watch.Domain.Beat;

namespace Watch.Tests.Beat;

/// <summary>Invented sessions for Beat's tests: no real person, plan, heart or place.</summary>
public static class BeatFixtures
{
    public static readonly DateTimeOffset T0 = new(2026, 3, 14, 7, 0, 0, TimeSpan.Zero);

    public static readonly DateOnly Day = new(2026, 3, 14);

    // Digest-shaped ids, typed out so the fixtures need nothing from the code under test.
    public const string StrengthId = "w0123456789abcdef";

    public const string RunId = "wfedcba9876543210";

    public static readonly ZoneLimits Limits = new([98, 115, 132, 149, 166], 183);

    public static readonly BeatExercise Squat = new("Goblet squat", 3, 10, TimeSpan.Zero, TimeSpan.FromSeconds(45), 100, 120);

    public static readonly BeatExercise PushUp = new("Push-up", 2, 8, TimeSpan.Zero, TimeSpan.FromSeconds(30), 0, 0);

    public static readonly BeatExercise Plank = new("Plank", 1, 0, TimeSpan.FromSeconds(40), TimeSpan.Zero, 0, 0);

    public static readonly BeatWorkout Strength = new(StrengthId, BeatKind.Strength, TimeSpan.FromMinutes(35), 3, Limits, [Squat, PushUp, Plank]);

    public static readonly BeatWorkout Run = new(RunId, BeatKind.Run, TimeSpan.FromMinutes(30), 2, Limits,
        [new BeatExercise("Easy run", 1, 0, TimeSpan.FromMinutes(30), TimeSpan.Zero, 160, 170)]);

    public static readonly BeatSession Recorded = new(
        "beat-1", StrengthId, T0, T0.AddMinutes(38), SessionEnd.Done,
        [new HeartPoint(TimeSpan.FromSeconds(5), 92), new HeartPoint(TimeSpan.FromSeconds(10), 110), new HeartPoint(TimeSpan.FromSeconds(15), 131)],
        [new CadencePoint(TimeSpan.FromSeconds(5), 0), new CadencePoint(TimeSpan.FromSeconds(10), 12)],
        0,
        [new SetDone(0, 1, 10, TimeSpan.FromSeconds(60)), new SetDone(0, 2, 10, TimeSpan.FromSeconds(150))],
        [new EaseOffMark(TimeSpan.FromSeconds(140), EaseOffReason.NotRecovering)]);

    /// <summary>An invented household's dinner hour, six to seven, and whether the phone judged the person away for it (A28).</summary>
    public static readonly BeatDinner AwayAtDinner = new(new TimeOnly(18, 0), TimeSpan.FromMinutes(60), DinnerPresence.Away);

    public static readonly BeatDinner HomeAtDinner = AwayAtDinner with { Away = DinnerPresence.Home };

    /// <summary>The hour known, the evening not: the phone couldn't read the calendars (release E fix round).</summary>
    public static readonly BeatDinner UnknownAtDinner = AwayAtDinner with { Away = DinnerPresence.Unknown };

    public static readonly IReadOnlyDictionary<string, BeatMessage> Messages = new Dictionary<string, BeatMessage>
    {
        ["today ask"] = new TodayAsk(),
        ["today"] = new BeatToday(Day, Strength, MorningChange.None),
        ["swapped"] = new BeatToday(Day, Strength, new MorningChange(ChangeKind.Swapped, BeatKind.Run)),
        ["run today"] = new BeatToday(Day, Run, MorningChange.None),
        ["rest day"] = new BeatToday(Day, null, MorningChange.None),
        ["skipped"] = new BeatToday(Day, null, new MorningChange(ChangeKind.Skipped, BeatKind.Walk)),
        ["session"] = Recorded,
        ["run session"] = new BeatSession("beat-2", RunId, T0, T0.AddMinutes(31), SessionEnd.Stopped,
            [new HeartPoint(TimeSpan.Zero, 101), new HeartPoint(TimeSpan.FromSeconds(30), 142)],
            [new CadencePoint(TimeSpan.Zero, 150), new CadencePoint(TimeSpan.FromSeconds(30), 168)],
            3600, [], []),
        ["empty session"] = new BeatSession("beat-3", StrengthId, T0, T0, SessionEnd.Stopped, [], [], 0, [], []),
        ["kept"] = new SessionKept("beat-1"),
        ["dinner ask"] = new DinnerAsk(),
        ["away at dinner"] = new DinnerTonight(AwayAtDinner),
        ["home at dinner"] = new DinnerTonight(HomeAtDinner),
        ["unknown at dinner"] = new DinnerTonight(UnknownAtDinner),
        ["no dinner hour"] = new DinnerTonight(null),
        ["dinner unread"] = new DinnerTonight(null, Unread: true),
    };

    public static IEnumerable<object[]> Names() => Messages.Keys.Select(name => new object[] { name });
}
