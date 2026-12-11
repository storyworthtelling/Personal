using Foreword.Domain.Models;
using Foreword.Domain.Tasks;
using Foreword.Infrastructure.Pdf;
using Foreword.Tests.Calendar;
using UglyToad.PdfPig;
using Xunit;

namespace Foreword.Tests.Pdf;

public class SharedChoresPageTests
{
    private static readonly DateOnly Today = new(2026, 12, 14);

    private static PrintedTask Line(string title, string note) =>
        new(new ForewordTask { Id = title, Title = title, Kind = TaskKind.Once }, note);

    private static string ChecklistText(DayDocument document)
    {
        var pdf = new DayPdfComposer().Compose(document);
        using var read = PdfDocument.Open(pdf);
        return read.GetPage(4).Text;
    }

    private static DayDocument Day(IReadOnlyList<PrintedTask> mine, IReadOnlyList<PrintedTask> shared) => new()
    {
        Date = Today,
        Agenda = new DayAgenda { Date = Today, Events = [] },
        Columns = Household.Layout.Printed,
        Tasks = mine,
        SharedTasks = shared,
    };

    [Fact]
    public void SharedChoresAreTheirOwnSectionBesideTheOwnersTasks()
    {
        var text = ChecklistText(Day([Line("Renew passport", "")], [Line("Wipe counters", "10 min"), Line("Take out bins", "5 min")]));

        Assert.Contains("Renew passport", text);
        Assert.Contains("Shared", text);
        Assert.Contains("Wipe counters", text);
        Assert.Contains("Take out bins", text);
        Assert.Contains("10 min", text);
    }

    [Fact]
    public void WithNoSharedChoresThereIsNoSharedSection()
    {
        var text = ChecklistText(Day([Line("Renew passport", "")], []));

        Assert.DoesNotContain("Shared", text);
    }

    [Fact]
    public void AGoodManySharedChoresStillFitTheSheet()
    {
        var many = Enumerable.Range(1, 9).Select(i => Line($"Shared chore {i}", "10 min")).ToList();

        var text = ChecklistText(Day([], many));

        Assert.Contains("Shared chore 1", text);
        Assert.Contains("Shared chore 9", text);
    }
}
