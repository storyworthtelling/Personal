using Codex.Domain.Music;
using Xunit;

namespace Codex.Tests.Music;

/// <summary>Songs saved from TIDAL are found again on Apple Music, and never as a different recording.</summary>
public class StreamMoveTests
{
    private static Track Song(string id, string title, string artist = "Mara Lind", string album = "Low Tide", int seconds = 214) =>
        new(id, title, artist, album, artist, 0, 0, string.Empty, TimeSpan.FromSeconds(seconds), Availability: TrackAvailability.Streaming);

    [Fact]
    public void TheSameRecordingOnTheSameAlbumIsPreferred()
    {
        var saved = Song("tidal:1", "Harbour Light");

        var match = StreamMove.Match(saved,
        [
            Song("apple:1", "Harbour Light", album: "Hits of the Year"),
            Song("apple:2", "Harbour Light", seconds: 216),
        ]);

        Assert.Equal("apple:2", match!.Id);
    }

    [Fact]
    public void ADifferentRecordingIsntIt()
    {
        var saved = Song("tidal:1", "Harbour Light");

        Assert.Null(StreamMove.Match(saved,
        [
            Song("apple:1", "Harbour Light (Live)", seconds: 301),
            Song("apple:2", "Harbour Light", artist: "The Quiet Band"),
            Song("apple:3", "Harbour"),
        ]));
        Assert.Null(StreamMove.Match(saved, []));
    }

    [Fact]
    public void AListKeepsItsOrderUnderTheNewNames()
    {
        var move = StreamMove.Empty.Found("tidal:1", "apple:9").LetGo("tidal:2");

        Assert.Equal(["drive-a", "apple:9", "tidal:2", "tidal:3"], move.Rename(["drive-a", "tidal:1", "tidal:2", "tidal:3"]));
        Assert.False(move.Waits("tidal:1"));
        Assert.False(move.Waits("tidal:2"));
        Assert.True(move.Waits("tidal:3"));
        Assert.Null(move.NewIdOf("tidal:2"));
        Assert.True(move.TakeBack("tidal:2").Waits("tidal:2"));
    }

    [Fact]
    public void ItIsReadBackAsItWasWritten()
    {
        var move = StreamMove.Read(StreamMove.Empty.Found("tidal:1", "apple:9").LetGo("tidal:2").Write());

        Assert.Equal("apple:9", move.NewIdOf("tidal:1"));
        Assert.False(move.Waits("tidal:2"));
        Assert.True(StreamMove.Read("{oops").Waits("tidal:1"));
        Assert.True(StreamMove.Read(null).Waits("tidal:1"));
    }
}
