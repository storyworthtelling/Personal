using Xunit;
using Codex.Domain.Post;
using Codex.Domain.Timeline;

namespace Codex.Tests.Post;

/// <summary>
/// Release 2's requests found in messages (the owner's approved board 10): a text or a person's mail that asks the owner to do
/// something, or invites them to something, is offered on the Waiting page, and nothing is added until the owner taps Add.
/// </summary>
public class FoundAsksTests
{
    private static readonly DateOnly Wednesday = new(2026, 12, 23);
    private static readonly DateTimeOffset Now = new(2026, 12, 23, 15, 0, 0, TimeSpan.Zero);

    private static TimelineItem Text(string words, bool incoming = true, string id = "t1", int hoursAgo = 1) =>
        new(TimelineItemKind.Message, "5550142", Now.AddHours(-hoursAgo), words, incoming, id) { Body = words };

    private static TimelineItem Mail(string words, MailClass? kind) =>
        new(TimelineItemKind.Email, "marta@example.com", Now.AddHours(-1), words, true, "m1") { Body = words, MailClass = kind };

    [Theory]
    [InlineData("Could you bring the folding table on Saturday?")]
    [InlineData("can you pick up Juniper at 3")]
    [InlineData("Would you mind grabbing milk")]
    [InlineData("Can we do dinner Thursday at 7?")]
    [InlineData("You’re invited to Robin’s party on the 4th")]
    [InlineData("Please send me the form by Friday")]
    [InlineData("Don't forget to sign the permission slip")]
    [InlineData("Join us for lunch Sunday")]
    public void AMessageThatMightAskIsRead(string words) => Assert.True(FoundAsks.MayHold(words));

    [Theory]
    [InlineData("Thanks, that was lovely")]
    [InlineData("On my way")]
    [InlineData("lol")]
    [InlineData("")]
    public void AMessageThatCannotAskIsNotSent(string words) => Assert.False(FoundAsks.MayHold(words));

    [Fact]
    public void OnlyARecentIncomingTextOrAPersonsMailIsRead()
    {
        var ask = "Could you bring the folding table on Saturday?";

        Assert.True(FoundAsks.ShouldRead(Text(ask), Now));
        Assert.False(FoundAsks.ShouldRead(Text(ask, incoming: false), Now));
        Assert.False(FoundAsks.ShouldRead(Text(ask, hoursAgo: 72), Now));
        Assert.True(FoundAsks.ShouldRead(Mail(ask, MailClass.Human), Now));
        Assert.False(FoundAsks.ShouldRead(Mail(ask, MailClass.Marketing), Now));
        Assert.False(FoundAsks.ShouldRead(Mail(ask, null), Now));
        Assert.False(FoundAsks.ShouldRead(Text("Your verification code is 482913. Don't share it."), Now));
        Assert.False(FoundAsks.ShouldRead(Text("Thanks!"), Now));
    }

    [Fact]
    public void ATaskIsReadWithItsQuoteAndWork()
    {
        var words = "Hi! Could you bring the folding table on Saturday? Thanks";
        var ask = FoundAsks.Read(
            """{"ask":"task","quote":"Could you bring the folding table on Saturday?","title":"Bring the folding table","day":"2026-12-26","band":"morning","minutes":15}""",
            words, Wednesday, mailOnly: false);

        Assert.NotNull(ask);
        Assert.Equal(WorkKind.Task, ask!.Work.Kind);
        Assert.Equal("Could you bring the folding table on Saturday?", ask.Quote);
        Assert.Equal("Bring the folding table", ask.Work.Title);
        Assert.Equal(new DateOnly(2026, 12, 26), ask.Work.Day);
        Assert.Equal(WorkBand.Morning, ask.Work.Band);
        Assert.Equal(15, ask.Work.Minutes);
    }

