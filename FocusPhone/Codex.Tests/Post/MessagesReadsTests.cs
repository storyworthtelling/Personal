using Codex.Domain.Post;
using Codex.Domain.Timeline;
using Xunit;

namespace Codex.Tests.Post;

/// <summary>
/// Phase 2, release 1: reading a text in Post, or on Dash, marks it read in Google Messages too, which
/// sends the read receipt by Messages' own settings. A read made while the bridge is down is owed until
/// it lands; a conversation already marked through a message is not asked again.
/// </summary>
public class MessagesReadsTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 12, 15, 0, 0, TimeSpan.Zero);

    private static TimelineItem Bridged(string id, string conversation, int minutesAgo, bool incoming = true) =>
        new(TimelineItemKind.Message, "5550142", Now.AddMinutes(-minutesAgo), "See you at six", incoming, "gm:" + id)
        {
            ExternalConversationId = conversation,
        };

    [Fact]
    public void ASeenThreadIsReadThroughItsNewestMessageInEachConversation()
    {
        var seen = new[]
        {
            Bridged("m1", "c1", 30),
            Bridged("m2", "c1", 10),
            Bridged("m3", "c2", 20),
        };

        var reads = MessagesReads.For(seen);

        Assert.Equal(
            [new MessagesRead("c1", "m2", Now.AddMinutes(-10)), new MessagesRead("c2", "m3", Now.AddMinutes(-20))],
            reads.OrderBy(read => read.ConversationId));
    }

    [Fact]
    public void OnlyBridgeMessagesWithAConversationAreRead()
    {
        var seen = new[]
        {
            new TimelineItem(TimelineItemKind.Message, "5550142", Now, "Hi", true, "sms:41"),
            new TimelineItem(TimelineItemKind.Message, "5550142", Now, "Hi", true, "5550142:1765551600000"),
            new TimelineItem(TimelineItemKind.Message, "5550142", Now, "Hi", true, "gm:m9"),
            new TimelineItem(TimelineItemKind.Email, "a@example.com", Now, "Hi", true, "gm:m8") { ExternalConversationId = "c9" },
        };

        Assert.Empty(MessagesReads.For(seen));
    }

    [Fact]
    public void AConversationWithNothingIncomingIsNotRead()
    {
        Assert.Empty(MessagesReads.For([Bridged("m1", "c1", 5, incoming: false)]));
    }

    [Fact]
    public void TheNewestMessageIsReadEvenWhenItIsTheOwnersOwn()
    {
        var reads = MessagesReads.For([Bridged("m1", "c1", 10), Bridged("m2", "c1", 5, incoming: false)]);

        Assert.Equal("m2", reads.Single().MessageId);
    }

    [Fact]
    public void AReadIsOwedUntilItLands()
    {
        var book = new MessagesReads();
        var read = new MessagesRead("c1", "m1", Now.AddMinutes(-5));

        Assert.True(book.Owe(read, Now));
        Assert.Equal([read], book.Outstanding(Now));

        book.Record(read, MessagesReadOutcome.NotConnected);
        Assert.Equal([read], book.Outstanding(Now));

        book.Record(read, MessagesReadOutcome.Refused);
        Assert.Equal(1, book.Owed.Single().FailedAttempts);

        book.Record(read, MessagesReadOutcome.Marked);
        Assert.Empty(book.Outstanding(Now));
    }

    [Fact]
    public void ALaterReadReplacesAnEarlierOneForTheSameConversation()
    {
        var book = new MessagesReads();
        var earlier = new MessagesRead("c1", "m1", Now.AddMinutes(-10));
        var later = new MessagesRead("c1", "m2", Now.AddMinutes(-5));

        book.Owe(earlier, Now);
        book.Owe(later, Now);
        book.Owe(earlier, Now);

        Assert.Equal([later], book.Outstanding(Now));
    }

    [Fact]
    public void AnEarlierReadLandingLeavesTheLaterOneOwed()
    {
        var book = new MessagesReads();
        var earlier = new MessagesRead("c1", "m1", Now.AddMinutes(-10));
        var later = new MessagesRead("c1", "m2", Now.AddMinutes(-5));
        book.Owe(earlier, Now);
        book.Owe(later, Now);

        book.Record(earlier, MessagesReadOutcome.Marked);

        Assert.Equal([later], book.Outstanding(Now));
    }

    [Fact]
    public void AConversationAlreadyMarkedThroughAMessageIsNotAskedAgain()
    {
        var book = new MessagesReads();
        var read = new MessagesRead("c1", "m1", Now.AddMinutes(-5));
        book.Owe(read, Now);
        book.Record(read, MessagesReadOutcome.Marked);

        Assert.False(book.Owe(read, Now.AddMinutes(1)));
        Assert.False(book.Owe(new MessagesRead("c1", "m0", Now.AddMinutes(-9)), Now.AddMinutes(1)));
        Assert.True(book.Owe(new MessagesRead("c1", "m2", Now.AddMinutes(-1)), Now.AddMinutes(1)));
    }

    [Fact]
    public void AReadIsLetGoAfterAWeek()
    {
        var book = new MessagesReads();
        book.Owe(new MessagesRead("c1", "m1", Now), Now);
        var later = Now + MessagesReads.GiveUpAfter + TimeSpan.FromMinutes(1);

        Assert.Empty(book.Outstanding(later));
        Assert.Equal(1, book.LetGo(later));
        Assert.Empty(book.Owed);
    }

    [Fact]
    public void WhatWasMarkedIsForgottenOnceItIsOld()
    {
        var book = new MessagesReads();
        var read = new MessagesRead("c1", "m1", Now);
        book.Owe(read, Now);
        book.Record(read, MessagesReadOutcome.Marked);

        var later = Now + MessagesReads.RememberMarked + TimeSpan.FromDays(1);
        book.LetGo(later);

        Assert.True(book.Owe(read, later));
    }

    [Fact]
    public void TheBookRoundTrips()
    {
        var book = new MessagesReads();
        var owed = new MessagesRead("c1", "m1", Now.AddMinutes(-5));
        var marked = new MessagesRead("c2", "m7", Now.AddMinutes(-3));
        book.Owe(owed, Now);
        book.Record(owed, MessagesReadOutcome.Refused);
        book.Owe(marked, Now);
        book.Record(marked, MessagesReadOutcome.Marked);

        var read = MessagesReads.Read(book.Write());

        Assert.Equal(book.Owed, read.Owed);
        Assert.False(read.Owe(marked, Now));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("{not json")]
    public void AnUnreadableBookReadsAsEmpty(string? stored)
    {
        Assert.Empty(MessagesReads.Read(stored).Owed);
    }

    [Fact]
    public void TheLineIsCountsOnly()
    {
        Assert.Null(MessagesReads.Line(0, 0, 0, 0));
        Assert.Equal("MESSAGES READS 2 landed, 1 refused, 3 waiting for the bridge", MessagesReads.Line(2, 1, 3, 0));
        Assert.Equal("MESSAGES READS 0 landed, 0 refused, 0 waiting for the bridge, 1 let go after a week",
            MessagesReads.Line(0, 0, 0, 1));
    }
}
