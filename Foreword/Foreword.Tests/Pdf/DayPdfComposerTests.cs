using Foreword.Domain.Calendar;
using Foreword.Domain.Models;
using Foreword.Domain.Tasks;
using Foreword.Domain.Weather;
using Foreword.Infrastructure.Pdf;
using PdfSharp.Pdf.IO;
using Foreword.Tests.Calendar;
using Xunit;

namespace Foreword.Tests.Pdf;

public class DayPdfComposerTests
{
    private readonly DayPdfComposer composer = new();
    private static readonly DateOnly Today = new(2026, 6, 1);

    private static int PageCount(byte[] pdf)
    {
        using var stream = new MemoryStream(pdf);
        return PdfReader.Open(stream, PdfDocumentOpenMode.InformationOnly).PageCount;
    }

    /// <summary>
    /// The Day is a landscape document, and the bytes say so: every page's media box is wider than
    /// it is tall. The sheets were drawn landscape all along; this pins that the uploaded file is too,
    /// since the tablet shows whatever orientation the file itself declares.
    /// </summary>
    [Fact]
    public void EveryPageOfTheDayIsWiderThanItIsTall()
    {
        var pdf = composer.Compose(new DayDocument
        {
            Date = Today,
            Agenda = new DayAgenda { Date = Today, Events = [] },
            Columns = Household.Layout.Printed,
        });

        using var stream = new MemoryStream(pdf);
        using var document = PdfReader.Open(stream, PdfDocumentOpenMode.InformationOnly);
        Assert.Equal(4, document.PageCount);
        for (var i = 0; i < document.PageCount; i++)
        {
            var page = document.Pages[i];
            Assert.True(page.Width.Point > page.Height.Point,
                $"Page {i + 1} is {page.Width.Point} by {page.Height.Point} points: portrait.");
            // The tablet's own page on its side, not Letter for the tablet to shrink and letterbox.
            Assert.Equal(594d, Math.Round(page.Width.Point));
            Assert.Equal(445d, Math.Round(page.Height.Point));
        }
    }

    private static CalendarEvent TimedEvent(PersonColumn column, int startHour, int endHour,
        string title, string? location = null) =>
        new()
        {
            Title = title,
            Location = location,
            Columns = [column],
            Start = Today.ToDateTime(new TimeOnly(startHour, 0)),
            End = Today.ToDateTime(new TimeOnly(endHour, 0))
        };

    /// <summary>
    /// An event strip is tall enough for its own title.
    ///
    /// <para>The literal it replaced was 11 points, fitted to an 8-point face. The registered ladder
    /// puts the event face at 9.75, whose line is taller than that — so the old constant would have
    /// clipped every title on the busiest page in the app, and clipped it silently: the page still
    /// renders, still paginates, and still passes a test that counts pages.</para>
    /// </summary>
    [Fact]
    public void AnEventStripIsTallerThanTheTextInIt()
    {
        var font = SkiaPageLayout.Sans(Storyworthtelling.Paper.PaperTypeScale.Label);

        var line = SkiaPageLayout.LineHeight(font);
        var strip = DayPdfComposer.StripHeight(font);

        Assert.True(strip > line, $"A {strip}pt strip can’t hold a {line}pt line.");
        Assert.True(strip > 11, $"The old fixed height was 11pt and the text now needs {line}pt.");
    }

    /// <summary>
    /// An unreachable drive is FLAGGED, not merely drawn. This asserts the page renders at all with
    /// travel on it — the band is geometry, so the honest end of this test is the eye, and it is in
    /// the on-device document. What it does catch is a band that throws or paginates the page away.
    /// </summary>
    [Fact]
    public void ADriveDrawsWithoutDisturbingThePage()
    {
        var soccer = TimedEvent(Household.Sam, 16, 17, "Soccer practice", "Veterans Park");

        var agenda = new DayAgenda
        {
            Date = Today,
            Events = [TimedEvent(Household.Sam, 15, 16, "Vet"), soccer],
            Travel = TravelTable.Of("Home", [("Home", "Veterans Park", 25)]),
        };

        var pdf = composer.Compose(new DayDocument { Columns = Household.Layout.Printed, Date = agenda.Date, Agenda = agenda });

        Assert.Equal(4, PageCount(pdf));
        using var document = UglyToad.PdfPig.PdfDocument.Open(new MemoryStream(pdf));
        Assert.Contains("Soccer practice", document.GetPage(1).Text, StringComparison.Ordinal);
    }

