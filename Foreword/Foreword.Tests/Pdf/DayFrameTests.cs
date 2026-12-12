using Storyworthtelling.Paper.Binder;
using Foreword.Domain.Calendar;
using Foreword.Domain.Models;
using Foreword.Infrastructure.Pdf;
using UglyToad.PdfPig;
using Foreword.Tests.Calendar;
using Xunit;

namespace Foreword.Tests.Pdf;

/// <summary>
/// The Day wears a slimmer frame than the suite's other documents, so the calendar has the room (owner's ask, Phase 2):
/// the header sits nearer the top edge and the folio nearer the foot, and the space between goes to the grid.
/// </summary>
public class DayFrameTests
{
    private static readonly DateOnly Day = new(2026, 9, 13);

    [Fact]
    public void TheDaysFrameGivesTheCalendarAtLeastFortyPointsMore()
    {
        using var standard = new SkiaPageLayout(landscape: true);
        using var day = new SkiaPageLayout(landscape: true, DayPageFurniture.Frame);

        Assert.True((day.BottomY - day.Y) - (standard.BottomY - standard.Y) >= 40,
            $"the Day gains {(day.BottomY - day.Y) - (standard.BottomY - standard.Y):0.#} points");
    }

    [Fact]
    public void TheDaysTitleSitsHigherThanTheSharedFramesMargin()
    {
        var agenda = new DayAgenda { Date = Day, Events = [] };
        var pdf = new DayPdfComposer().Compose(new DayDocument { Columns = Household.Layout.Printed, Date = Day, Agenda = agenda });

        using var document = PdfDocument.Open(new MemoryStream(pdf));
        var page = document.GetPage(1);
        var title = page.GetWords().First(word => word.Text.StartsWith("Sunday", StringComparison.Ordinal));
        var fromTop = (page.Height - title.BoundingBox.Top) / ForewordSheet.Landscape.Scale;

        Assert.True(fromTop < SheetFrame.Margin - 15, $"the title is {fromTop:0.#} design points from the top");
    }

    [Fact]
    public void TheOtherDocumentsKeepTheSharedFrame()
    {
        using var standard = new SkiaPageLayout();

        Assert.Equal(SheetFrame.Margin, standard.Y);
        Assert.Equal(standard.PageHeight - SheetFrame.Margin, standard.BottomY);
    }
}
