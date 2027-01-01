using Foreword.Domain.Reading;
using Xunit;

namespace Foreword.Tests.Reading;

/// <summary>A plan's sheet read day by day: its passages however they were typed, the primary first, and the verse limit.</summary>
public class ReadingPlanTests
{
    private const string Sheet = """
        Date,Season,Psalm,Old Testament,Gospel,New Testament,Primary reading,Preaching series
        "Fri, Jan 1",Winter,Psalm 1,Isaiah 1,John 1:1–18,Colossians 1:1–8,John 1:1–18,"Beginnings, again"
        "Sat, Jan 2",Winter,Psalm 119:1–88; 89–176,Exodus 26; Exodus 27,Luke 1:1-2,James 4:13-5:6,Exodus 26,
        "Sun, Jan 3",Winter,Psalm 3,TBD — no passage assigned,Mark 99:1,Jude,Romans 8:1–4,
        """;

    [Theory]
    [InlineData("John 1:1–18", "John 1:1–18", 18)]
    [InlineData("1 Kings 11:1-13", "1 Kings 11:1–13", 13)]
    [InlineData("Psalm 23", "Psalm 23", 6)]
    [InlineData("Psalms 23", "Psalm 23", 6)]
    [InlineData("Proverbs 13:10", "Proverbs 13:10", 1)]
    [InlineData("Genesis 1:26–2:3", "Genesis 1:26–2:3", 9)]
    [InlineData("Deuteronomy 5:1–6, 15", "Deuteronomy 5:1–6, 15", 7)]
    [InlineData("Luke 15:1-2,11-32", "Luke 15:1–2, 11–32", 24)]
    [InlineData("Psalm 119:1–88; 89–176", "Psalm 119:1–88, 89–176", 176)]
    [InlineData("Psalm 1-2", "Psalm 1–2", 18)]
    [InlineData("Jude", "Jude", 25)]
    [InlineData("Jude 5-9", "Jude 5–9", 5)]
    [InlineData("Song of Songs 2:1-4", "Song of Solomon 2:1–4", 4)]
    [InlineData("1 Cor 13", "1 Corinthians 13", 13)]
    [InlineData("John 3:16a", "John 3:16", 1)]
    public void APassageIsReadHoweverItWasTyped(string written, string name, int verses)
    {
        var passage = Assert.Single(BiblePassage.Read(written)!);
        Assert.Equal(name, passage.Name);
        Assert.Equal(verses, passage.Verses);
    }

    [Fact]
    public void TwoBooksInACellAreTwoPassages() =>
        Assert.Equal(["Genesis 1:26–2:3", "Exodus 25:8"], BiblePassage.Read("Genesis 1:26-2:3; Exodus 25:8")!.Select(p => p.Name));

    [Theory]
    [InlineData("TBD — no passage assigned")]
    [InlineData("")]
    [InlineData("Mark 99:1")]
    [InlineData("John 1:18–1")]
    [InlineData("Hezekiah 3:1")]
    [InlineData("John")]
    [InlineData("12")]
    public void WhatTheBibleDoesNotHaveIsNoPassage(string written) => Assert.Null(BiblePassage.Read(written));

    [Fact]
    public void ADayIsReadByItsColumnsWithThePrimaryMarked()
    {
        var day = ReadingPlanSheet.DayOn(Sheet, "WELLSPRING_2027_Reading_Plan", new DateOnly(2027, 1, 1))!;

        Assert.Equal("Wellspring", day.Label);
        Assert.Equal("Beginnings, again · Winter", day.Note);
        Assert.Equal("Psalm 1 · Isaiah 1 · John 1:1–18 · Colossians 1:1–8", day.Line);
        Assert.Equal("John 1:1–18", day.PrimaryFirst[0].Name);
        Assert.Equal("Wellspring: John 1:1–18", day.PrimaryLine);
    }

    [Fact]
    public void LastYearsSheetSaysNothingThisYear()
    {
        Assert.Null(ReadingPlanSheet.DayOn(Sheet, "Plan", new DateOnly(2028, 1, 1)));
        Assert.Null(ReadingPlanSheet.DayOn(string.Empty, "Plan", new DateOnly(2027, 1, 1)));
    }

    [Fact]
    public void ACellThatNamesNothingIsLeftOutAndAPrimaryOfItsOwnIsAdded()
    {
        var day = ReadingPlanSheet.DayOn(Sheet, "Plan", new DateOnly(2027, 1, 3))!;

        Assert.Equal(["Romans 8:1–4", "Psalm 3", "Mark 99:1", "Jude"], day.Readings.Select(r => r.Name));
        Assert.Contains("Mark 99:1", ReadingFit.Of(day).Named);
    }

    [Fact]
    public void OverTheLimitThePrimaryPrintsAndWhatDoesNotFitIsNamed()
    {
        var fit = ReadingFit.Of(ReadingPlanSheet.DayOn(Sheet, "Plan", new DateOnly(2027, 1, 2))!);

        Assert.Equal(["Exodus 26", "Exodus 27", "Luke 1:1–2", "James 4:13–5:6"], fit.Printed.Select(r => r.Name));
        Assert.Equal(["Psalm 119:1–88, 89–176"], fit.Named);
        Assert.True(fit.Printed.Sum(r => r.Passage!.Verses) <= ReadingFit.MostVerses);
    }

    [Fact]
    public void AFirstReadingLongerThanTheLimitPrintsAsFarAsItGoes()
    {
        var psalm = Assert.Single(BiblePassage.Read("Psalm 119")!);
        var fit = ReadingFit.Of(new PlanDay("Plan", "", [new PlannedReading(psalm.Name, psalm, true)]));

        Assert.Equal("Psalm 119:1–100", Assert.Single(fit.Printed).Name);
        Assert.Equal("Psalm 119:101–176", Assert.Single(fit.Named));
    }

    [Theory]
    [InlineData("WELLSPRING_2027_Reading_Plan", "Wellspring")]
    [InlineData("WELLSPRING-2027.pdf", "Wellspring")]
    [InlineData("2027.pdf", "Reading")]
    [InlineData("2027 Bible reading plan", "Reading")]
    [InlineData("Reading plan", "Reading")]
    public void ThePlanIsNamedByItsSheet(string sheet, string label) => Assert.Equal(label, ReadingPlanSheet.LabelOf(sheet));
}
