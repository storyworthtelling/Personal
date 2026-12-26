using Folio.Domain.Outlines;
using Folio.Domain.Series;

namespace Folio.Tests.Outlines;

public class OutlinePromptTests
{
    private static OutlineToRead Outline(string bible = "") =>
        new("The Ember Charter", "1. Wren takes the charter.", 5, 3, bible, []);

    [Fact]
    public void TheOutlineComesFirstAndIsTheSameForEveryPart()
    {
        var first = OutlineParts.All.Select(part => OutlinePrompt.System(Outline("BIBLE"), part)[0]).Distinct().ToList();
        Assert.Contains("1. Wren takes the charter.", Assert.Single(first), StringComparison.Ordinal);
    }

    [Fact]
    public void OnlyContinuityIsGivenTheBible()
    {
        foreach (var part in OutlineParts.All)
            Assert.Equal(part == OutlinePart.Continuity,
                OutlinePrompt.System(Outline("THE BIBLE"), part).Any(block => block.Contains("THE BIBLE", StringComparison.Ordinal)));
    }

    [Fact]
    public void WithNoBibleContinuityReadsTheOutlineAgainstItself() =>
        Assert.Contains("against itself", OutlinePrompt.Question(Outline(), OutlinePart.Continuity), StringComparison.Ordinal);

    [Fact]
    public void OnlyPaceIsAskedForTheTensionOfEachChapter()
    {
        foreach (var part in OutlineParts.All)
            Assert.Equal(part == OutlinePart.Pace, OutlinePrompt.Question(Outline(), part).Contains("\"beats\"", StringComparison.Ordinal));
    }

    [Fact]
    public void ALaterOutlineIsShownWhatTheLastOneWasAskedToLookAt()
    {
        var last = new OutlineRead(OutlinePart.Pace, OutlineStanding.Work, "It sags.", "Long.")
        {
            LookAt = [new OutlineLook("Raise the stakes", "Ch. 12")],
        };
        var question = OutlinePrompt.Question(Outline() with { Previous = [last] }, OutlinePart.Pace);
        Assert.Contains("1. Raise the stakes (Ch. 12)", question, StringComparison.Ordinal);
        Assert.DoesNotContain("Raise the stakes", OutlinePrompt.Question(Outline() with { Previous = [last] }, OutlinePart.Arcs), StringComparison.Ordinal);
    }
}
