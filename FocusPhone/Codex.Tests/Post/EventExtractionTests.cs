using Codex.Domain.Post;
using Xunit;

namespace Codex.Tests.Post;

/// <summary>
/// Phase 2 of the mail-to-calendar work: what a reading may say about the events in one message, and what is done with
/// each before anything could be written. Replies are the shapes the instruction asks for, over invented messages from a
/// school, a team, a church and a daycare. They cannot show the model's judgement, only that a reply is read strictly.
/// </summary>
public class EventExtractionTests
{
    private static readonly DateOnly Sent = new(2026, 9, 1);

    private static IReadOnlyList<ExtractedEvent> Read(string reply) => EventExtraction.Parse(reply, Sent);

    [Fact]
    public void ASchoolMessageWithTwoEventsGivesTwo()
    {
        var events = Read("""
            {"kind":"human","events":[
              {"title":"Picture day","startsOn":"2026-09-17","who":"Ada","confidence":"high"},
              {"title":"Curriculum night","startsOn":"2026-09-24","startsAt":"18:30","endsAt":"20:00","location":"Maple Grove gym","confidence":"medium"}]}
            """);

        Assert.Equal(2, events.Count);
        Assert.Null(events[0].StartsAt);
        Assert.True(events[0].AllDay);
        Assert.Equal(new TimeOnly(18, 30), events[1].StartsAt);
        Assert.Equal(new TimeOnly(20, 0), events[1].EndsAt);
        Assert.Equal("Maple Grove gym", events[1].Location);
        Assert.Equal(EventConfidence.Medium, events[1].Confidence);
        Assert.Equal("Ada", events[0].Who);
    }

    [Fact]
    public void TheOldSingleEventReplyStillReads()
    {
        var events = Read("""{"kind":"human","event":{"title":"Recital","startsOn":"2026-09-12","startsAt":"19:30"}}""");

        var only = Assert.Single(events);
        Assert.Equal("Recital", only.Title);
        Assert.Equal(EventConfidence.Low, only.Confidence); // a reply that never said how sure it was is not trusted
    }

    [Fact]
    public void AnEventWithoutATitleOrADayIsDroppedNotGuessed()
    {
        var events = Read("""{"events":[{"startsOn":"2026-09-17"},{"title":"No day"},{"title":"Bad day","startsOn":"next Tuesday"},{"title":"Fine","startsOn":"2026-09-18"}]}""");

        Assert.Equal(["Fine"], events.Select(e => e.Title));
    }

    [Fact]
    public void ADateThatHasAlreadyPassedOrIsMoreThanAYearAwayIsDropped()
    {
        var events = Read("""{"events":[{"title":"Last week","startsOn":"2026-08-20"},{"title":"Yesterday","startsOn":"2026-08-31"},{"title":"Far","startsOn":"2027-10-01"},{"title":"Next spring","startsOn":"2027-04-10"}]}""");

        Assert.Equal(["Yesterday", "Next spring"], events.Select(e => e.Title));
    }

    [Fact]
    public void ABadReplyOrNoReplyIsNoEventsAndNeverThrows()
    {
        Assert.Empty(Read("sorry, I can't"));
        Assert.Empty(Read("{\"events\":\"none\"}"));
        Assert.Empty(EventExtraction.Parse(null, Sent));
        Assert.Empty(Read("{\"events\":[42,null,\"x\"]}"));
    }

    [Fact]
    public void NoMoreThanTwelveAreTakenFromOneMessage()
    {
        var many = string.Join(',', Enumerable.Range(1, 30).Select(i => $$"""{"title":"Game {{i}}","startsOn":"2026-10-{{i:00}}"}"""));

        Assert.Equal(12, Read("{\"events\":[" + many.Replace("2026-10-30", "2026-10-29") + "]}").Count);
    }

    [Fact]
    public void AnEndBeforeTheStartIsTreatedAsNoEnd()
    {
        var only = Assert.Single(Read("""{"events":[{"title":"Practice","startsOn":"2026-09-10","startsAt":"17:00","endsAt":"16:00"}]}"""));

        Assert.Null(only.EndsAt);
    }

    // Weekly practice: the days it names, an end if the message gave one, and never an open-ended series.
    [Fact]
    public void AWeeklyPracticeKeepsItsDaysAndEnd()
    {
        var only = Assert.Single(Read("""
            {"events":[{"title":"Otters practice","startsOn":"2026-09-08","startsAt":"16:30","endsAt":"17:30",
              "repeat":{"every":"week","days":["TU","TH"],"until":"2026-11-19"},"confidence":"high"}]}
            """));

        Assert.Equal(["TU", "TH"], only.Repeat!.Days);
        Assert.Equal(new DateOnly(2026, 11, 19), only.Repeat.Until);
        Assert.Equal("FREQ=WEEKLY;BYDAY=TU,TH;UNTIL=20261120T055959Z", only.Repeat.Rule(false, TimeZoneInfo.FindSystemTimeZoneById("America/Chicago")));
    }

