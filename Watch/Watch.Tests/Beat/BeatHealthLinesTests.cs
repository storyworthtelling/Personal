using Watch.Domain.Beat;

namespace Watch.Tests.Beat;

/// <summary>
/// What Health Services did, said by a word and a count (P14 D4): availability, what the watch can measure, the permissions,
/// the exercise's start and end, an end the system chose, a heart that went quiet and came back. There is no adb check (the
/// owner's ruling): these lines are how the weekly log fixer learns what the watch did. Never a reading.
/// </summary>
public class BeatHealthLinesTests
{
    [Fact]
    public void AHealthLineIsAWordAndACount()
    {
        Assert.Equal("BEAT health: Started", BeatLogLines.Health(BeatHealthEvent.Started));
        Assert.Equal("BEAT health: MetricUnsupported 2", BeatLogLines.Health(BeatHealthEvent.MetricUnsupported, 2));
    }

    [Fact]
    public void EveryHealthEventIsAWord()
    {
        foreach (var healthEvent in Enum.GetValues<BeatHealthEvent>())
        {
            Assert.Matches(@"^BEAT health: [A-Za-z]+$", BeatLogLines.Health(healthEvent));
        }
    }

    [Fact]
    public void EveryOutcomeTheBriefNamesHasAWord()
    {
        // Availability, capability, permission, start and end, a reading gap, and an exercise the system ended.
        string[] named =
        [
            "Unavailable", "TypeUnsupported", "MetricUnsupported", "SensorsAsked", "SensorsAllowed", "HeartRefused", "StepsRefused",
            "Started", "NotStarted", "Ended", "NotEnded", "EndedBySystem", "ReadingGap", "ReadingsBack", "OffBody", "HeartAvailable",
            "OtherAppExercising", "LeftOverEnded", "RegistrationFailed",
        ];

        Assert.All(named, name => Assert.Contains(name, Enum.GetNames<BeatHealthEvent>()));
    }

    [Fact]
    public void TheWristSaysEaseOffAndTheTempoByCount()
    {
        Assert.Equal("BEAT wrist: EaseOffBuzzed", BeatLogLines.Wrist(BeatWristEvent.EaseOffBuzzed));
        Assert.Equal("BEAT wrist: EaseOffNotBuzzed", BeatLogLines.Wrist(BeatWristEvent.EaseOffNotBuzzed));
        Assert.Equal("BEAT wrist: TempoSent 41", BeatLogLines.Wrist(BeatWristEvent.TempoSent, 41));
    }

    [Theory]
    [InlineData(SystemEnd.PermissionLost, BeatHealthEvent.EndedPermissionLost)]
    [InlineData(SystemEnd.PauseExpired, BeatHealthEvent.EndedPauseExpired)]
    [InlineData(SystemEnd.MissingListener, BeatHealthEvent.EndedMissingListener)]
    [InlineData(SystemEnd.Superseded, BeatHealthEvent.EndedSuperseded)]
    [InlineData(SystemEnd.Unknown, BeatHealthEvent.EndedBySystem)]
    public void AnEndTheSystemChoseIsSaidByWhy(SystemEnd why, BeatHealthEvent said)
    {
        Assert.Equal(said, HealthEnds.Said(why));
    }
}
