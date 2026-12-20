using Codex.Domain.Post;
using Xunit;

namespace Codex.Tests.Post;

/// <summary>
/// A new letter to anyone (Release 2, the owner's approved board 11): To takes several people as chips, Cc says
/// Nobody until someone is copied, an attachment is a Parcel line, and Send waits for a recipient. Invented addresses.
/// </summary>
public class NewLetterTests
{
    [Theory]
    [InlineData(" Marta@Example.com ", "Marta@Example.com")]
    [InlineData("owen.bright+bake@mail.example.org", "owen.bright+bake@mail.example.org")]
    [InlineData("<juno@example.com>", "juno@example.com")]
    public void AnAddressIsReadAsTyped(string typed, string expected) =>
        Assert.Equal(expected, NewLetter.Address(typed));

    [Theory]
    [InlineData("")]
    [InlineData("marta")]
    [InlineData("marta@example")]
    [InlineData("mar ta@example.com")]
    [InlineData("marta@@example.com")]
    [InlineData("@example.com")]
    public void SomethingThatIsNotAnAddressIsRefused(string typed) =>
        Assert.Null(NewLetter.Address(typed));

    [Fact]
    public void APastedListBecomesSeveralPeople()
    {
        var (added, refused) = NewLetter.Add([], "marta@example.com, owen@example.com; not an address");

        Assert.Equal(["marta@example.com", "owen@example.com"], added);
        Assert.Equal("not an address", refused);
    }

    [Fact]
    public void SomeoneAlreadyOnTheLetterIsNotAddedTwice()
    {
        var (added, refused) = NewLetter.Add(["marta@example.com"], "MARTA@example.com");

        Assert.Equal(["marta@example.com"], added);
        Assert.Null(refused);
    }

    [Fact]
    public void ARemovedPersonGoes() =>
        Assert.Equal(["owen@example.com"], NewLetter.Remove(["marta@example.com", "owen@example.com"], "Marta@example.com"));

    [Fact]
    public void TheWordsAreTheBoards()
    {
        Assert.Equal("A new letter", NewLetter.Heading);
        Assert.Equal("Add someone", NewLetter.AddSomeone);
        Assert.Equal("Nobody", NewLetter.CcLine([]));
        Assert.Equal("Owen Bright", NewLetter.CcLine(["Owen Bright"]));
        Assert.Equal("Parcel: stall-plan.pdf · 180 KB", NewLetter.Parcel("stall-plan.pdf", 180 * 1024));
    }

    [Fact]
    public void ALetterGoesOnlyToSomeone()
    {
        Assert.False(NewLetter.CanSend([]));
        Assert.True(NewLetter.CanSend(["marta@example.com"]));
    }

    [Fact]
    public void ARefusalSaysWhatWasNotAnAddress() =>
        Assert.Equal("“marta” isn’t an email address.", NewLetter.Refusal("marta"));

    [Fact]
    public void TheLogLineCountsAndNamesNobody() =>
        Assert.Equal("MAIL LETTER sent to 3, cc 0, parcels 1, a reply", PostLogLines.LetterSent(3, 0, 1, reply: true));
}