    [Fact]
    public void ASeriesWithNoEndIsCappedAtTwelveWeeks()
    {
        var only = Assert.Single(Read("""{"events":[{"title":"Choir","startsOn":"2026-09-06","startsAt":"09:00","repeat":{"every":"week","days":["SU"]}}]}"""));

        Assert.Equal(new DateOnly(2026, 11, 28), only.Repeat!.Until);
    }

    [Fact]
    public void ACountIsKeptButCappedAtSixty()
    {
        var only = Assert.Single(Read("""{"events":[{"title":"Swim","startsOn":"2026-09-08","startsAt":"16:00","repeat":{"every":"day","count":500}}]}"""));

        Assert.Equal(60, only.Repeat!.Count);
        Assert.Equal("FREQ=DAILY;COUNT=60", only.Repeat.Rule(false, TimeZoneInfo.Utc));
    }

    [Fact]
    public void ARepeatNobodyCanReadIsNoRepeatNotAGuess()
    {
        var only = Assert.Single(Read("""{"events":[{"title":"Choir","startsOn":"2026-09-06","repeat":{"every":"fortnight","days":["XX"]}}]}"""));

        Assert.Null(only.Repeat);
    }

    [Fact]
    public void AnAllDaySeriesEndsOnADateNotATime() =>
        Assert.Equal("FREQ=WEEKLY;BYDAY=FR;UNTIL=20261023",
            new EventRepeat(1, "WEEKLY", ["FR"], new DateOnly(2026, 10, 23), null).Rule(true, TimeZoneInfo.Utc));
}

public class EventSlotTests
{
    private static readonly TimeZoneInfo Chicago = TimeZoneInfo.FindSystemTimeZoneById("America/Chicago");

    private static ExtractedEvent Event(TimeOnly? at, TimeOnly? until = null, DateOnly? on = null, DateOnly? endsOn = null) =>
        new("Thing", on ?? new DateOnly(2026, 9, 17), at, until, endsOn, null, null, null, EventConfidence.High);

    [Fact]
    public void ATimedEventWithNoEndIsOneHour()
    {
        var slot = EventSlot.Resolve(Event(new TimeOnly(16, 30)), Chicago);

        Assert.False(slot.AllDay);
        Assert.Equal(new DateTimeOffset(2026, 9, 17, 16, 30, 0, TimeSpan.FromHours(-5)), slot.Start);
        Assert.Equal(slot.Start.AddHours(1), slot.End);
    }

    [Fact]
    public void AStatedEndIsKept() =>
        Assert.Equal(TimeSpan.FromMinutes(90), EventSlot.Resolve(Event(new TimeOnly(9, 0), new TimeOnly(10, 30)), Chicago).Length);

    [Fact]
    public void AnHourThatWouldPassMidnightEndsAtTheEndOfTheDay()
    {
        var slot = EventSlot.Resolve(Event(new TimeOnly(23, 30)), Chicago);

        Assert.Equal(new DateTimeOffset(2026, 9, 17, 23, 59, 0, TimeSpan.FromHours(-5)), slot.End);
    }

    [Fact]
    public void AnAllDayEventEndsTheNextDayAndAMultiDayOneAfterItsLastDay()
    {
        var one = EventSlot.Resolve(Event(null), Chicago);
        var three = EventSlot.Resolve(Event(null, endsOn: new DateOnly(2026, 9, 19)), Chicago);

        Assert.True(one.AllDay);
        Assert.Equal(new DateOnly(2026, 9, 18), one.EndDate);
        Assert.Equal(new DateOnly(2026, 9, 20), three.EndDate);
    }

    [Fact]
    public void TheHouseholdZoneDecidesTheOffsetAcrossTheClockChange()
    {
        var summer = EventSlot.Resolve(Event(new TimeOnly(18, 0), on: new DateOnly(2026, 10, 31)), Chicago);
        var winter = EventSlot.Resolve(Event(new TimeOnly(18, 0), on: new DateOnly(2026, 11, 2)), Chicago);

        Assert.Equal(TimeSpan.FromHours(-5), summer.Start.Offset);
        Assert.Equal(TimeSpan.FromHours(-6), winter.Start.Offset);
    }

