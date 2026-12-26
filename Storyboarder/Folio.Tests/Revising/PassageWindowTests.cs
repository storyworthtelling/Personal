using Folio.Domain.Revising;

namespace Folio.Tests.Revising;

// Board 5: only the marked paragraph is open for typing, with a few lines either side for context.
public class PassageWindowTests
{
    private const string Text = "One.\n\nTwo.\nThree, where the mark is.\nFour.\n\nFive.\nSix.";

    [Fact]
    public void TheMarkedParagraphIsTheWholeLineTheMarkIsOn()
    {
        var at = Text.IndexOf("where", StringComparison.Ordinal);

        var window = PassageWindow.Around(Text, at, at + 5);

        Assert.Equal("Three, where the mark is.", window.Passage);
        Assert.Equal("Three, where the mark is.", Text[window.Start..window.End]);
    }

    [Fact]
    public void TwoLinesEitherSideAreContextAndBlankLinesAreSkipped()
    {
        var at = Text.IndexOf("where", StringComparison.Ordinal);

        var window = PassageWindow.Around(Text, at, at + 5);

        Assert.Equal(["One.", "Two."], window.Before);
        Assert.Equal(["Four.", "Five."], window.After);
    }

    [Fact]
    public void AMarkAcrossTwoParagraphsOpensBoth()
    {
        var at = Text.IndexOf("mark", StringComparison.Ordinal);
        var end = Text.IndexOf("Four", StringComparison.Ordinal) + 2;

        Assert.Equal("Three, where the mark is.\nFour.", PassageWindow.Around(Text, at, end).Passage);
    }

    [Fact]
    public void PuttingTheParagraphBackGivesTheWholeText()
    {
        var at = Text.IndexOf("where", StringComparison.Ordinal);
        var window = PassageWindow.Around(Text, at, at + 5);

        Assert.Equal(Text.Replace("Three, where", "Three, here", StringComparison.Ordinal), window.With(Text, "Three, here the mark is."));
    }
}
