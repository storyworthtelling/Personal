using Foreword.Domain.ComingUp;
using Foreword.Domain.Document;
using Foreword.Domain.Models;
using Foreword.Infrastructure.Pdf;
using Foreword.Tests.Calendar;
using UglyToad.PdfPig;
using Xunit;

namespace Foreword.Tests.Pdf;

public class ComingUpPageTests
{
    private static readonly DateOnly Today = new(2025, 12, 27);

    private static string FirstPage(IReadOnlyList<ComingUpLine> coming)
    {
        using var read = PdfDocument.Open(new DayPdfComposer().Compose(new DayDocument
        {
            Date = Today,
            Agenda = new DayAgenda { Date = Today, Events = [] },
            Columns = Household.Layout.Printed,
            ComingUp = coming,
        }));
        return read.GetPage(1).Text;
    }

    [Fact]
    public void TheFootSaysWhatIsComingBesideTheRuledLines()
    {
        var text = FirstPage([new("a", "Sat 3", "Riley turns 9"), new("b", "Tue 30", "Winter concert, 6:30 pm · Riley · just added"), new("", "", "And 2 more")]);

        Assert.Contains("Coming up", text);
        Assert.Contains("Sat 3", text);
        Assert.Contains("Riley turns 9", text);
        Assert.Contains("just added", text);
        Assert.Contains("And 2 more", text);
        Assert.Contains("Future events: write below", text);
    }

    [Fact]
    public void ADayWithNothingComingSaysNothing() => Assert.DoesNotContain("Coming up", FirstPage([]));
}
