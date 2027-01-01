using Codex.Domain.Books;
using Xunit;

namespace Codex.Tests.Books;

public sealed class PageReadingTests
{
    private const double Size = 40;
    private const double Foot = 80;

    private static ReadSymbol Letter(string text, double left, double top, double right, double bottom) => new(text, new Box(left, top, right, bottom), 1);

    private static GreyPhoto Paper(params Box[] ink)
    {
        var dots = Enumerable.Repeat((byte)230, 400 * 120).ToArray();
        foreach (var box in ink)
        {
            for (var y = (int)box.Top; y < box.Bottom; y++)
            {
                for (var x = (int)box.Left; x < box.Right; x++)
                {
                    dots[y * 400 + x] = 30;
                }
            }
        }
        return new GreyPhoto(dots, 400, 120);
    }

    // "ld. Th" with whatever stands between the full stop and the T.
    private static ReadLine Around(string? read, params Box[] ink)
    {
        List<ReadSymbol> first = [Letter("l", 100, 40, 115, Foot), Letter("d", 120, 40, 145, Foot), Letter(".", 148, 74, 153, Foot)];
        if (read is not null)
        {
            first.Add(Letter(read, 158, 42, 172, 62));
        }
        var second = new[] { Letter("T", 220, 40, 250, Foot), Letter("h", 255, 40, 280, Foot) };
        var letters = first.Take(3).Concat(second).Select(symbol => symbol.Box);
        return LineReader.From([first, second], Paper([.. letters, .. ink]))!;
    }

    [Theory]
    [InlineData(null)]
    [InlineData("’")]
    [InlineData("*")]
    [InlineData("”")]
    public void ARaisedMarkIsSeenInTheInkWhateverTheReaderMadeOfIt(string? read)
    {
        var line = Around(read, new Box(158, 42, 170, 63));

        Assert.Equal("ld.", line.Words[0].Text);
        Assert.Equal($"{LineReader.Unread}", line.Words[0].Trail);
    }

    [Fact]
    public void ARaisedFigureThatWasReadIsKept()
    {
        Assert.Equal("7", Around("7", new Box(158, 42, 170, 63)).Words[0].Trail);
    }

    [Fact]
    public void AMarkWhoseThinStrokesAreLostIsStillOneMark()
    {
        Assert.Equal($"{LineReader.Unread}", Around(null, new Box(158, 42, 170, 50), new Box(159, 53, 171, 63)).Words[0].Trail);
    }

    [Fact]
    public void AFigureInALongStringOfReferencesIsNoMark()
    {
        // Old figures: 1 and 2 are as low as an x, and 3 and 9 hang under the line.
        var words = new List<IReadOnlyList<ReadSymbol>> { new[] { Letter("L", 0, 40, 25, Foot), Letter("o", 28, 53, 45, Foot), Letter("g", 48, 53, 65, 90) } };
        var left = 80.0;
        foreach (var word in "8:1, 3; 9:1, 13, 21; 22:3, 19; 26:10; 31:1, 13, 21; 32:3, 9; 33:1, 12, 23".Split(' '))
        {
            words.Add(word.Select(letter =>
            {
                left += 15;
                return letter is '3' or '9' ? Letter($"{letter}", left, 53, left + 12, 92) : Letter($"{letter}", left, letter is '6' or '8' ? 40 : 53, left + 12, letter is ',' or ';' ? 88 : Foot);
            }).ToList());
            left += 15;
        }

        var line = LineReader.From(words)!;

        Assert.Equal("Log 8:1, 3; 9:1, 13, 21; 22:3, 19; 26:10; 31:1, 13, 21; 32:3, 9; 33:1, 12, 23", line.Text);
        Assert.All(line.Words, word => Assert.Equal("", word.Lead + word.Trail));
    }

    [Fact]
    public void AQuotationMarkStaysOneAndPlainPaperHoldsNothing()
    {
        var quoted = Around("”", new Box(158, 38, 163, 50), new Box(166, 38, 171, 50));

        Assert.Equal(("ld.”", ""), (quoted.Words[0].Text, quoted.Words[0].Trail));
        Assert.Equal(("ld.", ""), (Around("*").Words[0].Text, Around("*").Words[0].Trail));
    }

    [Fact]
    public void ElevenIsOneMarkNotTwo()
    {
        var line = Around("”", new Box(158, 42, 163, 65), new Box(167, 42, 172, 65));

        Assert.Equal($"{LineReader.Unread}", line.Words[0].Trail);
        Assert.Equal("", line.Words[1].Lead);
    }

    [Fact]
    public void AMarkAgainstTheNextWordBelongsToIt()
    {
        var line = Around(null, new Box(202, 42, 214, 63));

        Assert.Equal("", line.Words[0].Trail);
        Assert.Equal($"{LineReader.Unread}", line.Words[1].Lead);
    }

    [Fact]
    public void PageNumbersNeedANeighborToAgree()
    {
        // The numbers each page could be showing: 71 is a stray figure, and one page shows none.
        var count = PageNumbers.Of([[12], [13], [71], [15], [], [17], [19], [19], [20]]);

        Assert.Equal([12, 13, 14, 15, 16, 17, 19, 19, 20], count.Numbers);
        Assert.Equal([18], count.Missing);
        Assert.Equal([7], count.Repeated);
    }

    [Fact]
    public void AWordThatHangsOverTheLinesStartIsReadAndNotTrippedOn()
    {
        // A line read across a bend: it stands on the line going by the letters after it, and above it going by those before.
        ReadSymbol At(char letter, double left, double foot) => new($"{letter}", new Box(left, foot - 20, left + 10, foot));
        var words = Enumerable.Range(0, 12).Select(word => (IReadOnlyList<ReadSymbol>)Enumerable.Range(0, 3)
            .Select(i => At('h', 40 + word * 45 + i * 12, 200 - word * 9)).ToList()).ToList();

        for (var from = 0; from < words.Count - 1; from++)
        {
            Assert.NotNull(LineReader.From(words.Skip(from), Paper()));
        }
    }

    [Fact]
    public void APoemsTwoRaggedColumnsAreReadOneAfterTheOther()
    {
        // Every row came off the page as one line, the left column's end close by the right one's start.
        static ReadLine Row(int at) => new([
            new ReadWord($"left{at}", new Box(100, 180 + at * 36, at % 3 == 0 ? 420 : 300, 200 + at * 36)),
            new ReadWord($"right{at}", new Box(470, 180 + at * 36, at % 2 == 0 ? 760 : 620, 200 + at * 36))], 20, 200 + at * 36);

        Assert.NotNull(PageLayout.Gutter(Enumerable.Range(0, 14).Select(Row).ToList(), 1000));
    }
}
