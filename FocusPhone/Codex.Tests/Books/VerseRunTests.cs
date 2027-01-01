using Codex.Domain.Books;
using Xunit;

namespace Codex.Tests.Books;

public sealed class VerseMarksTests
{
    [Fact]
    public void AFiveReadAsALetterBelongsToTheNumberBeforeIt()
    {
        ReadWord Word(string text, double left) => new(text, new Box(left, 0, left + text.Length * 10, 20));
        var mark = Assert.Single(VerseMarks.Of(new ReadLine([Word("1S", 0), Word("Because", 35), Word("he", 130), Word("rang", 175)], 20, 20), 0));

        Assert.Equal(("15", ""), (mark.Figures, mark.Rest));
    }

    private static ReadLine Line(string text) => new(text.Split(' ').Select((word, i) => new ReadWord(word, new Box(i * 100, 0, i * 100 + 95, 20))).ToList(), 20, 20);

    [Theory]
    [InlineData("22And", "22", "And")]
    [InlineData("2lAnd", "21", "And")]
    [InlineData("SAnd", "5", "And")]
    [InlineData("l0aAs", "10", "As")]
    [InlineData("19¢As", "19", "As")]
    [InlineData("12“Now", "12", "“Now")]
    public void ANumberIsFoundHoweverItWasRead(string read, string figures, string rest)
    {
        var mark = Assert.Single(VerseMarks.Of(Line($"it. {read} the bell"), 0));

        Assert.Equal((figures, rest), (mark.Figures, mark.Rest));
    }

    [Theory]
    [InlineData("It is I who rang")]
    [InlineData("So he went on")]
    [InlineData("see 3:16 for it")]
    [InlineData("In the third year")]
    public void OrdinaryWordsAreNoNumbers(string line)
    {
        Assert.Empty(VerseMarks.Of(Line(line), 0));
    }
}

public sealed class VerseRunTests
{
    private const int Kings = 10;
    private const int Matthew = 39;

    private static List<string> Found(int book, BibleHead head, params string[] figures)
    {
        var marks = figures.Select((said, i) => said.StartsWith('#') ? new VerseMark(i, -1, said[1..], "", 3) : new VerseMark(i, 0, said, "And", 1.5)).ToList();
        return VerseRun.Of(book, marks, marks.Select(_ => (BibleHead?)head).ToList()).Select(found => $"{figures[found.Mark]}={found.Chapter}:{found.Verse}").ToList();
    }

    [Fact]
    public void TheRunGoesOnIntoTheNextChapter()
    {
        Assert.Equal(["22=17:22", "23=17:23", "24=17:24", "#18=18:1", "2=18:2", "3=18:3"], Found(Kings, new BibleHead(Kings, 17, 22), "22", "23", "24", "#18", "2", "3"));
    }

    [Fact]
    public void AFigureLostOrMisreadIsKnownByItsPlace()
    {
        Assert.Equal(["12=18:12", "13=18:13", "4=18:14", "15=18:15", "76=18:16", "17=18:17"], Found(Kings, new BibleHead(Kings, 18, 12), "12", "13", "4", "15", "76", "17"));
    }

    [Fact]
    public void ANumberThatCountsSomethingIsLeftOut()
    {
        Assert.Equal(["18=18:18", "19=18:19", "20=18:20", "21=18:21"], Found(Kings, new BibleHead(Kings, 18, 18), "18", "19", "450", "20", "21"));
    }

    [Fact]
    public void PagesNotTakenAreStrodeOver()
    {
        var marks = new[] { "4", "5", "6", "30", "31", "32" }.Select((said, i) => new VerseMark(i, 0, said, "And", 1.5)).ToList();
        var heads = marks.Select((_, i) => (BibleHead?)new BibleHead(Kings, i < 3 ? 2 : 20, i < 3 ? 4 : 30)).ToList();

        Assert.Equal([(2, 4), (2, 5), (2, 6), (20, 30), (20, 31), (20, 32)], VerseRun.Of(Kings, marks, heads).Select(found => (found.Chapter, found.Verse)));
    }

    [Fact]
    public void VersesLostInTheMiddleOfAPageTakeNoneOfTheOthersWithThem()
    {
        // 14 to 17 are lost, but 13 was read as plainly as the rest.
        var marks = new[] { "7", "8", "9", "10", "11", "12", "13", "18", "19", "20", "21", "22" }.Select((said, i) => new VerseMark(i, 0, said, "", said == "13" ? 0.9 : 1.5, said == "13" ? 0.3 : 0)).ToList();
        var heads = marks.Select((_, i) => (BibleHead?)new BibleHead(Kings, 18, i < 5 ? 7 : 12)).ToList();

        Assert.Equal("18:7 18:8 18:9 18:10 18:11 18:12 18:13 18:18 18:19 18:20 18:21 18:22", string.Join(' ', VerseRun.Of(Kings, marks, heads).Select(found => $"{found.Chapter}:{found.Verse}")));
    }

    [Fact]
    public void AVerseTheNewerTranslationsLeaveOutIsNotMissed()
    {
        var verses = VerseRun.Verses(Matthew);

        Assert.True(verses.Single(verse => verse is (17, 21, _)).MayBeMissing);
        Assert.False(verses.Single(verse => verse is (17, 20, _)).MayBeMissing);
    }
}
