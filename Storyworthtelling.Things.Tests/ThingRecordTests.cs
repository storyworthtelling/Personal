using Storyworthtelling.Things;

namespace Storyworthtelling.Things.Tests;

public class ThingRecordTests
{
    private static readonly DateTimeOffset Now = new(2030, 5, 4, 18, 0, 0, TimeSpan.Zero);

    private static ThingRecord After(params int?[] answers) => answers.Aggregate(ThingRecord.Empty, (record, took) => record.With(Now,
        took is { } milliseconds
            ? new ThingAnswer(ThingOutcome.Answered, TimeSpan.FromMilliseconds(milliseconds))
            : new ThingAnswer(ThingOutcome.Silent, TimeSpan.FromSeconds(4))));

    [Fact]
    public void AThingNeverAskedIsUnknown() => Assert.Equal(ThingHealth.Unknown, ThingRecord.Empty.Health(Now));

    [Fact]
    public void OneLostMessageIsOrdinaryAndTwoInARowAreNot()
    {
        Assert.Equal(ThingHealth.Steady, After(200, null).Health(Now));
        Assert.Equal(ThingHealth.NotAnswering, After(200, null, null).Health(Now));
        Assert.Equal(ThingHealth.Steady, After(null, null, 200).Health(Now));
    }

    [Fact]
    public void ItIsSlowOnceMoreThanOneInFiveIsPoorAndNotBeforeFiveAsks()
    {
        Assert.Equal(ThingHealth.Steady, After(3000, 3000, 3000, 3000).Health(Now));
        Assert.Equal(ThingHealth.Steady, After(3000, 200, 200, 200, 200).Health(Now));
        Assert.Equal(ThingHealth.Slow, After(3000, 3000, 200, 200, 200).Health(Now));
    }

    [Fact]
    public void AThingThatTurnsItAwayIsNotAnswering() =>
        Assert.Equal(ThingHealth.NotAnswering, After(200).With(Now, new ThingAnswer(ThingOutcome.Refused, TimeSpan.Zero)).Health(Now));

    [Fact]
    public void AWeekIsKept()
    {
        var record = After(200).With(Now.AddDays(8), new ThingAnswer(ThingOutcome.Answered, TimeSpan.FromMilliseconds(300)));
        Assert.Equal(300, Assert.Single(record.Asks).Milliseconds);
        Assert.Equal(ThingHealth.Unknown, record.Health(Now.AddDays(16)));
    }
}