    [Fact]
    public void AnInvitationIsAnEvent()
    {
        var ask = FoundAsks.Read(
            """{"ask":"event","quote":"Can we do dinner Thursday at 7?","title":"Dinner with Owen","day":"2026-12-24","time":"19:00"}""",
            "Can we do dinner Thursday at 7?", Wednesday, mailOnly: false);

        Assert.Equal(WorkKind.Event, ask!.Work.Kind);
        Assert.Equal(new TimeOnly(19, 0), ask.Work.At);
    }

    [Theory]
    [InlineData("""{"ask":"none"}""")]
    [InlineData("not json")]
    [InlineData("""{"ask":"task","quote":"x"}""")]
    [InlineData("""{"ask":"chore","title":"Do it"}""")]
    [InlineData(null)]
    public void NoAskOrAReplyThatWontReadOffersNothing(string? reply) =>
        Assert.Null(FoundAsks.Read(reply, "Could you bring the table?", Wednesday, mailOnly: false));

    [Fact]
    public void AnEventWithNoDayIsNotOffered() =>
        Assert.Null(FoundAsks.Read("""{"ask":"event","quote":"dinner sometime?","title":"Dinner"}""",
            "dinner sometime?", Wednesday, mailOnly: false));

    [Fact]
    public void AMailsInvitationIsLeftToTheMailsOwnDateOffer() =>
        Assert.Null(FoundAsks.Read("""{"ask":"event","quote":"Dinner Thursday at 7?","title":"Dinner","day":"2026-12-24","time":"19:00"}""",
            "Dinner Thursday at 7?", Wednesday, mailOnly: true));

    [Fact]
    public void AQuoteTheMessageDoesNotHoldIsLeftOut()
    {
        var ask = FoundAsks.Read("""{"ask":"task","quote":"Bring two tables please","title":"Bring the table"}""",
            "Could you bring the table?", Wednesday, mailOnly: false);

        Assert.NotNull(ask);
        Assert.Null(ask!.Quote);
    }

    [Fact]
    public void AQuoteIsFoundWhateverItsApostrophes()
    {
        var ask = FoundAsks.Read("""{"ask":"task","quote":"Can you grab Robin's coat?","title":"Grab Robin’s coat"}""",
            "Can you grab Robin’s coat?", Wednesday, mailOnly: false);

        Assert.Equal("Can you grab Robin’s coat?", ask!.Quote);
    }

    [Fact]
    public void TheWaitingPageSaysItAsTheBoardDoes()
    {
        var task = new FoundAsk("a1", "t1", "5550142", "Could you bring the folding table on Saturday?",
            new WorkReading(WorkKind.Task, "Bring the folding table", new DateOnly(2026, 12, 26), null, WorkBand.Morning, 15), Now, null);
        var dinner = new FoundAsk("a2", "t2", "5550143", "Can we do dinner Friday at 7?",
            new WorkReading(WorkKind.Event, "Dinner with Owen", new DateOnly(2026, 12, 25), new TimeOnly(19, 0), null, null), Now, false);

        Assert.Equal("Marta asked something of you", AskWords.Headline("Marta Quill"));
        Assert.Equal(
            "“Could you bring the folding table on Saturday?” A task for Saturday morning, 15 minutes. Nothing goes to Foreword unless you add it.",
            AskWords.Detail(task, Wednesday));
        Assert.Equal(
            "“Can we do dinner Friday at 7?” An event on Friday at 7:00 pm. It’s clear on your calendar.",
            AskWords.Detail(dinner, Wednesday));
        Assert.Equal("Add the task", AskWords.Add(task));
        Assert.Equal("Add to the calendar", AskWords.Add(dinner));
    }

    [Fact]
    public void TheCalendarIsSaidAsItWasFound()
    {
        var at = new WorkReading(WorkKind.Event, "Dinner", new DateOnly(2026, 12, 24), null, null, null);

        Assert.EndsWith("An event tomorrow, all day. Something else is already on your calendar that day.",
            AskWords.Detail(new FoundAsk("a", "s", "c", null, at, Now, true), Wednesday));
        Assert.Equal("An event tomorrow, all day. Post couldn’t read your calendar, so the day hasn’t been checked.",
            AskWords.Detail(new FoundAsk("a", "s", "c", null, at, Now, null), Wednesday));
    }