    /// <summary>
    /// B2's other half, on the page: a fourth event in the same hour is written under the grid
    /// rather than squeezed into a box a few characters wide. The owner asked for all of them.
    /// </summary>
    [Fact]
    public void AnEventPastTheLegibleWidthIsWrittenUnderTheGrid()
    {
        var agenda = new DayAgenda
        {
            Date = Today,
            Events =
            [
                TimedEvent(Household.Alex, 9, 10, "First"),
                TimedEvent(Household.Alex, 9, 10, "Second"),
                TimedEvent(Household.Alex, 9, 10, "Third"),
            ],
        };

        var pdf = composer.Compose(new DayDocument { Columns = Household.Layout.Printed, Date = agenda.Date, Agenda = agenda });

        using var document = UglyToad.PdfPig.PdfDocument.Open(new MemoryStream(pdf));
        var page = document.GetPage(1).Text;

        Assert.Contains("Also today", page, StringComparison.Ordinal);
        Assert.Contains("Third", page, StringComparison.Ordinal);
    }

    /// <summary>Nothing overflows on an ordinary day, so the page says nothing about it.</summary>
    [Fact]
    public void AnOrdinaryDayHasNoAlsoTodayList()
    {
        var agenda = new DayAgenda
        {
            Date = Today,
            Events = [TimedEvent(Household.Alex, 9, 10, "Standup")],
        };

        var pdf = composer.Compose(new DayDocument { Columns = Household.Layout.Printed, Date = agenda.Date, Agenda = agenda });

        using var document = UglyToad.PdfPig.PdfDocument.Open(new MemoryStream(pdf));
        Assert.DoesNotContain("Also today", document.GetPage(1).Text, StringComparison.Ordinal);
    }

    /// <summary>
    /// D34, at the point it actually matters: a held calendar is NAMED on the page. Holding it
    /// silently would just be the old bug with the events missing instead of misfiled.
    /// </summary>
    [Fact]
    public void AHeldCalendarIsNamedOnThePage()
    {
        var agenda = new DayAgenda
        {
            Date = Today,
            Events = [],
            HeldCalendars = ["scouts@group"],
        };

        var pdf = composer.Compose(new DayDocument { Columns = Household.Layout.Printed, Date = agenda.Date, Agenda = agenda });

        using var document = UglyToad.PdfPig.PdfDocument.Open(new MemoryStream(pdf));
        Assert.Contains("scouts@group", document.GetPage(1).Text, StringComparison.Ordinal);
    }

    /// <summary>What the pen did yesterday is said on today's first page, where the owner looks for it.</summary>
    [Fact]
    public void WhatYesterdaysPageDidIsSaidOnTheDay()
    {
        var agenda = new DayAgenda { Date = Today, Events = [] };
        var report = Foreword.Domain.Document.ReadBackReport.Nothing.WithTick("Vitamins").WithEventNotAdded("Dentist");

        var pdf = composer.Compose(new DayDocument { Columns = Household.Layout.Printed, Date = agenda.Date, Agenda = agenda, YesterdaysPage = report });

        using var document = UglyToad.PdfPig.PdfDocument.Open(new MemoryStream(pdf));
        var text = document.GetPage(1).Text.Replace(" ", string.Empty, StringComparison.Ordinal);
        Assert.Contains("Fromyesterday’spage", text, StringComparison.Ordinal);
        Assert.Contains("Vitamins", text, StringComparison.Ordinal);
        Assert.Contains("Dentist", text, StringComparison.Ordinal);
    }

    [Fact]
    public void APenThatDidNothingLeavesNoNote()
    {
        var agenda = new DayAgenda { Date = Today, Events = [] };

        var pdf = composer.Compose(new DayDocument { Columns = Household.Layout.Printed, Date = agenda.Date, Agenda = agenda });

        using var document = UglyToad.PdfPig.PdfDocument.Open(new MemoryStream(pdf));
        Assert.DoesNotContain("yesterday", document.GetPage(1).Text, StringComparison.Ordinal);
    }

    /// <summary>Nothing held, nothing said: the page carries no note about calendars.</summary>
    [Fact]
    public void NothingIsSaidWhenNothingIsHeld()
    {
        var agenda = new DayAgenda { Date = Today, Events = [] };

        var pdf = composer.Compose(new DayDocument { Columns = Household.Layout.Printed, Date = agenda.Date, Agenda = agenda });

        using var document = UglyToad.PdfPig.PdfDocument.Open(new MemoryStream(pdf));
        Assert.DoesNotContain("no column yet", document.GetPage(1).Text, StringComparison.Ordinal);
    }

