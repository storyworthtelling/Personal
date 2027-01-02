using System.Text.Json.Nodes;

namespace Storyworthtelling.Cast;

/// <summary>A song or an episode as a speaker is told of it.</summary>
/// <param name="Address">Where it fetches the sound. Never the same twice in a queue: what is playing is told by it.</param>
/// <param name="From">Where in the file the song begins, when it is only part of one.</param>
/// <param name="Length">How long that part is, or null for the rest of the file.</param>
public sealed record CastSong(string Address, string Title, string? Artist, string? Album, string? Cover, TimeSpan From, TimeSpan? Length)
{
    private const int MusicTrack = 3;
    private const double LoadedBefore = 20; // seconds

    // The type is a guess: a speaker goes by the sound itself, and the song server says what it really is.
    internal JsonObject Item(TimeSpan at)
    {
        var words = new JsonObject { ["metadataType"] = MusicTrack, ["title"] = Title };
        if (!string.IsNullOrWhiteSpace(Artist))
        {
            words["artist"] = Artist;
        }

        if (!string.IsNullOrWhiteSpace(Album))
        {
            words["albumName"] = Album;
        }

        if (Cover is not null)
        {
            words["images"] = new JsonArray(new JsonObject { ["url"] = Cover });
        }

        var item = new JsonObject
        {
            ["media"] = new JsonObject
            {
                ["contentId"] = Address,
                ["contentType"] = "audio/mpeg",
                ["streamType"] = "BUFFERED",
                ["metadata"] = words,
            },
            ["autoplay"] = true,
            ["startTime"] = (From + at).TotalSeconds,
            ["preloadTime"] = LoadedBefore,
        };
        if (Length is { } length)
        {
            item["playbackDuration"] = Math.Max(1, (length - at).TotalSeconds);
        }

        return item;
    }
}
