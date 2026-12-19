using Codex.Domain.Post;
using Xunit;

namespace Codex.Tests.Post;

/// <summary>
/// The Rolodex card as the owner's approved mock-up draws it: the filed name under its letter's tab, when they last
/// wrote with the way into the correspondence, then every number with its kind, every address, the groups they are in
/// and their birthday, and the ways to reach them.
/// </summary>
public class RolodexCardFaceTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 18, 15, 0, 0, TimeSpan.Zero);

    private static RolodexCardFace Face(
        IReadOnlyList<ContactNumber>? numbers = null,
        IReadOnlyList<string>? emails = null,
        string? birthday = null,
        IReadOnlyList<RolodexGroup>? groups = null,
        IReadOnlyList<Correspondence>? threads = null) =>
        RolodexCardFaces.For(
            "Robin Hale",
            numbers ?? [new ContactNumber("(555) 010-4417", false, RolodexNumbers.MobileType)],
            emails ?? ["robin@example.com"],
            birthday,
            groups ?? [],
            threads ?? [],
            Now,
            TimeZoneInfo.Utc);

    [Fact]
    public void TheCardIsFiledBySurnameUnderItsLettersTab()
    {
        var face = Face();

        Assert.Equal("Hale, Robin", face.Filed);
        Assert.Equal("H", face.Tab);
    }

    [Fact]
    public void EachNumberSaysWhatKindItIsAndThePrimaryComesFirst()
    {
        var face = Face(numbers:
        [
            new ContactNumber("(555) 010-4482", false, 1),
            new ContactNumber("(555) 010-4417", false, RolodexNumbers.MobileType),
            new ContactNumber("(555) 010-4499", false, 3),
            new ContactNumber("(555) 010-4400", false, 0),
        ]);

        Assert.Equal(
            ["(555) 010-4417 · mobile", "(555) 010-4482 · home", "(555) 010-4499 · work", "(555) 010-4400"],
            face.Lines.Where(line => line.Kind == CardLineKind.Phone).Select(line => line.Words));
    }

    [Fact]
    public void ANumberListedTwiceIsShownOnce()
    {
        var face = Face(numbers:
        [
            new ContactNumber("(555) 010-4417", false, 0),
            new ContactNumber("(555) 010-4417", true, RolodexNumbers.MobileType),
        ]);

        Assert.Equal(["(555) 010-4417 · mobile"], face.Lines.Where(line => line.Kind == CardLineKind.Phone).Select(line => line.Words));
    }

    [Fact]
    public void TheLinesRunNumbersThenAddressesThenGroupsThenTheBirthday()
    {
        var face = Face(
            birthday: "1990-03-03",
            groups: [new RolodexGroup("group:g", "Hollis family", "Robin Hale, Owen Bright", ["5550104417", "5550100101"])]);

        Assert.Equal(
            [CardLineKind.Phone, CardLineKind.Email, CardLineKind.Groups, CardLineKind.Birthday],
            face.Lines.Select(line => line.Kind));
        Assert.Equal("robin@example.com", face.Lines[1].Words);
        Assert.Equal("Birthday March 3", face.Lines[3].Words);
    }

    [Fact]
    public void TheGroupsAreThoseWithAnyOfTheirAddressesAmongTheMembers()
    {
        var face = Face(groups:
        [
            new RolodexGroup("group:a", "Hollis family", "", ["5550104417"]),
            new RolodexGroup("group:b", "Book club", "", ["robin@example.com"]),
            new RolodexGroup("group:c", "Coaches", "", ["5550109999"]),
        ]);

        var groups = Assert.Single(face.Lines, line => line.Kind == CardLineKind.Groups);
        Assert.Equal("Groups: Hollis family, Book club", groups.Words);
        Assert.Equal(["group:a", "group:b"], groups.Groups.Select(group => group.ThreadKey));
    }

    [Fact]
    public void NoGroupsAndNoBirthdayDrawNoLine()
    {
        var face = Face();

        Assert.DoesNotContain(face.Lines, line => line.Kind is CardLineKind.Groups or CardLineKind.Birthday);
    }

    [Theory]
    [InlineData("--03-03", "Birthday March 3")]
    [InlineData("1984-11-30", "Birthday November 30")]
    [InlineData("1984-11-30T00:00:00", "Birthday November 30")]
    [InlineData("March third", null)]
    [InlineData("--02-30", null)]
    [InlineData("", null)]
    public void ABirthdayIsReadAsTheContactsAppWritesItAndShownWithoutItsYear(string stored, string? said) =>
        Assert.Equal(said, RolodexCardFaces.Birthday(stored));

    [Fact]
    public void TheLastWordIsTheNewestOfAnyOfTheirAddressesAndOpensThatCorrespondence()
    {
        var face = Face(threads:
        [
            new Correspondence("robin@example.com", Now.AddDays(-5), 2),
            new Correspondence("5550104417", Now.AddDays(-1), 4),
            new Correspondence("5550109999", Now, 9),
        ]);

        Assert.Equal("Last wrote yesterday", face.Wrote);
        Assert.Equal("5550104417", face.OpenThread);
    }

    [Fact]
    public void WithNothingThisYearThereIsNoCorrespondenceToOpen()
    {
        var face = Face();

        Assert.Equal("Nothing this year", face.Wrote);
        Assert.Null(face.OpenThread);
    }

    [Fact]
    public void ANumberCanBeCalledAndTextedAndAnAddressEmailed()
    {
        Assert.Equal([CardReach.Call, CardReach.Text, CardReach.Email], Face().Reach);
        Assert.Equal([CardReach.Email], Face(numbers: []).Reach);
        Assert.Equal([CardReach.Call, CardReach.Text], Face(emails: []).Reach);
    }

    [Theory]
    [InlineData(1, "home")]
    [InlineData(2, "mobile")]
    [InlineData(3, "work")]
    [InlineData(4, "work fax")]
    [InlineData(5, "home fax")]
    [InlineData(6, "pager")]
    [InlineData(7, "other")]
    [InlineData(12, "main")]
    [InlineData(17, "work mobile")]
    [InlineData(0, null)]
    [InlineData(99, null)]
    public void AKindIsAndroidsPhoneTypeInWords(int type, string? words) =>
        Assert.Equal(words, RolodexCardFaces.Kind(type));
}