    [Fact]
    public void Compose_ProducesTwoPages_TimelineThenOutlook()
    {
        var agenda = new DayAgenda
        {
            Date = Today,
            Events = [TimedEvent(Household.Alex, 9, 10, "Standup")]
        };
        var outlook = new[] { TimedEvent(Household.Sam, 12, 13, "Dentist") };

        var pdf = composer.Compose(new DayDocument { Columns = Household.Layout.Printed, Date = agenda.Date, Agenda = agenda, Outlook = outlook });

        Assert.Equal("%PDF", System.Text.Encoding.ASCII.GetString(pdf, 0, 4));
        Assert.Equal(4, PageCount(pdf));
    }

    [Fact]
    public void Compose_HandlesEmptyDay()
    {
        var agenda = new DayAgenda { Date = Today, Events = [] };

        var pdf = composer.Compose(new DayDocument { Columns = Household.Layout.Printed, Date = agenda.Date, Agenda = agenda });

        Assert.True(pdf.Length > 0);
        Assert.Equal(4, PageCount(pdf));
    }

    [Fact]
    public void Compose_WithCarryoverNotes_DoesNotThrow()
    {
        var agenda = new DayAgenda { Date = Today, Events = [] };
        var carryovers = new[] { new ParsedNote { Text = "illegible scribble", Confidence = 0.2 } };

        var pdf = composer.Compose(new DayDocument { Columns = Household.Layout.Printed, Date = agenda.Date, Agenda = agenda, UnreadableCarryovers = carryovers });

        Assert.True(PageCount(pdf) >= 2);
    }

    [Fact]
    public void Compose_RendersEventsAcrossAllColumns()
    {
        var agenda = new DayAgenda
        {
            Date = Today,
            Events =
            [
                TimedEvent(Household.Alex, 8, 16, "Work"),
                TimedEvent(Household.Sam, 8, 15, "Work"),
                TimedEvent(Household.Riley, 9, 12, "School"),
                TimedEvent(Household.Jo, 13, 14, "Nap"),
                TimedEvent(PersonColumn.Watch, 19, 22, "Red Sox")
            ]
        };

        var pdf = composer.Compose(new DayDocument { Columns = Household.Layout.Printed, Date = agenda.Date, Agenda = agenda });

        Assert.Equal(4, PageCount(pdf));
    }

    // ---- the merged document ----

    /// <summary>
    /// Four pages, always, in the bound order — even on a day with nothing on it. A document whose
    /// page count depends on the day is one whose tabs point at different pages each morning.
    /// </summary>
    [Fact]
    public void TheDocumentIsAlwaysItsFourPages()
    {
        var empty = composer.Compose(new DayDocument
        { Columns = Household.Layout.Printed,
            Date = Today,
            Agenda = new DayAgenda { Date = Today, Events = [] },
        });

        var full = composer.Compose(new DayDocument
        { Columns = Household.Layout.Printed,
            Date = Today,
            Agenda = new DayAgenda { Date = Today, Events = [TimedEvent(Household.Alex, 9, 10, "Standup")] },
            Outlook = [TimedEvent(Household.Sam, 12, 13, "Dentist")],
            Tasks = [Printed("Call Mom")],
            Weather = Forecast(),
        });

        Assert.Equal(4, PageCount(empty));
        Assert.Equal(4, PageCount(full));
    }

    /// <summary>Every page carries all four tabs, so the strip is the same wherever you are.</summary>
    [Fact]
    public void EveryPageCarriesTheWholeTabStrip()
    {
        var pdf = composer.Compose(new DayDocument
        { Columns = Household.Layout.Printed,
            Date = Today,
            Agenda = new DayAgenda { Date = Today, Events = [] },
            Weather = Forecast(),
        });

        using var document = UglyToad.PdfPig.PdfDocument.Open(new MemoryStream(pdf));

        foreach (var page in document.GetPages())
        {
            Assert.Equal(4, page.GetAnnotations()
                .Count(a => a.Type == UglyToad.PdfPig.Annotations.AnnotationType.Link));
        }
    }