    [Fact]
    public void ATaskWithNoDayOrMinutesStillReads()
    {
        var task = new FoundAsk("a", "s", "c", null, new WorkReading(WorkKind.Task, "Call the school", null, null, null, null), Now, null);

        Assert.Equal("A task with no day. Nothing goes to Foreword unless you add it.", AskWords.Detail(task, Wednesday));
    }

    [Fact]
    public void AFirstNameIsTakenAndANumberIsSaidPlainly()
    {
        Assert.Equal("Owen asked something of you", AskWords.Headline("Owen"));
        Assert.Equal("Someone asked something of you", AskWords.Headline("(555) 010-0142"));
        Assert.Equal("Someone asked something of you", AskWords.Headline(" "));
    }

    [Fact]
    public void EachMessageIsReadOnceAndAnAskWaitsUntilAnswered()
    {
        var book = AskBook.Empty;
        var ask = new FoundAsk(FoundAsks.IdFor("t1"), "t1", "5550142", null,
            new WorkReading(WorkKind.Task, "Bring the table", null, null, null, null), Now, null);

        Assert.True(book.Unread("t1"));
        book = book.Found(ask, Now);
        Assert.False(book.Unread("t1"));
        Assert.Single(book.Waiting);

        book = book.Answered(ask.Id, Now);
        Assert.Empty(book.Waiting);
        Assert.False(book.Unread("t1"));

        var none = AskBook.Empty.ReadNothing("t2", Now);
        Assert.False(none.Unread("t2"));
        Assert.Empty(none.Waiting);
    }

    [Fact]
    public void AnAskLetsGoAfterTwoWeeksOrOnceItsDayHasPassed()
    {
        var old = new FoundAsk("a", "t1", "c", null, new WorkReading(WorkKind.Task, "x", null, null, null, null), Now.AddDays(-15), null);
        var passed = new FoundAsk("b", "t2", "c", null, new WorkReading(WorkKind.Event, "y", new DateOnly(2026, 12, 22), null, null, null), Now, null);
        var fresh = new FoundAsk("c", "t3", "c", null, new WorkReading(WorkKind.Task, "z", null, null, null, null), Now, null);
        var book = AskBook.Empty.Found(old, Now.AddDays(-15)).Found(passed, Now).Found(fresh, Now).ReadNothing("t4", Now.AddDays(-40));

        var pruned = book.Prune(Now);

        Assert.Equal(["c"], pruned.Waiting.Select(ask => ask.Id));
        Assert.False(pruned.Unread("t1"));
        Assert.True(pruned.Unread("t4"));
    }

    [Fact]
    public void TheBookRoundTripsAndAnUnreadableOneIsEmpty()
    {
        var ask = new FoundAsk("a1", "t1", "5550142", "Could you?",
            new WorkReading(WorkKind.Event, "Dinner", new DateOnly(2026, 12, 24), new TimeOnly(19, 0), null, null), Now, false);
        var book = AskBook.Empty.Found(ask, Now).ReadNothing("t2", Now);

        var back = AskBookCodec.Decode(AskBookCodec.Encode(book));

        Assert.Equal(ask, back.Waiting.Single());
        Assert.False(back.Unread("t2"));
        Assert.Empty(AskBookCodec.Decode("{broken").Waiting);
        Assert.Empty(AskBookCodec.Decode(null).Waiting);
    }

    [Fact]
    public void ThePromptCarriesTodayAndWhoWrote()
    {
        var prompt = FoundAsks.Prompt("Marta Quill", "Could you bring the table?", Wednesday);

        Assert.Contains("2026-12-23", prompt, StringComparison.Ordinal);
        Assert.Contains("Marta Quill", prompt, StringComparison.Ordinal);
        Assert.Contains("Could you bring the table?", prompt, StringComparison.Ordinal);
    }

    [Fact]
    public void AtMostAFewAreReadAPass() => Assert.InRange(FoundAsks.MostAPass, 1, 10);
}
