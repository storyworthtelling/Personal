using System.Text.Json;
using Codex.Domain.Post;
using Codex.Infrastructure.Calendar;
using Codex.Infrastructure.Email;
using Xunit;

namespace Codex.Tests.Post;

/// <summary>What school mail and flyers ask a parent to do, read, kept beside the event and sent to Foreword. Invented names throughout.</summary>
public class PostAsksTests
{
    private static readonly TimeZoneInfo Zone = TimeZoneInfo.FindSystemTimeZoneById("America/Chicago");
    private static readonly DateTimeOffset Now = new(2025, 12, 20, 8, 0, 0, TimeSpan.FromHours(-6));
    private static readonly DateOnly Sent = new(2025, 12, 20);
    private static readonly DateOnly Trip = new(2026, 1, 9);
    private const string Family = "family@example.com";

    private static readonly EventHousehold Household = new(
        [new ChildCalendar(new ChildProfile("Ada", []), "ada-cal@example.com"), new ChildCalendar(new ChildProfile("Bea", []), "bea-cal@example.com")],
        Family, Zone);

    private static ExtractedEvent Read(string asks, string more = "") =>
        Assert.Single(EventExtraction.Parse(
            "{\"events\":[{\"title\":\"Museum trip\",\"startsOn\":\"2026-01-09\",\"confidence\":\"high\"" + more + ",\"asks\":" + asks + "}]}", Sent));

    private static ExtractedEvent Event(params EventAsk[] asks) =>
        new("Museum trip", Trip, null, null, null, null, null, null, EventConfidence.High) { Asks = asks, School = true };

    private static IncomingMessage Message(string id = "m1", string subject = "Museum trip") => new(id, "office@example.com", subject, "Details.");

    private static (MailEventService Service, FakeEventCalendar Calendar, List<string> Lines) Make()
    {
        var calendar = new FakeEventCalendar();
        var lines = new List<string>();
        return (new MailEventService(calendar, () => Now, (_, line) => lines.Add(line)), calendar, lines);
    }

    [Fact]
    public void AnAskIsReadWithTheDayItIsDue()
    {
        var read = Read("[{\"do\":\"sign the museum trip slip.\",\"by\":\"2026-01-02\"},{\"do\":\"Pack a lunch\"}]", ",\"school\":true");

        Assert.Equal([new EventAsk("Sign the museum trip slip", new DateOnly(2026, 1, 2)), new EventAsk("Pack a lunch", null)], read.Asks);
        Assert.True(read.School);
    }

    [Theory]
    [InlineData("null")]
    [InlineData("\"sign it\"")]
    [InlineData("[{\"by\":\"2026-01-02\"},{\"do\":\" \"},7]")]
    public void AskNothingReadableAndTheEventStillStands(string asks) => Assert.Empty(Read(asks).Asks);

    [Theory]
    [InlineData("2026-01-10")] // after the event
    [InlineData("2025-01-02")] // long gone
    [InlineData("Friday")]
    public void ADueDayThatCannotBeRightIsLeftOff(string by) => Assert.Null(Assert.Single(Read("[{\"do\":\"Sign it\",\"by\":\"" + by + "\"}]").Asks).By);

    [Fact]
    public void ARunawayReplyIsCut()
    {
        var many = string.Join(",", Enumerable.Range(0, 20).Select(n => "{\"do\":\"Bring " + new string('x', 200) + n + "\"}"));

        var asks = Read("[" + many + "]").Asks;

        Assert.Equal(EventAsk.Most, asks.Count);
        Assert.All(asks, ask => Assert.True(ask.Do.Length <= EventAsk.MaxText));
    }

    [Fact]
    public void BothReadersAreAskedForThem()
    {
        foreach (var instruction in new[] { MailReadingClient.Instruction, FlyerReadingClient.Instruction })
        {
            Assert.Contains("\"asks\":[{\"do\":string,\"by\":\"YYYY-MM-DD\"}]", instruction);
            Assert.Contains("\"school\"", instruction);
        }
    }

