using Watch.Domain.Beat;

namespace Watch.Tests.Beat;

/// <summary>Beat's words (P14 D1): the mockups' own, a session's title from its kind, and the morning's change.</summary>
public class BeatWordsTests
{
    [Fact]
    public void TheMockupsWords()
    {
        Assert.Equal("Ease off", BeatWords.EaseOff);
        Assert.Equal("Strength", BeatWords.Title(BeatKind.Strength));
        Assert.Equal("Swapped from a run", BeatWords.Change(new MorningChange(ChangeKind.Swapped, BeatKind.Run)));
    }

    [Theory]
    [InlineData(BeatKind.Strength, "Strength")]
    [InlineData(BeatKind.Run, "Run")]
    [InlineData(BeatKind.Walk, "Walk")]
    [InlineData(BeatKind.Treadmill, "Treadmill")]
    [InlineData(BeatKind.Cycle, "Ride")]
    [InlineData(BeatKind.Row, "Row")]
    [InlineData(BeatKind.Mobility, "Mobility")]
    public void EveryKindHasATitle(BeatKind kind, string title)
    {
        Assert.Equal(title, BeatWords.Title(kind));
    }

    [Theory]
    [InlineData(ChangeKind.Swapped, BeatKind.Strength, "Swapped from strength")]
    [InlineData(ChangeKind.Swapped, BeatKind.Walk, "Swapped from a walk")]
    [InlineData(ChangeKind.Swapped, BeatKind.Treadmill, "Swapped from the treadmill")]
    [InlineData(ChangeKind.Swapped, BeatKind.Cycle, "Swapped from a ride")]
    [InlineData(ChangeKind.Swapped, BeatKind.Row, "Swapped from a row")]
    [InlineData(ChangeKind.Swapped, BeatKind.Mobility, "Swapped from mobility")]
    [InlineData(ChangeKind.Skipped, BeatKind.Run, "Today’s run was skipped")]
    [InlineData(ChangeKind.Skipped, BeatKind.Strength, "Today’s strength was skipped")]
    public void TheMorningsChangeIsSaid(ChangeKind what, BeatKind from, string words)
    {
        Assert.Equal(words, BeatWords.Change(new MorningChange(what, from)));
    }

    [Fact]
    public void NoChangeSaysNothing()
    {
        Assert.Null(BeatWords.Change(MorningChange.None));
    }

    [Fact]
    public void TheEatingOutCardsWords()
    {
        // A28: a reminder to log food, in the suite's fixed copy: sentence case, no "please", no digit, curly quotes only.
        Assert.Equal("Eating out", BeatWords.DinnerTitle);
        Assert.Equal("Log dinner on your phone with “I ate something else.”", BeatWords.DinnerText);
        Assert.Equal("Dinner", BeatWords.DinnerChannel);
        Assert.All(new[] { BeatWords.DinnerTitle, BeatWords.DinnerText, BeatWords.DinnerChannel }, words =>
        {
            Assert.DoesNotMatch(@"\d", words);
            Assert.DoesNotContain("please", words, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("\"", words, StringComparison.Ordinal);
            Assert.DoesNotContain("!", words, StringComparison.Ordinal);
        });
    }

    [Fact]
    public void NoWordIsAnExclamationOrPraise()
    {
        var all = Enum.GetValues<BeatKind>().Select(BeatWords.Title)
            .Concat(Enum.GetValues<BeatKind>().SelectMany(kind => new[] { ChangeKind.Swapped, ChangeKind.Skipped }.Select(what => BeatWords.Change(new MorningChange(what, kind))!)))
            .Append(BeatWords.EaseOff);

        Assert.All(all, words =>
        {
            Assert.DoesNotContain("!", words, StringComparison.Ordinal);
            Assert.DoesNotContain("'", words, StringComparison.Ordinal);
            Assert.DoesNotMatch(@"(?i)\b(great|well done|nice|good job)\b", words);
        });
    }
}
