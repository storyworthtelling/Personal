using Codex.Domain.Post;
using Xunit;

namespace Codex.Tests.Post;

/// <summary>
/// The Rolodex as the owner's approved mock-up draws it: the people and groups written with in the past year, filed
/// A to Z as ruled cards with a thumb tab on the first card of each letter and when each last wrote, a Most often row
/// over them, and a search that reaches everyone in the book.
/// </summary>
public class RolodexBookTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 18, 9, 0, 0, TimeSpan.Zero);

    private static RolodexEntry Person(string id, string name, params string[] keys) => new(id, name, keys);

    private static Correspondence Wrote(string key, int daysAgo, int pieces = 1) =>
        new(key, Now.AddDays(-daysAgo), pieces);

    [Fact]
    public void OnlyThoseWrittenWithInThePastYearAreFiledWhenNothingIsSearched()
    {
        var page = RolodexBook.Lay(
            [Person("1", "Owen Bright", "5550101"), Person("2", "Lena Hoyt", "lena@example.com"), Person("3", "Dev Marsh", "5550103")],
            [Wrote("5550101", 1), Wrote("lena@example.com", 400)],
            query: "", Now);

        Assert.False(page.Searching);
        Assert.Equal(["Bright, Owen"], page.Cards.Select(card => card.Filed));
    }

    [Fact]
    public void CardsAreFiledBySurnameAToZAndOnlyTheFirstOfEachLetterCarriesATab()
    {
        var page = RolodexBook.Lay(
            [Person("1", "Robin Hale", "a"), Person("2", "Owen Bright", "b"), Person("3", "Lena Hoyt", "c"),
             new RolodexEntry("g", "Hollis family", ["group:g"], IsGroup: true), Person("4", "Coach Dell", "d")],
            [Wrote("a", 1), Wrote("b", 0), Wrote("c", 70), Wrote("group:g", 0), Wrote("d", 1)],
            query: "", Now);

        Assert.Equal(["Bright, Owen", "Dell, Coach", "Hale, Robin", "Hollis family", "Hoyt, Lena"],
            page.Cards.Select(card => card.Filed));
        Assert.Equal(["B", "D", "H", null, null], page.Cards.Select(card => card.Tab));
    }

    [Fact]
    public void APersonsCorrespondenceIsEveryWayToReachThemTogether()
    {
        var page = RolodexBook.Lay(
            [Person("1", "Owen Bright", "5550101", "owen@example.com")],
            [Wrote("5550101", 30, pieces: 2), Wrote("owen@example.com", 3, pieces: 5)],
            query: "", Now);

        var card = Assert.Single(page.Cards);
        Assert.Equal(Now.AddDays(-3), card.Last);
        Assert.Equal(7, card.Pieces);
    }

    [Fact]
    public void MostOftenIsTheFourWrittenWithMostThisYearThenTheMostRecent()
    {
        var page = RolodexBook.Lay(
            [Person("1", "Ann Avery", "a"), Person("2", "Bea Bell", "b"), Person("3", "Cy Cole", "c"),
             Person("4", "Di Dunn", "d"), Person("5", "Ed Eng", "e")],
            [Wrote("a", 1, 2), Wrote("b", 1, 9), Wrote("c", 5, 4), Wrote("d", 2, 4), Wrote("e", 1, 1)],
            query: "", Now);

        Assert.Equal(["2", "4", "3", "1"], page.MostOften.Select(card => card.Id));
    }

    [Fact]
    public void ASearchReachesEveryoneInTheBookAndHidesMostOften()
    {
        var page = RolodexBook.Lay(
            [Person("1", "Owen Bright", "a"), Person("2", "Dev Marsh", "b"),
             new RolodexEntry("g", "Book club", ["group:g"], IsGroup: true, Also: "Dev Marsh, Owen Bright")],
            [Wrote("a", 1)],
            query: " marsh ", Now);

        Assert.True(page.Searching);
        Assert.Empty(page.MostOften);
        Assert.Equal(["Book club", "Marsh, Dev"], page.Cards.Select(card => card.Filed));
        Assert.All(page.Cards, card => Assert.Null(card.Last));
    }

    [Theory]
    [InlineData("Owen Bright", false, "Bright, Owen")]
    [InlineData("Mary Ann van Dyke", false, "Dyke, Mary Ann van")]
    [InlineData("Marta", false, "Marta")]
    [InlineData("Bright, Owen", false, "Bright, Owen")]
    [InlineData("555-0101", false, "555-0101")]
    [InlineData("Hollis family", true, "Hollis family")]
    public void AFiledNameLeadsWithTheSurname(string name, bool isGroup, string filed) =>
        Assert.Equal(filed, RolodexBook.FiledName(name, isGroup));

    [Theory]
    [InlineData("Bright, Owen", "B")]
    [InlineData("émile", "É")]
    [InlineData("555-0101", "#")]
    public void ATabIsTheFirstLetterOrAHashForAnythingElse(string filed, string tab) =>
        Assert.Equal(tab, RolodexBook.TabLetter(filed));

    [Fact]
    public void TabsStepAcrossTheCardsAndComeBackToTheLeft()
    {
        Assert.Equal([0, 1, 2, 3, 0], Enumerable.Range(0, 5).Select(i => RolodexBook.TabSlot(i, slots: 4)));
    }

    [Fact]
    public void AGroupsCorrespondenceIsFoldedUnderItsThreadAndAPersonsUnderTheirAddress()
    {
        var threads = RolodexBook.Threads(
        [
            new("5550101", null, Now.AddDays(-2), 3),
            new("5550101", "gm:42", Now.AddDays(-1), 4),
            new("5550102", "gm:42", Now, 1),
            new("5550101", null, Now.AddDays(-1), 1),
        ]);

        Assert.Equal(
            [new Correspondence("5550101", Now.AddDays(-1), 4), new Correspondence("group:gm:42", Now, 5)],
            threads.OrderBy(thread => thread.ThreadKey, StringComparer.Ordinal));
    }
}
