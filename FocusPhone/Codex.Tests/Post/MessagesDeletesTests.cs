using Codex.Domain.Post;
using Codex.Domain.Timeline;
using Xunit;

namespace Codex.Tests.Post;

/// <summary>
/// Phase 2, release 1: filing or deleting a text in Post deletes it in Google Messages too. Two
/// ways it used to fail without a sound: a delete made while the bridge was down was only hidden
/// here, and a text caught from Messages' notification (no Messages id of its own) was never
/// deleted there at all, then came back as the bridge's copy. <see cref="MessagesDeletes"/> keeps
/// what is owed until it lands, and waits for the bridge's copy of a caught text.
/// </summary>
public class MessagesDeletesTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 12, 15, 0, 0, TimeSpan.Zero);

    private static TimelineItem Caught(string snippet = "See you at six", int minutesAgo = 5) =>
        new(TimelineItemKind.Message, "5550142", Now.AddMinutes(-minutesAgo), snippet, Incoming: true,
            SourceId: $"5550142:{Now.AddMinutes(-minutesAgo).ToUnixTimeMilliseconds()}");

    private static TimelineItem Bridged(string id, string snippet = "See you at six", int minutesAgo = 5) =>
        new(TimelineItemKind.Message, "5550142", Now.AddMinutes(-minutesAgo).AddSeconds(2), snippet, Incoming: true,
            SourceId: "gm:" + id)
        {
            ExternalConversationId = "c1",
        };

    [Fact]
    public void ABridgeMessageIsOwedUntilItsDeleteLands()
    {
        var book = new MessagesDeletes();

        Assert.True(book.Owe("gm:m1", Now));
        Assert.Equal(["m1"], book.Outstanding(Now));

        book.Record("m1", MessagesDeleteOutcome.NotConnected);
        Assert.Equal(["m1"], book.Outstanding(Now));
        Assert.Equal(0, book.Owed.Single().FailedAttempts);

        book.Record("m1", MessagesDeleteOutcome.Refused);
        Assert.Equal(["m1"], book.Outstanding(Now));
        Assert.Equal(1, book.Owed.Single().FailedAttempts);

        book.Record("m1", MessagesDeleteOutcome.Deleted);
        Assert.Empty(book.Outstanding(Now));
    }

    [Fact]
    public void ADeleteWaitsOutItsUndoWindow()
    {
        var book = new MessagesDeletes();
        book.Owe("gm:m1", Now, notBefore: Now.AddSeconds(6));

        Assert.Empty(book.Outstanding(Now));
        Assert.Equal(["m1"], book.Outstanding(Now.AddSeconds(6)));
        Assert.Equal(Now.AddSeconds(6), MessagesDeletes.Read(book.Write()).Owed.Single().NotBeforeUtc);
    }

    [Theory]
    [InlineData("sms:41")]
    [InlineData("5550142:1765551600000")]
    [InlineData("gm:")]
    [InlineData("gm:c1:tmp")]
    public void OnlyAnAddressableBridgeMessageCanBeOwed(string sourceId)
    {
        var book = new MessagesDeletes();

        Assert.False(book.Owe(sourceId, Now));
        Assert.Empty(book.Outstanding(Now));
    }

    [Fact]
    public void OwingTwiceKeepsTheFirstClaimAndItsCount()
    {
        var book = new MessagesDeletes();
        book.Owe("gm:m1", Now.AddDays(-2));
        book.Record("m1", MessagesDeleteOutcome.Refused);

        book.Owe("gm:m1", Now);

        var owed = Assert.Single(book.Owed);
        Assert.Equal(Now.AddDays(-2), owed.OwedSinceUtc);
        Assert.Equal(1, owed.FailedAttempts);
    }

    [Fact]
    public void ADeleteMessagesNeverTakesIsLetGoAfterAMonth()
    {
        var book = new MessagesDeletes();
        book.Owe("gm:old", Now - MessagesDeletes.GiveUpAfter - TimeSpan.FromMinutes(1));
        book.Owe("gm:new", Now);

        Assert.Equal(["new"], book.Outstanding(Now));
        Assert.Equal(1, book.LetGo(Now));
        Assert.Equal(["new"], book.Owed.Select(owed => owed.MessageId));
    }

    [Fact]
    public void ACaughtTextWaitsForTheBridgesCopyWhichIsThenOwed()
    {
        var book = new MessagesDeletes();
        Assert.True(book.Await(Caught(), Now));

        var claimed = book.Claim([Bridged("m9"), Bridged("m10", "Something else")], Now);

        Assert.Equal(["gm:m9"], claimed.Select(item => item.SourceId));
        Assert.Equal(["m9"], book.Outstanding(Now));
        Assert.Empty(book.Awaited);
    }

    [Fact]
    public void OneCaughtTextClaimsOneCopy()
    {
        var book = new MessagesDeletes();
        book.Await(Caught(), Now);

        book.Claim([Bridged("m9")], Now);
        var second = book.Claim([Bridged("m11")], Now);

        Assert.Empty(second);
        Assert.Equal(["m9"], book.Outstanding(Now));
    }

    [Fact]
    public void ACopyFromAnotherTimeOrDirectionIsNotClaimed()
    {
        var book = new MessagesDeletes();
        book.Await(Caught(minutesAgo: 30), Now);

        var mine = Bridged("m9", minutesAgo: 30) with { Incoming = false };
        var claimed = book.Claim([Bridged("m8", minutesAgo: 5), mine], Now);

        Assert.Empty(claimed);
        Assert.Single(book.Awaited);
    }

    [Theory]
    [InlineData("sms:41")]
    [InlineData("gm:m1")]
    [InlineData("note:1")]
    public void OnlyACaughtTextWaitsForATwin(string sourceId)
    {
        var book = new MessagesDeletes();

        Assert.False(book.Await(Caught() with { SourceId = sourceId }, Now));
        Assert.False(book.Await(Caught() with { Kind = TimelineItemKind.Call }, Now));
        Assert.Empty(book.Awaited);
    }

    [Fact]
    public void ATwinThatNeverArrivesIsForgottenAfterAWeek()
    {
        var book = new MessagesDeletes();
        book.Await(Caught(), Now - MessagesDeletes.TwinWait - TimeSpan.FromMinutes(1));

        var claimed = book.Claim([Bridged("m9")], Now);

        Assert.Empty(claimed);
        Assert.Empty(book.Awaited);
    }

    [Fact]
    public void TakingAFilingBackWithdrawsWhatItOwed()
    {
        var book = new MessagesDeletes();
        var caught = Caught();
        book.Owe("gm:m1", Now);
        book.Await(caught, Now);

        book.Withdraw("gm:m1");
        book.Withdraw(caught.SourceId);

        Assert.Empty(book.Owed);
        Assert.Empty(book.Awaited);
    }

    [Fact]
    public void TheBookRoundTripsAndAnUnreadableOneIsEmpty()
    {
        var book = new MessagesDeletes();
        book.Owe("gm:m1", Now);
        book.Record("m1", MessagesDeleteOutcome.Refused);
        var group = Caught() with { GroupId = MessagingNoticeMapper.GroupPrefix + "g1" };
        book.Await(group, Now);

        var read = MessagesDeletes.Read(book.Write());

        Assert.Equal(book.Owed, read.Owed);
        var awaited = Assert.Single(read.Awaited);
        Assert.Equal(group.SourceId, awaited.Copy.SourceId);
        Assert.Equal(group.Snippet, awaited.Copy.Snippet);
        Assert.Equal(group.ContactKey, awaited.Copy.ContactKey);
        Assert.Equal(group.TimestampUtc, awaited.Copy.TimestampUtc);
        Assert.True(awaited.Copy.Incoming);
        Assert.True(awaited.Copy.IsGroup);

        Assert.Empty(MessagesDeletes.Read("not json").Owed);
        Assert.Empty(MessagesDeletes.Read(null).Awaited);
    }

    [Fact]
    public void TheLineCountsAndNamesNoMessage()
    {
        var line = MessagesDeletes.Line(landed: 2, refused: 1, waiting: 3, letGo: 0);

        Assert.Equal("MESSAGES DELETES 2 landed, 1 refused, 3 waiting for the bridge", line);
        Assert.Null(MessagesDeletes.Line(0, 0, 0, 0));
        Assert.EndsWith(", 1 let go after a month", MessagesDeletes.Line(0, 0, 0, 1));
    }
}
