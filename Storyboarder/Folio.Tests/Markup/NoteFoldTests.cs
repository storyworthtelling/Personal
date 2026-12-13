using Folio.Domain.Analysis;
using Folio.Domain.Markup;
using Folio.Domain.Readiness;

namespace Folio.Tests.Markup;

/// <summary>
/// The same point printed once (owner's ruling, Phase 2 release 1: "in the report"). A section's note, a
/// reader's note and a line edit often say one thing about one passage, and the report printed each,
/// so the page read as three problems where there was one. Notes that make the same point about the
/// same place fold into the most severe of them; notes that make different points are all kept, since
/// dropping a real finding is worse than repeating one.
/// </summary>
public class NoteFoldTests
{
    [Theory]
    [InlineData("The opening drags: three pages of weather before anything happens.",
        "Three pages of weather drag the opening before anything happens to Ruth.")]
    [InlineData("Ruth's motive for returning is never given.", "We are never given Ruth's motive for returning.")]
    public void TheSamePointInOtherWordsIsTheSamePoint(string one, string other) =>
        Assert.True(NoteFold.SamePoint(one, other));

    [Theory]
    [InlineData("The opening drags: three pages of weather.", "Ruth's brother is called Tom here and Tam in chapter two.")]
    [InlineData("Drags.", "Too quiet.")]
    [InlineData("", "The opening drags.")]
    public void DifferentPointsAreNot(string one, string other) =>
        Assert.False(NoteFold.SamePoint(one, other));

    [Fact]
    public void AQuotedPassageIsNotWhatMakesTwoNotesTheSame() =>
        Assert.False(NoteFold.SamePoint(
            "“The water had taken her brother and the village had let it.” Tense slips to present.",
            "“The water had taken her brother and the village had let it.” Too much told at once."));

    [Fact]
    public void TwoMarksOnOnePassageMakingOnePointFoldIntoTheMoreSevere()
    {
        var marks = new[]
        {
            new Mark(MarkKind.Query, ReadinessTier.Consider, 10, 40, "Pacing", "The opening drags with weather before anything happens.", "Pacing") { FindingKey = "fa" },
            new Mark(MarkKind.Dele, ReadinessTier.Should, 12, 38, "Runs long", "Weather drags the opening before anything happens.", "Show vs tell") { FindingKey = "fb" },
        };

        var kept = Assert.Single(NoteFold.Marks(marks));

        Assert.Equal(ReadinessTier.Should, kept.Severity);
        Assert.Equal("Runs long", kept.Label);
        Assert.Equal("fb", kept.FindingKey);
        Assert.Equal(["fa"], kept.AlsoKeys);
    }

    [Fact]
    public void TwoMarksOnOnePassageMakingTwoPointsAreBothKept()
    {
        var marks = new[]
        {
            new Mark(MarkKind.Query, ReadinessTier.Consider, 10, 40, "Pacing", "The opening drags with weather.", "Pacing"),
            new Mark(MarkKind.Query, ReadinessTier.Consider, 10, 40, "Inconsistency", "Ruth's brother is called Tom here and Tam later.", "Inconsistencies"),
        };

        Assert.Equal(2, NoteFold.Marks(marks).Count);
    }

    [Fact]
    public void TheSamePointOnPassagesFarApartIsTwoMarks()
    {
        var marks = new[]
        {
            new Mark(MarkKind.Query, ReadinessTier.Consider, 10, 40, "Pacing", "The scene drags with weather before anything happens.", "Pacing"),
            new Mark(MarkKind.Query, ReadinessTier.Consider, 400, 440, "Pacing", "The scene drags with weather before anything happens.", "Pacing"),
        };

        Assert.Equal(2, NoteFold.Marks(marks).Count);
    }

    [Fact]
    public void OnTieTheEarlierFoundWordsAreKept()
    {
        var marks = new[]
        {
            new Mark(MarkKind.Query, ReadinessTier.Must, 10, 40, "Plot hole", "Ruth's motive for returning is never given.", "Plot holes") { FindingKey = "fa" },
            new Mark(MarkKind.Query, ReadinessTier.Must, 10, 40, "Agent", "We are never given Ruth's motive for returning.", "Agent") { FindingKey = "fb" },
        };

        var kept = Assert.Single(NoteFold.Marks(marks));
        Assert.Equal("Plot hole", kept.Label);
        Assert.Equal(["fb"], kept.AlsoKeys);
    }

