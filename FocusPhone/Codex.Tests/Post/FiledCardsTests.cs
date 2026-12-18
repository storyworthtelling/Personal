using Codex.Domain.Post;
using Codex.Domain.Timeline;
using Xunit;

namespace Codex.Tests.Post;

/// <summary>
/// Filed's results as the owner's approved mock-up draws them: each is the piece itself, stamped with the day it was
/// filed, the sender's initials beside it, a pencilled note on why it matched, and Put back.
/// </summary>
public class FiledCardsTests
{
    private static readonly TimeZoneInfo Zone = TimeZoneInfo.Utc;
    private static readonly DateTimeOffset Now = new(2026, 12, 18, 9, 0, 0, TimeSpan.Zero);

    private static Ghost Mail(bool incoming = true) => new(
        new TimelineItem(TimelineItemKind.Email, "bills@example.com", new(2026, 11, 28, 15, 0, 0, TimeSpan.Zero),
            "Your bill is ready", incoming, "m1") { Subject = "Your November bill" },
        new(2026, 11, 30, 10, 0, 0, TimeSpan.Zero));

    private static Ghost Text() => new(
        new TimelineItem(TimelineItemKind.Message, "5550101", new(2026, 11, 20, 18, 0, 0, TimeSpan.Zero),
            "Can you cover the water bill this month? I’ll square up.", true, "t1"),
        new(2025, 11, 21, 10, 0, 0, TimeSpan.Zero));

    [Fact]
    public void AMailIsALetterHeadedByItsSubjectAndStampedWithTheDayItWasFiled()
    {
        var card = FiledCards.For(Mail(), "Greenway Water", "water bill, late November", Now, Zone);

        Assert.Equal(PieceKind.Letter, card.Kind);
        Assert.Equal("Your November bill", card.Heading);
        Assert.Equal(string.Empty, card.Words);
        Assert.Equal("Greenway Water · Nov 28", card.Signed);
        Assert.Equal("Filed Nov 30", card.Stamp);
        Assert.Equal("Matched: water bill, late November", card.Matched);
    }

    [Fact]
    public void ATextIsAPostcardOfItsWordsAndAnOlderFilingCarriesItsYear()
    {
        var card = FiledCards.For(Text(), "Robin Hollis", null, Now, Zone);

        Assert.Equal(PieceKind.Postcard, card.Kind);
        Assert.Null(card.Heading);
        Assert.Equal("Can you cover the water bill this month? I’ll square up.", card.Words);
        Assert.Equal("Filed Nov 21, 2025", card.Stamp);
        Assert.Equal("Matched what you described", card.Matched);
    }

    [Fact]
    public void TheOwnersOwnPieceIsSignedToWhoItWentTo()
    {
        var card = FiledCards.For(Mail(incoming: false), "Greenway Water", null, Now, Zone);

        Assert.Equal("You to Greenway Water · Nov 28", card.Signed);
    }

    [Theory]
    [InlineData(1, "1 piece found for what you described")]
    [InlineData(3, "3 pieces found for what you described")]
    public void TheHeadingCountsWhatWasFound(int count, string expected)
    {
        Assert.Equal(expected, FiledCards.Heading(count));
    }
}