    [Fact]
    public async Task WhatAnEventAsksIsKeptWithTheEventItWasWrittenAs()
    {
        var (service, _, lines) = Make();

        var run = await service.ApplyAsync(PostChangeBook.Empty, Message(), [Event(new EventAsk("Sign the slip", new DateOnly(2026, 1, 2)))], Household);

        var sent = Assert.Single(PostAsks.From(run.Book));
        Assert.Equal(Assert.Single(run.Book.Entries).EventId, sent.Event);
        Assert.Equal(("Sign the slip", "Museum trip", Trip, new DateOnly(2026, 1, 2), PostAskFrom.School), (sent.Do, sent.Title, sent.On, sent.By, sent.From));
        Assert.DoesNotContain("slip", string.Join(' ', lines), StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task AnEventAlreadyOnTheCalendarStillAsks()
    {
        var (service, calendar, _) = Make();
        var slot = EventSlot.Resolve(Event(), Zone);
        calendar.Add(Family, new ExistingEvent("x1", Family, "Museum trip", Trip, slot.Start, slot.End, true, null, false));

        var run = await service.ApplyAsync(PostChangeBook.Empty, Message(), [Event(new EventAsk("Sign the slip", null))], Household);

        Assert.Empty(run.Book.Entries);
        Assert.Equal("x1", Assert.Single(PostAsks.From(run.Book)).Event);
    }

    [Fact]
    public async Task ADoubtfulEventAsksOnlyOnceItIsConfirmed()
    {
        var (service, _, _) = Make();
        var run = await service.ApplyAsync(PostChangeBook.Empty, Message(), [Event(new EventAsk("Sign the slip", null)) with { Confidence = EventConfidence.Low }], Household);
        Assert.Empty(PostAsks.From(run.Book));

        // The book is on the phone between the two.
        var stored = PostChangeBookCodec.Decode(PostChangeBookCodec.Encode(run.Book));
        var after = await service.ConfirmAsync(stored, Assert.Single(stored.Pending).Id, Household);

        Assert.Equal("Sign the slip", Assert.Single(PostAsks.From(after.Book)).Do);
    }

    [Fact]
    public async Task AnUndoneEventAsksNothing()
    {
        var (service, _, _) = Make();
        var run = await service.ApplyAsync(PostChangeBook.Empty, Message(), [Event(new EventAsk("Sign the slip", null))], Household);

        var after = await service.UndoAsync(run.Book, Assert.Single(run.Book.Entries).Id, Household);

        Assert.Empty(PostAsks.From(after));
    }

    [Fact]
    public async Task AReminderOfTheSameThingIsNotASecondAsk()
    {
        var (service, _, _) = Make();
        var first = await service.ApplyAsync(PostChangeBook.Empty, Message("m1"), [Event(new EventAsk("Sign the museum trip slip", null))], Household);

        var second = await service.ApplyAsync(first.Book, Message("m2"),
            [Event(new EventAsk("Return the signed museum slip", new DateOnly(2026, 1, 2)), new EventAsk("Pack a lunch", null))], Household);

        var asks = PostAsks.From(second.Book);
        Assert.Equal(["Sign the museum trip slip", "Pack a lunch"], asks.Select(ask => ask.Do));
        Assert.Equal(new DateOnly(2026, 1, 2), asks[0].By); // the reminder said when
        Assert.Equal(PostAsks.From(first.Book)[0].Id, asks[0].Id);
    }

    [Fact]
    public async Task OneAskOnTwoCalendarsHasOneId()
    {
        var (service, _, _) = Make();

        var run = await service.ApplyAsync(PostChangeBook.Empty, Message(subject: "Ada and Bea: museum trip"), [Event(new EventAsk("Sign the slip", null))], Household);

        var asks = PostAsks.From(run.Book);
        Assert.Equal(2, asks.Count);
        Assert.Single(asks.Select(ask => ask.Id).Distinct());
    }

    [Fact]
    public async Task AFlyerSaysItIsOne()
    {
        var (service, _, _) = Make();

        var run = await service.ApplyAsync(PostChangeBook.Empty, Message("flyer:abc"), [Event(new EventAsk("Find a white shirt", null))], Household);

        Assert.Equal(PostAskFrom.Flyer, Assert.Single(PostAsks.From(run.Book)).From);
    }

    [Fact]
    public async Task AnAskIsKeptUntilWellAfterItsEventHoweverFarAhead()
    {
        var (service, _, _) = Make();
        var run = await service.ApplyAsync(PostChangeBook.Empty, Message(), [Event(new EventAsk("Sign the slip", null)) with { StartsOn = Sent.AddDays(200) }], Household);

        Assert.Single(PostAsks.From(run.Book.Prune(Now.AddDays(190))));
        Assert.Empty(PostAsks.From(run.Book.Prune(Now.AddDays(200 + PostChangeBook.KeepNotes.Days + 2))));
    }

    [Fact]
    public void ABookFromBeforeAsksReadsAsOneWithNone()
    {
        const string old = """{"Entries":[],"Seen":{},"Pending":[{"Id":"p","SourceId":"m","At":"2025-12-20T08:00:00-06:00","CalendarId":"c","ExistingEventId":null,"Reason":0,"Event":{"Title":"Play","StartsOn":"2026-01-09","StartsAt":null,"EndsAt":null,"EndsOn":null,"Location":null,"Repeat":null,"Who":null,"Confidence":0}}]}""";

        var book = PostChangeBookCodec.Decode(old);

        Assert.Empty(PostAsks.From(book));
        Assert.Empty(Assert.Single(book.Pending).Event.Asks);
    }

    [Fact]
    public void TheWireNamesAreWhatForewordReads()
    {
        var json = PostAsks.Write([new PostAsk("id1", "e1", "Winter concert", new DateOnly(2025, 12, 30), "Find a white shirt", null, PostAskFrom.Flyer)]);

        using var document = JsonDocument.Parse(json);
        var one = document.RootElement[0];
        Assert.Equal(["id", "event", "title", "on", "do", "from"], one.EnumerateObject().Select(property => property.Name));
        Assert.Equal("2025-12-30", one.GetProperty("on").GetString());
        Assert.Equal("flyer", one.GetProperty("from").GetString());
    }
}
