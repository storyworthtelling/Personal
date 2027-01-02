using Binding.Domain.Things;
using Storyworthtelling.Things;

namespace Binding.Tests.Things;

public class MendingTests
{
    private static readonly DateTimeOffset Now = new(2030, 5, 4, 18, 12, 0, TimeSpan.Zero);

    private static ThingEntry Broken(ThingKind kind = ThingKind.Light, ThingOutcome outcome = ThingOutcome.Silent)
    {
        var answer = new ThingAnswer(outcome, TimeSpan.Zero);
        return ThingBook.Empty.Found(new FoundThing("a", ThingRoad.Wiz, kind, "192.0.2.10"))
            .Asked("Wiz:a", Now, answer).Asked("Wiz:a", Now, answer).Entries[0];
    }

    [Fact]
    public void WhatBindingTriedIsTickedAndOneThingIsAskedAtATime()
    {
        var page = Mending.For(Broken(), others: 5, answering: 5, new TriedAlready(false), passed: 0);

        Assert.Equal("Most likely: it has no power", page.Cause);
        Assert.Equal([StepState.Done, StepState.Done, StepState.Now, StepState.Next, StepState.Next, StepState.Next], page.Steps.Select(step => step.State));
        Assert.Equal("Is it on at its own switch?", page.Current!.Title);
        Assert.Equal("It’s on now", page.Current.Act);
    }

    [Fact]
    public void AStepDoneOrSkippedGivesWayToTheNextUntilNoneIsLeft()
    {
        Assert.Equal("Turn it off for ten seconds, then on", Mending.For(Broken(), 5, 5, new TriedAlready(false), 1).Current!.Title);
        Assert.Null(Mending.For(Broken(), 5, 5, new TriedAlready(false), 4).Current);
    }

    [Fact]
    public void WhenNothingAnswersItIsTheWifi()
    {
        var page = Mending.For(Broken(), others: 5, answering: 0, new TriedAlready(false), 0);

        Assert.Equal("Most likely: this phone isn’t on your house’s Wi-Fi", page.Cause);
        Assert.Equal("Is this phone on your Wi-Fi?", page.Current!.Title);
    }

    [Fact]
    public void AThingThatTurnsBindingAwayOnlyNeedsLettingIn()
    {
        var page = Mending.For(Broken(outcome: ThingOutcome.Refused), 5, 0, new TriedAlready(true), 0);

        Assert.Equal("Let Binding in", Assert.Single(page.Steps).Title);
    }

    [Fact]
    public void ASmartLifeThingThatTurnsBindingAwayWasSetUpAgain()
    {
        var entry = Broken(ThingKind.Plug, ThingOutcome.Refused);
        var page = Mending.For(entry with { Thing = entry.Thing with { Road = ThingRoad.Tuya } }, 5, 5, new TriedAlready(true), 0);

        Assert.Equal("Most likely: it was set up again in Smart Life", page.Cause);
        Assert.DoesNotContain("WiZ", Assert.Single(page.Steps).Detail);
    }

    [Fact]
    public void APlugIsNotAskedAboutALamp() =>
        Assert.DoesNotContain(Mending.For(Broken(ThingKind.Plug), 5, 5, null, 0).Steps, step => step.Title.Contains("lamp", StringComparison.Ordinal));
}
