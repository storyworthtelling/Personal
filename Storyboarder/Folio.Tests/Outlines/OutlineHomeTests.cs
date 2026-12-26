using Folio.Domain.Outlines;

namespace Folio.Tests.Outlines;

/// <summary>Which book or series an outline belongs to: Folio's guess, and the choices behind Change.</summary>
public class OutlineHomeTests
{
    private static readonly Guid Lantern = Guid.NewGuid();
    private static readonly Guid Salt = Guid.NewGuid();
    private static readonly Guid Apprentice = Guid.NewGuid();

    private static readonly OutlineHome NextLantern = OutlineHome.NextInSeries(Lantern, "The Lantern Guild", 3);
    private static readonly OutlineHome NextSalt = OutlineHome.AfterBook(Salt, "The Salt Road");
    private static readonly OutlineHome ThisBook = OutlineHome.ForBook(Apprentice, Lantern, "The Glassmaker’s Apprentice", 2);

    private static readonly IReadOnlyList<OutlineHomeNames> Homes =
    [
        new(NextLantern, ["Wren Aldous", "Corvin Hale", "Ilse Marrow", "Halvard"]),
        new(ThisBook, []),
        new(NextSalt, ["Tamsin Roe", "Halvard"]),
    ];

    [Fact]
    public void AHomeSaysWhatTheOutlineIsFor()
    {
        Assert.Equal("The Lantern Guild, book 3", NextLantern.Label);
        Assert.Equal("Outline for book 3", NextLantern.ForLine);
        Assert.Equal("After The Salt Road, book 2", NextSalt.Label);
        Assert.Equal("Outline for The Glassmaker’s Apprentice", ThisBook.ForLine);
        Assert.Equal("A book of its own", OutlineHome.OnItsOwn.Label);
        Assert.Equal("Outline for a new book", OutlineHome.OnItsOwn.ForLine);
    }

    [Fact]
    public void ItGuessesTheSeriesWhosePeopleItNames()
    {
        var guess = OutlineHomes.Guess("The Ember Charter", "Wren takes the charter to Corvin at Halvard.", Homes);
        Assert.Equal(NextLantern, guess);
    }

    [Fact]
    public void OneSharedNameIsNotEnough() =>
        Assert.Equal(OutlineHome.OnItsOwn, OutlineHomes.Guess("Something else", "A ship leaves Halvard.", Homes));

    [Fact]
    public void AnOutlineTitledAsABookIsThatBooks() =>
        Assert.Equal(ThisBook, OutlineHomes.Guess("The Glassmaker's apprentice", "Nobody is named.", Homes));

    [Fact]
    public void ANameInsideAnotherWordDoesNotCount() =>
        Assert.Equal(OutlineHome.OnItsOwn, OutlineHomes.Guess("X", "The wrens and corvins of Halvardshire.", Homes));

    [Fact]
    public void ChangeOffersEveryHomeAndABookOfItsOwn() =>
        Assert.Equal(["The Lantern Guild, book 3", "The Glassmaker’s Apprentice", "After The Salt Road, book 2", "A book of its own"],
            OutlineHomes.Choices(Homes).Select(home => home.Label));
}
