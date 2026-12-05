using Watch.Domain.Kit;

namespace Watch.Tests.Kit;

/// <summary>
/// The one way the wrist reads a name or a search as words (P14 C4): Dash's Rolodex and Wave's search match alike, lower
/// case, accents off, an apostrophe joining its word, split at anything else that is not a letter or a digit.
/// </summary>
public class SearchWordsTests
{
    [Theory]
    [InlineData("Juniper’s Field", new[] { "junipers", "field" })]
    [InlineData("HARBOR lights.", new[] { "harbor", "lights" })]
    [InlineData("Café Noël", new[] { "cafe", "noel" })]
    [InlineData("Track 42-b", new[] { "track", "42", "b" })]
    [InlineData(" ,. ", new string[0])]
    public void ANameIsItsWords(string text, string[] words)
    {
        Assert.Equal(words, SearchWords.Of(text));
    }

    [Fact]
    public void EveryWordMustBeginOne()
    {
        var name = SearchWords.Of("The Juniper Trio");

        Assert.True(SearchWords.Match(SearchWords.Of("jun tri"), name));
        Assert.False(SearchWords.Match(SearchWords.Of("trio jam"), name));
        Assert.False(SearchWords.Match([], name));
    }
}
