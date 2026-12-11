using Foreword.Domain.Models;
using Foreword.Infrastructure.Pdf;
using Foreword.Tests.Calendar;
using UglyToad.PdfPig;
using Xunit;

namespace Foreword.Tests.Pdf;

public class AddedByPostPageTests
{
    private static readonly DateOnly Today = new(2026, 12, 14);

    private static string WeekPage(params PrintedPostLine[] added)
    {
        var pdf = new DayPdfComposer().Compose(new DayDocument
        {
            Date = Today,
            Agenda = new DayAgenda { Date = Today, Events = [] },
            Columns = Household.Layout.Printed,
            AddedByPost = added,
        });
        using var read = PdfDocument.Open(pdf);
        return read.GetPage(3).Text;
    }

    [Fact]
    public void TheWeekAheadListsWhatPostAdded()
    {
        var text = WeekPage(new("Added: Piano recital, Wed Dec 16, 6:00 pm", 1), new("Changed: Practice, was Sat Dec 12, 4:00 pm, now Sun Dec 13, 9:30 am", 2));

        Assert.Contains("Added by Post", text);
        Assert.Contains("Piano recital", text);
        Assert.Contains("Practice", text);
    }

    [Fact]
    public void ALineYouCanUndoCarriesItsBoxNumberAndTheStripSaysHow()
    {
        var text = WeekPage(new("Added: Piano recital, Wed Dec 16, 6:00 pm", 1), new("Balance updated: Car loan, was $2.00, now $1.00"));

        Assert.Contains("Mark a box to undo", text);
        Assert.Contains("1", text);
        Assert.Contains("Balance updated: Car loan", text);
    }

    [Fact]
    public void WithOnlyLinesThatCannotBeUndoneThereIsNoHowToUndo()
    {
        Assert.DoesNotContain("Mark a box to undo", WeekPage(new PrintedPostLine("Balance updated: Car loan, was $2.00, now $1.00")));
    }

    [Fact]
    public void WithNothingAddedThereIsNoSection()
    {
        Assert.DoesNotContain("Added by Post", WeekPage());
    }

    [Fact]
    public void AFullListStillFitsOnTheSheetAndAddsNoPage()
    {
        var lines = Enumerable.Range(1, 10).Select(index => new PrintedPostLine($"Added: Event number {index} with a fairly long title, Wed Dec 16, 6:00 pm", index)).ToArray();
        var pdf = new DayPdfComposer().Compose(new DayDocument
        {
            Date = Today,
            Agenda = new DayAgenda { Date = Today, Events = [] },
            Columns = Household.Layout.Printed,
            AddedByPost = lines,
        });

        using var read = PdfDocument.Open(pdf);

        Assert.Equal(4, read.NumberOfPages);
        Assert.Contains("Event number 10", read.GetPage(3).Text);
    }
}
