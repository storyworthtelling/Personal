using Codex.Domain.Post;
using Codex.Infrastructure.Calendar;
using Xunit;
using GoogleEvent = global::Google.Apis.Calendar.v3.Data.Event;
using GoogleDateTime = global::Google.Apis.Calendar.v3.Data.EventDateTime;

namespace Codex.Tests.Post;

public class GoogleEventShapesTests
{
    private static readonly TimeZoneInfo Zone = TimeZoneInfo.FindSystemTimeZoneById("America/Chicago");

    private static ExtractedEvent Event(TimeOnly? at, TimeOnly? until = null, EventRepeat? repeat = null, string? location = null) =>
        new("Otters practice", new DateOnly(2026, 9, 17), at, until, null, location, repeat, null, EventConfidence.High);

    [Fact]
    public void ATimedEventCarriesItsZoneAndNoReminders()
    {
        var item = Event(new TimeOnly(16, 30), new TimeOnly(17, 30), location: "Field 2");

        var google = GoogleEventShapes.ToGoogle(item, EventSlot.Resolve(item, Zone), Zone);

        Assert.Equal("Otters practice", google.Summary);
        Assert.Equal("Field 2", google.Location);
        Assert.Equal(new DateTimeOffset(2026, 9, 17, 16, 30, 0, TimeSpan.FromHours(-5)), google.Start.DateTimeDateTimeOffset);
        Assert.Equal("America/Chicago", google.Start.TimeZone);
        Assert.False(google.Reminders.UseDefault);
        Assert.Empty(google.Reminders.Overrides);
        Assert.Null(google.Recurrence);
    }

    [Fact]
    public void AnAllDayEventIsADateWithAnExclusiveEnd()
    {
        var item = Event(null);

        var google = GoogleEventShapes.ToGoogle(item, EventSlot.Resolve(item, Zone), Zone);

        Assert.Equal("2026-09-17", google.Start.Date);
        Assert.Equal("2026-09-18", google.End.Date);
        Assert.Null(google.Start.DateTimeDateTimeOffset);
    }

    [Fact]
    public void ASeriesCarriesItsRule()
    {
        var item = Event(new TimeOnly(16, 30), repeat: new EventRepeat(1, "WEEKLY", ["TH"], new DateOnly(2026, 11, 19), null));

        var google = GoogleEventShapes.ToGoogle(item, EventSlot.Resolve(item, Zone), Zone);

        Assert.Equal(["RRULE:FREQ=WEEKLY;BYDAY=TH;UNTIL=20261120T055959Z"], google.Recurrence);
    }

    [Fact]
    public void ATimedGoogleEventReadsBackInTheHouseholdsDay()
    {
        var google = new GoogleEvent
        {
            Id = "e1",
            Summary = "Recital",
            Location = "Hall",
            Start = new GoogleDateTime { DateTimeDateTimeOffset = new DateTimeOffset(2026, 9, 18, 0, 30, 0, TimeSpan.Zero) },
            End = new GoogleDateTime { DateTimeDateTimeOffset = new DateTimeOffset(2026, 9, 18, 1, 30, 0, TimeSpan.Zero) },
        };

        var read = Assert.IsType<ExistingEvent>(GoogleEventShapes.FromGoogle(google, "cal", Zone));

        Assert.Equal(new DateOnly(2026, 9, 17), read.Day); // 00:30 UTC is the evening before in Chicago
        Assert.False(read.AllDay);
        Assert.Equal("Hall", read.Location);
        Assert.Equal("cal", read.CalendarId);
    }

    [Fact]
    public void AnAllDayGoogleEventReadsAsADayAndACancelledOneNotAtAll()
    {
        var allDay = new GoogleEvent { Id = "e2", Summary = "Holiday", Start = new GoogleDateTime { Date = "2026-09-17" }, End = new GoogleDateTime { Date = "2026-09-18" } };
        var cancelled = new GoogleEvent { Id = "e3", Status = "cancelled", Start = allDay.Start, End = allDay.End };

        Assert.True(GoogleEventShapes.FromGoogle(allDay, "cal", Zone)!.AllDay);
        Assert.Equal(new DateOnly(2026, 9, 17), GoogleEventShapes.FromGoogle(allDay, "cal", Zone)!.Day);
        Assert.Null(GoogleEventShapes.FromGoogle(cancelled, "cal", Zone));
        Assert.Null(GoogleEventShapes.FromGoogle(new GoogleEvent { Id = "e4", Summary = "No start" }, "cal", Zone));
    }

    [Fact]
    public void ASnapshotPatchesBackTheValuesItHolds()
    {
        var snapshot = new EventSnapshot("Practice", false, new DateTimeOffset(2026, 9, 17, 16, 30, 0, TimeSpan.FromHours(-5)), new DateTimeOffset(2026, 9, 17, 17, 30, 0, TimeSpan.FromHours(-5)), "Field 2", null);

        var patch = GoogleEventShapes.PatchFrom(snapshot, Zone);

        Assert.Equal("Practice", patch.Summary);
        Assert.Equal("Field 2", patch.Location);
        Assert.Equal(snapshot.Start, patch.Start.DateTimeDateTimeOffset);
    }

    [Fact]
    public void AnUpdatePatchesOnlyWhatChanged()
    {
        var item = Event(new TimeOnly(17, 0));
        var slot = EventSlot.Resolve(item, Zone);

        var patch = GoogleEventShapes.PatchFrom(slot, location: null, title: null, Zone);

        Assert.Null(patch.Summary);
        Assert.Null(patch.Location);
        Assert.NotNull(patch.Start);
    }
}
