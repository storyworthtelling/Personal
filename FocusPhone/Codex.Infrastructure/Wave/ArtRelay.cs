using Codex.Domain.Music;
using Watch.Domain.Dash;
using Watch.Domain.Wave;

namespace Codex.Infrastructure.Wave;

/// <summary>
/// Which picture Score shrinks for the wrist's small square (A55, P14 C2), by Score's own precedence: for a track, the
/// owner's override for its album, else its own art; for an episode, its show's art on the phone. The head reads and
/// shrinks it (<see cref="ArtFit"/>); one it cannot read or fit is not answered, and the wrist's own wait says so.
/// </summary>
public static class ArtRelay
{
    /// <param name="overrideFor">The owner's picture for an album key (<c>ArtworkOverrides.AlbumKey</c>), or null.</param>
    /// <param name="showArt">The show's picture on the phone for a feed id, or null.</param>
    public static string? PictureFor(ArtAsk ask, WaveLibrary library, Func<string, string?> overrideFor, Func<string, string?> showArt)
    {
        if (library.Track(ask.Id) is { } track)
        {
            return Blank(overrideFor(ArtworkOverrides.AlbumKey(track))) ?? Blank(track.ArtRef);
        }
        return library.Episode(ask.Id) is { } episode ? Blank(showArt(episode.FeedId)) : null;
    }

    /// <summary>The answer to send, or null when the picture would not shrink to one message.</summary>
    public static WaveArt? Answer(ArtAsk ask, byte[]? jpeg) =>
        jpeg is { } shrunk && ArtFit.Fits(shrunk.Length) && PhotoFit.IsJpeg(shrunk) ? new WaveArt(ask.Id, shrunk) : null;

    private static string? Blank(string? path) => string.IsNullOrWhiteSpace(path) ? null : path;
}
