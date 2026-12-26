using Codex.Domain.Music;
using Xunit;

namespace Codex.Tests.Music;

public class ArtistPhotoBookTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 19, 9, 0, 0, TimeSpan.Zero);

    [Fact]
    public void AnArtistNeverLookedForIsDue() =>
        Assert.True(ArtistPhotoBook.Empty.Due("artist-1.jpg", hasFile: false, Now));

    [Fact]
    public void AnArtistWithAPhotoIsNeverDue() =>
        Assert.False(ArtistPhotoBook.Empty.Due("artist-1.jpg", hasFile: true, Now));

    [Fact]
    public void NothingFoundWaitsAMonthBeforeLookingAgain()
    {
        var book = ArtistPhotoBook.Empty.Missed("artist-1.jpg", Now);

        Assert.False(book.Due("artist-1.jpg", hasFile: false, Now.AddDays(29)));
        Assert.True(book.Due("artist-1.jpg", hasFile: false, Now.AddDays(30)));
    }

    [Fact]
    public void AFoundPhotoWhoseFileWentIsLookedForAgain()
    {
        var book = ArtistPhotoBook.Empty.Kept("artist-1.jpg", ArtistPhotoSource.ArtistSite, Now);

        Assert.True(book.Due("artist-1.jpg", hasFile: false, Now.AddMinutes(1)));
    }

    // A photo kept before the book existed was the owner's own: nothing else wrote that folder.
    [Fact]
    public void APhotoWithNoEntryIsTheOwnersOwn() =>
        Assert.Equal(ArtistPhotoSource.Own, ArtistPhotoBook.Empty.SourceOf("artist-1.jpg", hasFile: true));

    [Fact]
    public void NoFileHasNoSource()
    {
        var book = ArtistPhotoBook.Empty.Kept("artist-1.jpg", ArtistPhotoSource.Tidal, Now);

        Assert.Null(book.SourceOf("artist-1.jpg", hasFile: false));
    }

    [Fact]
    public void TheBookRoundTrips()
    {
        var book = ArtistPhotoBook.Empty
            .Kept("artist-1.jpg", ArtistPhotoSource.Deezer, Now)
            .Missed("artist-2.jpg", Now);

        var back = ArtistPhotoBook.Read(book.Write());

        Assert.Equal(ArtistPhotoSource.Deezer, back.SourceOf("artist-1.jpg", hasFile: true));
        Assert.False(back.Due("artist-2.jpg", hasFile: false, Now.AddDays(1)));
    }

    [Theory]
    [InlineData("")]
    [InlineData("not json")]
    [InlineData("{\"entries\":[{\"file\":3}]}")]
    public void AnUnreadableBookIsEmpty(string text) =>
        Assert.True(ArtistPhotoBook.Read(text).Due("artist-1.jpg", hasFile: false, Now));

    [Theory]
    [InlineData(ArtistPhotoSource.Own, "Your own photo")]
    [InlineData(ArtistPhotoSource.ArtistSite, "Photo from the artist’s own site")]
    [InlineData(ArtistPhotoSource.Tidal, "Photo from TIDAL")]
    [InlineData(ArtistPhotoSource.AppleMusic, "Photo from Apple Music")]
    [InlineData(ArtistPhotoSource.Deezer, "Photo from Deezer")]
    public void ThePageSaysWhereThePhotoCameFrom(ArtistPhotoSource source, string words) =>
        Assert.Equal(words, ArtistWords.PhotoSource(source, looking: false));

    [Fact]
    public void WithNoPhotoThePageSaysWhetherItIsLooking()
    {
        Assert.Equal("Looking for a photo of them", ArtistWords.PhotoSource(null, looking: true));
        Assert.Equal("No photo of them yet", ArtistWords.PhotoSource(null, looking: false));
    }
}
