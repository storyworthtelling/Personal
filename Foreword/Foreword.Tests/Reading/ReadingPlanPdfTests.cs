using Foreword.Domain.Reading;
using Foreword.Infrastructure.Reading;
using UglyToad.PdfPig.Content;
using UglyToad.PdfPig.Core;
using UglyToad.PdfPig.Fonts.Standard14Fonts;
using UglyToad.PdfPig.Writer;
using Xunit;

namespace Foreword.Tests.Reading;

/// <summary>A plan published as a PDF, a page a week, read into the rows a plan's sheet gives. The plan is invented.</summary>
public class ReadingPlanPdfTests
{
    private static MemoryStream Pdf(params (double X, double Y, string Text, bool Bold)[][] pages)
    {
        var builder = new PdfDocumentBuilder();
        var regular = builder.AddStandard14Font(Standard14Font.Helvetica);
        var bold = builder.AddStandard14Font(Standard14Font.HelveticaBold);
        foreach (var words in pages)
        {
            var page = builder.AddPage(PageSize.Letter);
            foreach (var (x, y, text, heavy) in words)
            {
                page.AddText(text, 10, new PdfPoint(x, y), heavy ? bold : regular);
            }
        }

        return new MemoryStream(builder.Build());
    }

    private static (double, double, string, bool)[] Week() =>
    [
        (35, 740, "WINTER", true),
        (35, 700, "January 31 - February 6", false),
        (35, 660, "SUNDAY PREACHING SCRIPTURES", true),
        (35, 645, "Genesis 11; Acts 2 | Many Voices", false),
        (35, 630, "PRIMARY READING: Read the highlighted passage(s) each day.", true),
        (35, 600, "SUN 31", true), (115, 600, "Psalm 3", false), (335, 600, "Genesis 1:26-2:3; Exodus 25:8", true),
        (35, 588, "Founders", false),
        (115, 580, "Luke 15:1-2,11-32", false), (335, 580, "Acts 2:1-21", true),
        (35, 576, "Day", false),
        (35, 540, "MON 1", true), (115, 540, "Psalm 4", false), (335, 540, "Isaiah 4", false),
        (115, 520, "Luke 1:39-45", true), (335, 520, "1 Peter 1:1-9", false),
        (35, 480, "REFLECTION & PRAYER", true),
        (35, 100, "WELLSPRING / SAMPLE CHURCH", true), (560, 100, "6", false),
    ];

    private static PlanDay? On(int month, int day) =>
        ReadingPlanSheet.DayOn(ReadingPlanPdf.ToCsv(Pdf([(35, 700, "Welcome to the plan", false)], Week())), "WELLSPRING-2027.pdf", new DateOnly(2027, month, day));

    [Fact]
    public void ADaysPassagesAreReadInOrderWithTheBoldOnesPrimary()
    {
        var day = On(1, 31)!;

        Assert.Equal("Psalm 3 · Genesis 1:26–2:3 · Exodus 25:8 · Luke 15:1–2, 11–32 · Acts 2:1–21", day.Line);
        Assert.Equal("Wellspring: Genesis 1:26–2:3 · Exodus 25:8 · Acts 2:1–21", day.PrimaryLine);
        Assert.Equal("Founders Day · Many Voices · Winter", day.Note);
    }

    [Fact]
    public void AWeekRunsIntoTheNextMonth()
    {
        var day = On(2, 1)!;

        Assert.Equal("Psalm 4 · Isaiah 4 · Luke 1:39–45 · 1 Peter 1:1–9", day.Line);
        Assert.Equal("Wellspring: Luke 1:39–45", day.PrimaryLine);
        Assert.Equal("Winter", day.Note);
    }

    [Fact]
    public void APdfWithNoPlanInItHasNoDays() =>
        Assert.False(ReadingPlanSheet.HasDays(ReadingPlanPdf.ToCsv(Pdf([(35, 700, "January 3 - 9", false), (35, 600, "Swimming lessons, Psalm 3", false)]))));
}
