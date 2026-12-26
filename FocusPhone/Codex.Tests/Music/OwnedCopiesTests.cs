using Codex.Domain.Music;
using Xunit;

namespace Codex.Tests.Music;

/// <summary>What Discover plays: the owner's own file when they have the song, never TIDAL's copy of it.</summary>
public class OwnedCopiesTests
{
    private static Track Song(string id, string title, string artist, TrackAvailability from) =>
        new(id, title, artist, "Harbour Light", artist, 1, 1, string.Empty, TimeSpan.FromMinutes(3), Availability: from);

    private static readonly Track Mine = Song("file", "Tidewater", "Mara Lind", TrackAvailability.Local);

    [Fact]
    public void ASongTheOwnerHasPlaysFromTheirFile() =>
        Assert.Equal(["file"], Play([Song("tidal:1", "Tidewater", "Mara Lind, Jo Fell", TrackAvailability.Streaming)], [Mine]));

    [Fact]
    public void AnotherTakeOfItIsNotTheirSong() =>
        Assert.Equal(["tidal:1"], Play([Song("tidal:1", "Tidewater (Live)", "Mara Lind", TrackAvailability.Streaming)], [Mine]));

    [Fact]
    public void ASavedStreamIsNoFile() =>
        Assert.Equal(["tidal:1"], Play(
            [Song("tidal:1", "Tidewater", "Mara Lind", TrackAvailability.Streaming)],
            [Song("tidal:9", "Tidewater", "Mara Lind", TrackAvailability.Streaming)]));

    // One player plays a run, chosen by its first song, so a run is never part file and part stream.
    [Fact]
    public void ARunOnlyPartlyOwnedStaysAsItWas() =>
        Assert.Equal(["tidal:1", "tidal:2"], Play(
            [Song("tidal:1", "Tidewater", "Mara Lind", TrackAvailability.Streaming), Song("tidal:2", "Lanterns", "Mara Lind", TrackAvailability.Streaming)],
            [Mine]));

    private static IEnumerable<string> Play(IReadOnlyList<Track> asked, IReadOnlyList<Track> library) =>
        OwnedCopies.Instead(asked, library).Select(track => track.Id);
}