    /// <summary>
    /// The pages say what they are. Read back as text rather than looked at, which is all a test can
    /// honestly claim about a drawn page — but it does catch a page composed into the wrong slot,
    /// which is the mistake that makes every tab in the document point somewhere unexpected.
    /// </summary>
    [Fact]
    public void ThePagesAreInTheBoundOrder()
    {
        var pdf = composer.Compose(new DayDocument
        { Columns = Household.Layout.Printed,
            Date = Today,
            Agenda = new DayAgenda { Date = Today, Events = [] },
            Weather = Forecast(),
            Tasks = [Printed("Call Mom")],
        });

        using var document = UglyToad.PdfPig.PdfDocument.Open(new MemoryStream(pdf));

        Assert.Contains("Monday, June 1", document.GetPage(1).Text, StringComparison.Ordinal);
        Assert.Contains("Weather", document.GetPage(2).Text, StringComparison.Ordinal);
        Assert.Contains("The week ahead", document.GetPage(3).Text, StringComparison.Ordinal);
        Assert.Contains("Checklist", document.GetPage(4).Text, StringComparison.Ordinal);
    }

    /// <summary>
    /// A task reaches the page it belongs on. The band is inferred, so this is the one place the
    /// inference and the drawing meet.
    /// </summary>
    [Fact]
    public void TasksAreDrawnUnderTheirBands()
    {
        var pdf = composer.Compose(new DayDocument
        { Columns = Household.Layout.Printed,
            Date = Today,
            Agenda = new DayAgenda { Date = Today, Events = [] },
            Tasks =
            [
                Printed("Vitamins"),
                Printed("Call Mom"),
                Printed("Bins out"),
            ],
        });

        using var document = UglyToad.PdfPig.PdfDocument.Open(new MemoryStream(pdf));
        var checklist = document.GetPage(4).Text;

        Assert.Contains("Vitamins", checklist, StringComparison.Ordinal);
        Assert.Contains("Call Mom", checklist, StringComparison.Ordinal);
        Assert.Contains("Bins out", checklist, StringComparison.Ordinal);
        Assert.Contains("MORNING", checklist, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("EVENING", checklist, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// A morning with no forecast says so rather than drawing an empty chart. An empty chart is a
    /// forecast of nothing, which is a different and worse claim than "no forecast came back".
    /// </summary>
    [Fact]
    public void AMorningWithNoForecastSaysSo()
    {
        var pdf = composer.Compose(new DayDocument
        { Columns = Household.Layout.Printed,
            Date = Today,
            Agenda = new DayAgenda { Date = Today, Events = [] },
        });

        using var document = UglyToad.PdfPig.PdfDocument.Open(new MemoryStream(pdf));

        Assert.Contains("No forecast", document.GetPage(2).Text, StringComparison.Ordinal);
    }

    /// <summary>
    /// The owner's line is drawn when there is one. Nothing is drawn when there is not — a neutral
    /// sentence in the script face would be the app impersonating them.
    /// </summary>
    [Fact]
    public void TheVoiceIsDrawnOnlyWhenThereIsOne()
    {
        var agenda = new DayAgenda { Date = Today, Events = [] };

        var withVoice = composer.Compose(new DayDocument
        { Columns = Household.Layout.Printed,
            Date = Today, Agenda = agenda, Voice = "Otherwise a quiet Sunday.",
        });
        var without = composer.Compose(new DayDocument { Columns = Household.Layout.Printed, Date = Today, Agenda = agenda });

        using var spoken = UglyToad.PdfPig.PdfDocument.Open(new MemoryStream(withVoice));
        using var silent = UglyToad.PdfPig.PdfDocument.Open(new MemoryStream(without));

        Assert.Contains("quiet Sunday", spoken.GetPage(1).Text, StringComparison.Ordinal);
        Assert.DoesNotContain("quiet Sunday", silent.GetPage(1).Text, StringComparison.Ordinal);
    }

    /// <summary>
    /// A meeting inside the work block is drawn inside it — checked on the finished page by where
    /// its letters actually land, since "looks nested" is otherwise a claim no test can make.
    ///
    /// <para>The standup's text starts further in than the band's own label, which is what an indent
    /// looks like from the outside. Without it the two are drawn at the same width, one exactly over
    /// the other, and the band reads as something the meeting interrupted rather than as the day it
    /// belongs to.</para>
    /// </summary>
    [Fact]
    public void AMeetingInsideTheWorkBlockIsDrawnInsideIt()
    {
        var work = TimedEvent(Household.Alex, 9, 17, "Work");
        work.Kind = EventKind.WorkBlock;

        var pdf = composer.Compose(new DayDocument
        { Columns = Household.Layout.Printed,
            Date = Today,
            Agenda = new DayAgenda
            {
                Date = Today,
                Events = [work, TimedEvent(Household.Alex, 9, 10, "Standup")],
            },
        });

        using var document = UglyToad.PdfPig.PdfDocument.Open(new MemoryStream(pdf));
        var words = document.GetPage(1).GetWords().ToList();

        var band = words.Single(w => w.Text == "Work").BoundingBox.Left;
        var meeting = words.Single(w => w.Text == "Standup").BoundingBox.Left;

        Assert.True(meeting > band,
            $"The standup starts at {meeting:0.#} and the band’s label at {band:0.#} — the meeting "
            + "is drawn at the band’s own edge rather than inside it.");
    }

    /// <summary>
    /// The foot is two columns, side by side. They answer opposite questions — what the day already
    /// holds that the grid could not draw, and empty space for something that is not today's — and
    /// stacking them buries whichever is second under whatever length the first happened to be.
    /// </summary>
    [Fact]
    public void TheFootPutsTheListAndTheWriteOnSpaceSideBySide()
    {
        var agenda = new DayAgenda
        {
            Date = Today,
            Events =
            [
                // Four at once: two are drawn, two fall to the list.
                TimedEvent(Household.Alex, 9, 10, "First"),
                TimedEvent(Household.Alex, 9, 10, "Second"),
                TimedEvent(Household.Alex, 9, 10, "Third"),
                TimedEvent(Household.Alex, 9, 10, "Fourth"),
            ],
        };

        var pdf = composer.Compose(new DayDocument { Columns = Household.Layout.Printed, Date = agenda.Date, Agenda = agenda });

        using var document = UglyToad.PdfPig.PdfDocument.Open(new MemoryStream(pdf));
        var words = document.GetPage(1).GetWords().ToList();

        var list = words.Single(w => w.Text == "Also").BoundingBox;
        var writeOn = words.Single(w => w.Text == "Future").BoundingBox;

        // Same line, different columns — not one under the other.
        Assert.True(writeOn.Left > list.Right,
            $"The write-on heading starts at {writeOn.Left:0.#}, left of where the list ends at {list.Right:0.#}.");
        Assert.True(Math.Abs(writeOn.Bottom - list.Bottom) < 2,
            "The two headings are on different lines, so the columns are stacked rather than side by side.");
    }

    /// <summary>
    /// Yesterday's unreadable handwriting is listed so it can be written again. It is the only copy
    /// left — the sheet it was on is trashed once today's lands — so dropping it silently loses
    /// whatever the owner wrote.
    /// </summary>
    [Fact]
    public void UnreadableCarryoversAreListedForReEntry()
    {
        var pdf = composer.Compose(new DayDocument
        { Columns = Household.Layout.Printed,
            Date = Today,
            Agenda = new DayAgenda { Date = Today, Events = [] },
            UnreadableCarryovers = [new ParsedNote { Text = "illegible scribble", Confidence = 0.2 }],
        });

        using var document = UglyToad.PdfPig.PdfDocument.Open(new MemoryStream(pdf));

        Assert.Contains("illegible scribble", document.GetPage(1).Text, StringComparison.Ordinal);
    }

    // A task already placed for today, which is what the page draws. The placement engine has its
    // own tests; these are about the drawing.
    private static PrintedTask Printed(string title, DateOnly? due = null, string note = "") =>
        new(new ForewordTask
        {
            Id = title,
            Title = title,
            Kind = TaskKind.Once,
            Due = due,
        }, note);

    private static WeatherReport Forecast() => new()
    {
        Today = new TodayWeather
        {
            Date = Today,
            High = 78,
            Low = 57,
            HighAt = Today.ToDateTime(new TimeOnly(15, 0)),
            Condition = "Clearing",
            Sun = new SunAndMoon(new TimeOnly(6, 32), new TimeOnly(19, 21), "WANING_GIBBOUS"),
            Hours =
            [
                .. Enumerable.Range(0, 17).Select(i => new HourWeather(
                    Today.ToDateTime(new TimeOnly(6 + i, 0)),
                    57 + i,
                    i < 4 ? 70 : 0)),
            ],
        },
        Week =
        [
            .. Enumerable.Range(0, 7).Select(i =>
                new WeekDay(Today.AddDays(i), "Sunny", 78 + i, 57 + i, 5)),
        ],
        Allergy =
        [
            new AllergyReading("Ragweed", "High", 4),
            new AllergyReading("Grass", "Low", 1),
            new AllergyReading("Tree", "None", 0),
            new AllergyReading("Air quality", "50 · Moderate", 2),
        ],
    };
}
