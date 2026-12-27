using Codex.Domain.Books;
using Xunit;

namespace Codex.Tests.Books;

public class PrintTests
{
    [Fact]
    public void ASoftPageIsLessCrispThanASharpOneWhateverTheLight()
    {
        var page = Lines(28);
        var sharp = Print.Crisp(Strokes(0, 210, 40), page);
        var dim = Print.Crisp(Strokes(0, 130, 40), page);
        var soft = Print.Crisp(Strokes(6, 210, 40), page);

        Assert.InRange(dim, sharp * 0.85, sharp * 1.15);
        Assert.True(soft < sharp * 0.6, $"{soft} against {sharp}");
    }

    [Fact]
    public void TinyLettersAskThePhoneToComeCloserAndABarePageDoesNot()
    {
        Assert.True(Print.TooSmall(Lines(12)));
        Assert.False(Print.TooSmall(Lines(28)));
        Assert.False(Print.TooSmall(new ReadPage(600, 400, [])));
        Assert.Equal(0, Print.Crisp(Strokes(0, 210, 40), new ReadPage(600, 400, [])));
    }

    private static ReadPage Lines(double size) => new(600, 400, [.. Enumerable.Range(0, 8).Select(row =>
        new ReadLine([.. Enumerable.Range(0, 5).Select(word => new ReadWord("mole", new Box(20 + word * 110, 20 + row * 45, 120 + word * 110, 50 + row * 45)))], size, 50 + row * 45))]);

    private static GreyPhoto Strokes(int blur, int paper, int ink)
    {
        double At(int x) => x % 12 < 4 ? ink : paper;
        return new([.. Enumerable.Range(0, 600 * 400).Select(at => (byte)Enumerable.Range(-blur, blur * 2 + 1).Average(off => At(at % 600 + off + 24)))], 600, 400);
    }
}
