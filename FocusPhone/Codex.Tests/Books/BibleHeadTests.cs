using Codex.Domain.Books;
using Xunit;

namespace Codex.Tests.Books;

public sealed class BibleHeadTests
{
    private static int Book(string name) => BibleCanon.Books.ToList().FindIndex(book => book.Name == name);

    [Theory]
    [InlineData("1 KINGS 17:22", "1 Kings", 17, 22)]
    [InlineData("519 1 KINGS 18:37", "1 Kings", 18, 37)]
    [InlineData("PSALM 130:7 926", "Psalms", 130, 7)]
    [InlineData("AMOS L:9", "Amos", 1, 9)]
    [InlineData("Genesis 3:14–4:2", "Genesis", 3, 14)]
    [InlineData("SONG OF SONGS 2:1", "Song of Solomon", 2, 1)]
    [InlineData("REVELATI0N 21:3", "Revelation", 21, 3)]
    [InlineData("JUDE 5", "Jude", 1, 5)]
    [InlineData("MARK 7", "Mark", 7, null)]
    [InlineData("INTRODUCTION: AMOS", "Amos", null, null)]
    [InlineData("1402 INTRODUCTION TO AMOS", "Amos", null, null)]
    [InlineData("Amos", "Amos", null, null)]
    public void TheHeadSaysWhatIsOnThePage(string text, string book, int? chapter, int? verse) =>
        Assert.Equal(new BibleHead(Book(book), chapter, verse), BibleHead.Read(text));

    [Theory]
    [InlineData("THE HARBOR WINTER 214")]
    [InlineData("Mark the boats 12")]
    [InlineData("Mara wrote to Amos 1:9")]
    [InlineData("AMOS 14:3")]
    [InlineData("1 KINGS 17:99")]
    [InlineData("")]
    public void AnythingElseIsNoPlaceInTheBible(string text) => Assert.Null(BibleHead.Read(text));

    [Fact]
    public void TheCanonIsWhole()
    {
        Assert.Equal(66, BibleCanon.Books.Count);
        Assert.Equal(1189, BibleCanon.Books.Sum(book => book.Verses.Count));
        Assert.Equal(31102, BibleCanon.Books.Sum(book => book.Verses.Sum()));
        Assert.Equal("Psalm 23", BibleCanon.Books[18].Chapter(23));
        Assert.Equal("Jude", BibleCanon.Books[64].Chapter(1));
    }
}
