using Codex.Domain.Books;
using Xunit;

namespace Codex.Tests.Books;

public sealed class RuleFinderTests
{
    private const int Width = 900;
    private const int Height = 1300;

    private static GreyPhoto Page(Action<Action<int, int>> draw)
    {
        var dots = Enumerable.Repeat((byte)255, Width * Height).ToArray();
        draw((x, y) => dots[y * Width + x] = 0);
        return new GreyPhoto(dots, Width, Height);
    }

    [Fact]
    public void ALineRuledAcrossThePageIsFoundThoughItLeansAndBreaks()
    {
        var page = Page(ink =>
        {
            for (var x = 100; x < 800; x++)
            {
                if (x is > 400 and < 420)
                {
                    continue;
                }
                var y = 700 + (x - 100) * 28 / 700;
                ink(x, y);
                ink(x, y + 1);
            }
        });

        var rule = Assert.Single(RuleFinder.Find(page));

        Assert.InRange(rule.At(100), 695, 705);
        Assert.InRange(rule.At(800), 723, 733);
    }

    [Fact]
    public void PrintAndAShortLineAreNotRules()
    {
        var page = Page(ink =>
        {
            for (var line = 0; line < 20; line++)
            {
                for (var x = 100; x < 800; x++)
                {
                    for (var y = 0; x % 14 < 9 && y < 18; y++)
                    {
                        ink(x, 200 + line * 34 + y);
                    }
                }
            }
            for (var x = 100; x < 400; x++)
            {
                ink(x, 1100);
                ink(x, 1101);
            }
        });

        Assert.Empty(RuleFinder.Find(page));
    }
}