    [Fact]
    public void AChaptersListFoldsTheSamePointOnce()
    {
        var notes = new[]
        {
            new ChapterNote(ReadinessTier.Consider, "Pacing", "The middle sags: nothing changes for Ruth across six pages.", "Pacing") { FindingKey = "fa" },
            new ChapterNote(ReadinessTier.Must, "Structure", "Nothing changes for Ruth across six pages, so the middle sags.", "Structure") { FindingKey = "fb" },
            new ChapterNote(ReadinessTier.Consider, "Dialogue", "Everyone speaks in the same clipped register.", "Dialogue") { FindingKey = "fc" },
        };

        var kept = NoteFold.Notes(notes);

        Assert.Equal(2, kept.Count);
        Assert.Equal("Structure", kept[0].Label);
        Assert.Equal(["fa"], kept[0].AlsoKeys);
        Assert.Equal("Dialogue", kept[1].Label);
    }

    [Fact]
    public void UnplacedNotesFoldTheSamePointOnce()
    {
        var notes = new[]
        {
            new UnplacedNote("Setup and payoff", "", "The grief theme is stated rather than dramatised in every chapter."),
            new UnplacedNote("Agent", "", "In every chapter the grief theme is stated, never dramatised."),
            new UnplacedNote("Dialogue", "", "All three sisters sound identical."),
        };

        var kept = NoteFold.Unplaced(notes);

        Assert.Equal(2, kept.Count);
        Assert.Equal("Setup and payoff", kept[0].Source);
    }

    [Fact]
    public void PlanItemsDrawingOnOneFindingOrSayingOneThingFold()
    {
        var plan = new[]
        {
            new RevisionItem("Should", "Ch. 2", "Give Ruth a reason to come back.", "") { Draws = ["fa"] },
            new RevisionItem("Must", "Ch. 2", "Ruth's return has no motive.", "") { Draws = ["fa", "fb"] },
            new RevisionItem("Consider", "Ch. 5", "The grief theme is stated rather than dramatised in every chapter.", "") { Draws = ["fc"] },
            new RevisionItem("Consider", "Ch. 5", "In every chapter the grief theme is stated, never dramatised.", "") { Draws = ["fd"] },
            new RevisionItem("Consider", "Ch. 9", "Cut the second storm.", "") { Draws = [] },
        };

        var kept = NoteFold.Plan(plan);

        Assert.Equal(3, kept.Count);
        Assert.Equal("Must", kept[0].Priority);
        Assert.Equal(["fa", "fb"], kept[0].Draws);
        Assert.Equal(["fc", "fd"], kept[1].Draws);
        Assert.Equal("Cut the second storm.", kept[2].Issue);
    }

    [Fact]
    public void OnePointAboutChaptersApartIsTwoItems()
    {
        var plan = new[]
        {
            new RevisionItem("Should", "Ch. 2", "The grief theme is stated rather than dramatised.", ""),
            new RevisionItem("Should", "Ch. 9", "The grief theme is stated rather than dramatised.", ""),
        };

        Assert.Equal(2, NoteFold.Plan(plan).Count);
    }

    [Fact]
    public void TheManuscriptIsMarkedOnceForOnePoint()
    {
        const string manuscript =
            "Ruth came back to Saltings in the spring.\nThe rain went on and the rain went on and the rain went on.";
        var analysis = BookAnalysisResult.Empty with
        {
            PacingNotes = [new ReportFinding("Ch. 1", "The rain repeats until the opening drags.") { Excerpt = "The rain went on and the rain went on" }],
            ProseNotes = [new ProseNote("Ch. 1", "Repetition", "The rain went on and the rain went on", "The repeated rain drags the opening.")],
        };

        var marked = MarkSource.Build(manuscript, analysis);

        var mark = Assert.Single(marked.Marks);
        Assert.Single(mark.AlsoKeys);
        Assert.Equal(2, marked.Findings.Count);
    }
}