    [Fact]
    public void ATimeThatDoesNotExistThatNightMovesForwardAnHour()
    {
        var slot = EventSlot.Resolve(Event(new TimeOnly(2, 30), on: new DateOnly(2026, 3, 8)), Chicago);

        Assert.Equal(new TimeOnly(3, 30), TimeOnly.FromDateTime(slot.Start.DateTime));
    }
}

public class ChildMatchTests
{
    private static readonly IReadOnlyList<ChildProfile> Girls =
    [
        new("Ada", ["Ada", "Mrs. Rowan", "Otters"]),
        new("Bea", ["Bea", "Room 4", "Little Sprouts"]),
    ];

    [Fact]
    public void ANameInTheSubjectPlacesTheEventOnThatGirl()
    {
        var match = ChildMatch.Find(Girls, from: "office@example.com", subject: "Ada: picture day", body: "Please see attached.");

        Assert.Equal(["Ada"], match.Names);
        Assert.False(match.Shared);
    }

    [Fact]
    public void ATeamOrTeacherKeywordInTheBodyPlacesIt()
    {
        Assert.Equal(["Ada"], ChildMatch.Find(Girls, "coach@example.com", "Schedule", "The Otters play at 5pm.").Names);
        Assert.Equal(["Bea"], ChildMatch.Find(Girls, "daycare@example.com", "Parent night", "All families of Little Sprouts are invited.").Names);
    }

    [Fact]
    public void BothGirlsInTheSubjectMeansBoth() =>
        Assert.Equal(["Ada", "Bea"], ChildMatch.Find(Girls, "x@example.com", "Ada and Bea: pictures", "").Names);

    // A girl named only in the body is overruled by one named in the subject, so a forwarded thread's old names don't spread an event.
    [Fact]
    public void ASubjectHitOutranksABodyHit() =>
        Assert.Equal(["Bea"], ChildMatch.Find(Girls, "x@example.com", "Bea's recital", "Ada was at the last one too.").Names);

    [Fact]
    public void NobodyNamedMeansTheSharedFamilyCalendar()
    {
        var match = ChildMatch.Find(Girls, "pta@example.com", "Bake sale", "Everyone welcome.");

        Assert.True(match.Shared);
        Assert.Empty(match.Names);
    }

    [Fact]
    public void AKeywordIsAWholeWordNotAFragment() =>
        Assert.True(ChildMatch.Find(Girls, "x@example.com", "Adagio concert", "Bring a chair.").Shared);

    [Fact]
    public void TheModelsOwnReadingOfWhoCanPlaceItToo() =>
        Assert.Equal(["Bea"], ChildMatch.Find(Girls, "x@example.com", "Pictures", "Details inside.", who: "bea").Names);

    [Fact]
    public void NoGirlsKnownIsSharedNotAnError() =>
        Assert.True(ChildMatch.Find([], "x@example.com", "Ada: pictures", "").Shared);
}

public class MailReadingEventsTests
{
    [Fact]
    public void AReplyWithEventsGivesTheListAndTheFirstAsTheSingleOffer()
    {
        var reading = MailReading.Parse("""{"kind":"human","events":[{"title":"Picture day","startsOn":"2026-09-17"},{"title":"Retakes","startsOn":"2026-10-08"}]}""", new DateOnly(2026, 9, 1));

        Assert.Equal(MailClass.Human, reading.Kind);
        Assert.Equal(2, reading.Events.Count);
        Assert.Equal("Picture day", reading.Event!.Title);
    }

    [Fact]
    public void TheOldReplyStillGivesItsOneEventInBothPlaces()
    {
        var reading = MailReading.Parse("""{"kind":"human","event":{"title":"Recital","startsOn":"2026-09-12"}}""", new DateOnly(2026, 9, 1));

        Assert.Single(reading.Events);
        Assert.Equal("Recital", reading.Event!.Title);
    }

    [Fact]
    public void NothingIsEmptyAndTheDefaultsHold()
    {
        Assert.Empty(MailReading.Nothing.Events);
        Assert.Empty(MailReading.Failed.Events);
    }

    // The instruction is what the model is held to, so the fields the parser reads must be the ones it is asked for.
    [Theory]
    [InlineData("startsAt")]
    [InlineData("endsAt")]
    [InlineData("endsOn")]
    [InlineData("location")]
    [InlineData("repeat")]
    [InlineData("confidence")]
    [InlineData("never invent a date")]
    public void TheInstructionAsksForWhatTheParserReads(string field) =>
        Assert.Contains(field, Codex.Infrastructure.Email.MailReadingClient.Instruction);
}
