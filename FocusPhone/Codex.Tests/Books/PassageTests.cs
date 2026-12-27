using Codex.Domain.Books;
using Xunit;

namespace Codex.Tests.Books;

public sealed class PassageTests
{
    private static readonly ReadPage Page = new Typesetter().Line("for the lamps on the brwater").Line("were out and the bell").Line("had been taken in").Line("for the winter").Page();

    private static Box BoxOf(string text) => Page.Lines.SelectMany(line => line.Words).First(word => word.Text == text).Box;

    private static string After(string typed) =>
        string.Join(' ', PageFixes.Apply(Page, Passage.Around(Page, BoxOf("brwater")).Corrected("p", BoxOf("brwater"), typed)).Lines.Select(line => line.Text));

    [Fact]
    public void TheWordIsShownAmongItsOwnLineAndTheOnesEitherSide()
    {
        var passage = Passage.Around(Page, BoxOf("brwater"));

        Assert.Equal("for the lamps on the brwater were out and the bell", passage.Text);
        Assert.Equal((21, 7), passage.SpanOf(BoxOf("brwater")));
        Assert.Equal("brwater", passage.At(24)!.Text);
    }

    [Theory]
    [InlineData("for the lamps on the breakwater were out and the bell", "for the lamps on the breakwater were out and the bell had been taken in for the winter")]
    [InlineData("for the lamps on the break water were out and the bell", "for the lamps on the break water were out and the bell had been taken in for the winter")]
    [InlineData("for the lamps on the old breakwater were both out and the bell", "for the lamps on the old breakwater were both out and the bell had been taken in for the winter")]
    [InlineData("lamps on the breakwater out and the bell", "lamps on the breakwater out and the bell had been taken in for the winter")]
    [InlineData("All for the lamps on the brwater were out and the bell", "All for the lamps on the brwater were out and the bell had been taken in for the winter")]
    public void WhatTheOwnerTypesIsWhatThePageSays(string typed, string page) => Assert.Equal(page, After(typed));

    [Fact]
    public void AWordLeftAloneIsStillSettled()
    {
        var passage = Passage.Around(Page, BoxOf("brwater"));

        Assert.Equal(new PageFix("p", FixKind.Word, BoxOf("brwater"), "brwater"), Assert.Single(passage.Corrected("p", BoxOf("brwater"), passage.Text)));
    }
}
