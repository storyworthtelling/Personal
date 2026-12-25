using Foreword.Domain.Document;
using Xunit;

namespace Foreword.Tests.ReadBack;

public class ReadBackReportTests
{
    [Fact]
    public void NothingWrittenSaysNothing() =>
        Assert.Empty(ReadBackReport.Nothing.Lines());

    [Fact]
    public void EachKindOfThingThePenDidHasItsOwnLine()
    {
        var report = ReadBackReport.Nothing
            .WithEvent("Dentist")
            .WithEvent("Recital")
            .WithTask("Call the plumber")
            .WithTick("Vitamins");

        Assert.Equal(
            [
                "Added to the calendar: Dentist, Recital",
                "Added to your tasks: Call the plumber",
                "Checked off: Vitamins",
            ],
            report.Lines());
    }

    [Fact]
    public void WhatDidNotLandIsSaidSoItCanBeWrittenAgain()
    {
        var report = ReadBackReport.Nothing.WithEventNotAdded("Dentist").WithTickNotLanded("Empty the dishwasher");

        Assert.Equal(
            [
                "Couldn’t add to the calendar — write it again: Dentist",
                "Couldn’t check off: Empty the dishwasher",
            ],
            report.Lines());
    }

    [Fact]
    public void APageThatCouldNotBeReadSaysSoFirst()
    {
        var report = ReadBackReport.Nothing.WithPageUnread().WithEvent("Dentist");

        Assert.Equal("Yesterday’s page couldn’t be read, so some of what you wrote may not have been added.", report.Lines()[0]);
    }

    [Fact]
    public void TheLogLineCarriesCountsAndNoWords()
    {
        var report = ReadBackReport.Nothing.WithEvent("Dentist").WithTask("Call the plumber").WithTick("Vitamins").WithEventNotAdded("Recital");

        var line = report.LogLine(carried: 2);

        Assert.Equal("READBACK 1 events, 1 tasks, 1 ticks, 1 not added, 0 not ticked, 0 given a time, 2 carried, page read", line);
        Assert.DoesNotContain("Dentist", line);
    }
}
