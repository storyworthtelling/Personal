using Folio.Domain.Analysis;
using Folio.Domain.Imaging;
using Folio.Domain.Model;
using Folio.Infrastructure.Imaging;
using Folio.Tests.Support;
using UglyToad.PdfPig;

namespace Folio.Tests.Report;

/// <summary>
/// Each part of the report says a thing once (owner's rulings, Phase 2 release 1). The verdict no longer
/// lists strengths and problems, which the readers and the plan already give; what was fixed is listed by
/// the plan alone, the frame keeping only the counts; and the draft's length is judged in the Length
/// section, the frame giving only the genre and the word count.
/// </summary>
public class ReportSectionsTests
{
    private static readonly ReportCover Cover =
        new("The Salt Line", 2, 94_200, new DateTimeOffset(2026, 9, 12, 0, 0, 0, TimeSpan.Zero), null, null);

    [Fact]
    public void TheVerdictSaysWhereTheBookStandsAndWhatItMostNeedsAndNothingElse()
    {
        var verdict = new Verdict(
            ["The last five chapters accelerate."], ["The middle repeats itself."], "One compression pass through the middle.")
        {
            Standing = "The book is close.",
            Reading = "Every reader finished it.",
        };

        var text = TextOf(SampleAnalysis.Of() with { Verdict = verdict }, DraftReview.FirstDraft);

        Assert.Contains("The book is close.", text, StringComparison.Ordinal);
        Assert.Contains("Every reader finished it.", text, StringComparison.Ordinal);
        Assert.Contains("One compression pass through the middle.", text, StringComparison.Ordinal);
        Assert.DoesNotContain("Biggest strengths", text, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("Biggest problems", text, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("The last five chapters accelerate.", text, StringComparison.Ordinal);
    }

    [Fact]
    public void WhatWasFixedIsListedOnceByThePlan()
    {
        var analysis = SampleAnalysis.Of() with
        {
            FixedSincePrevious = [new RevisionItem("Must", "Ch. 9", "The ending is rushed", "Give the last scene room.")],
        };
        var review = new DraftReview(2, [], [new ReportFindingView(FindingCategory.PlotHole, "Ch. 3", "The key appears from nowhere.", FindingStatus.Carried)]);

        var text = TextOf(analysis, review);

        Assert.Contains("1 resolved", text, StringComparison.Ordinal);
        Assert.DoesNotContain("The key appears from nowhere.", text, StringComparison.Ordinal);
        Assert.Contains("Fixed since the last draft", text, StringComparison.Ordinal);
        Assert.Contains("The ending is rushed", text, StringComparison.Ordinal);
    }

    [Fact]
    public void TheFrameGivesTheGenreAndLengthAndLeavesTheJudgingToTheLengthSection()
    {
        var analysis = SampleAnalysis.Of() with
        {
            Genre = "Literary fiction",
            WordCountRange = "80,000–100,000",
            WordCount = 94_200,
            Expansion = ExpansionReport.Empty with { Length = new LengthAssessment(94_200, 80_000, 100_000, "Runs a little long for the genre.") },
        };

        var text = TextOf(analysis, DraftReview.FirstDraft);

        Assert.Contains("Literary fiction", text, StringComparison.Ordinal);
        Assert.Contains("94,200 words", text, StringComparison.Ordinal);
        Assert.DoesNotContain("genre norm", text, StringComparison.Ordinal);
        Assert.DoesNotContain("Runs a little long for the genre.", text, StringComparison.Ordinal);
    }

    private static string TextOf(BookAnalysisResult analysis, DraftReview review)
    {
        var pdf = new AnalysisDocumentRenderer().Render(analysis, Cover, [], review);
        using var document = PdfDocument.Open(new MemoryStream(pdf));
        return string.Join(" ", document.GetPages().Select(page => string.Join(" ", page.GetWords().Select(word => word.Text))));
    }
}
