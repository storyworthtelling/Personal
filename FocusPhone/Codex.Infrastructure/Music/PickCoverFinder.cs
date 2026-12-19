using System.Globalization;
using System.Net.Http.Headers;
using System.Text.Json;
using System.Text.Json.Serialization;
using Codex.Domain.Design;
using Codex.Domain.Music;
using Codex.Infrastructure.Podcasts;

namespace Codex.Infrastructure.Music;

/// <summary>What a look for a pick's cover found: the picture's bytes (null when none), how many songs, when it came
/// out, the album a song is from, and one word on how it went (for the log, never the pick's name).
/// <see cref="Answered"/> is false when the source could not be asked at all: that is not "it has no cover".</summary>
public sealed record PickCoverFound(
    byte[]? Picture, int? Songs, DateOnly? Released, string? Album, string Outcome, bool Answered = true);

/// <summary>
/// The cover of something in Discover's pile, which the owner does not have, so there is no file to read it from.
/// An album or a song is looked up in Deezer's public catalogue (keyless, the one Score already asks for tempo and
/// artist photos), and only the same record by the same maker is taken; a show takes its artwork from the podcast
/// directory Score already searches. Every failure is an outcome, never an exception: a pile with no cover still works.
/// </summary>
public sealed class PickCoverFinder(HttpClient httpClient, IPodcastSearch shows)
{
    private const int MaxPictureBytes = 4 * 1024 * 1024;

    private static readonly JsonSerializerOptions SerializerOptions = new() { PropertyNameCaseInsensitive = true };

    public async Task<PickCoverFound> FindAsync(Recommendation pick, CancellationToken cancellationToken)
    {
        try
        {
            return pick.Kind switch
            {
                DiscoveryKind.Podcast => await ShowAsync(pick, cancellationToken),
                DiscoveryKind.Album => await AlbumAsync(pick, cancellationToken),
                _ => await SongAsync(pick, cancellationToken),
            };
        }
        catch (Exception e) when (e is HttpRequestException or JsonException or TaskCanceledException or UriFormatException)
        {
            return new(null, null, null, null, $"failed ({e.GetType().Name})", Answered: false);
        }
    }

    private async Task<PickCoverFound> AlbumAsync(Recommendation pick, CancellationToken cancellationToken)
    {
        var query = Uri.EscapeDataString($"artist:\"{pick.Artist.Trim()}\" album:\"{pick.Title.Trim()}\"");
        var found = await Read<DeezerList<DeezerAlbum>>($"https://api.deezer.com/search/album?q={query}", cancellationToken);
        var match = (found?.Data ?? []).FirstOrDefault(album =>
            FilterMatch.Equals(album.Title, pick.Title) && TrackIdentity.SameArtist(album.Artist?.Name, pick.Artist));
        return match is null
            ? new(null, null, null, null, "no match")
            : await FromAlbumAsync(match.Id, cancellationToken);
    }

    private async Task<PickCoverFound> SongAsync(Recommendation pick, CancellationToken cancellationToken)
    {
        var query = Uri.EscapeDataString($"artist:\"{pick.Artist.Trim()}\" track:\"{pick.Title.Trim()}\"");
        var found = await Read<DeezerList<DeezerTrack>>($"https://api.deezer.com/search?q={query}", cancellationToken);
        var match = (found?.Data ?? []).FirstOrDefault(track =>
            TrackIdentity.SameSong(track.Title, track.Artist?.Name, pick.Title, pick.Artist) && track.Album is not null);
        return match is null
            ? new(null, null, null, null, "no match")
            : await FromAlbumAsync(match.Album!.Id, cancellationToken);
    }

    private async Task<PickCoverFound> FromAlbumAsync(long id, CancellationToken cancellationToken)
    {
        var album = await Read<DeezerAlbum>($"https://api.deezer.com/album/{id.ToString(CultureInfo.InvariantCulture)}", cancellationToken);
        if (album is null)
        {
            return new(null, null, null, null, "no album");
        }

        DateOnly? released = DateOnly.TryParseExact(
            album.ReleaseDate, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date) ? date : null;
        var songs = album.NbTracks > 0 ? album.NbTracks : (int?)null;
        var picture = Uri.TryCreate(album.CoverXl, UriKind.Absolute, out var address)
            ? await PictureAsync(address, cancellationToken)
            : null;
        return new(picture, songs, released, album.Title, picture is null ? "picture unusable" : "found");
    }

    private async Task<PickCoverFound> ShowAsync(Recommendation pick, CancellationToken cancellationToken)
    {
        var found = await shows.SearchAsync(pick.Title.Trim(), cancellationToken);
        var match = found.FirstOrDefault(show => FilterMatch.Equals(show.Title, pick.Title));
        if (match is null)
        {
            return new(null, null, null, null, "no match");
        }

        var picture = Uri.TryCreate(match.ArtworkUrl, UriKind.Absolute, out var address)
            ? await PictureAsync(address, cancellationToken)
            : null;
        return new(picture, null, null, null, picture is null ? "picture unusable" : "found");
    }

    private async Task<byte[]?> PictureAsync(Uri address, CancellationToken cancellationToken)
    {
        using var response = await httpClient.GetAsync(address, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
        var type = response.Content.Headers.ContentType?.MediaType ?? string.Empty;
        if (!response.IsSuccessStatusCode || !type.StartsWith("image/", StringComparison.OrdinalIgnoreCase)
            || type.Contains("svg", StringComparison.OrdinalIgnoreCase)
            || response.Content.Headers.ContentLength > MaxPictureBytes)
        {
            return null;
        }

        await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken);
        using var kept = new MemoryStream();
        var buffer = new byte[81920];
        int read;
        while ((read = await stream.ReadAsync(buffer, cancellationToken)) > 0)
        {
            if (kept.Length + read > MaxPictureBytes)
            {
                return null;
            }

            kept.Write(buffer, 0, read);
        }

        return kept.ToArray();
    }

    private async Task<T?> Read<T>(string url, CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, url);
        request.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
        using var response = await httpClient.SendAsync(request, cancellationToken);
        response.EnsureSuccessStatusCode();
        var json = await response.Content.ReadAsStringAsync(cancellationToken);
        return JsonSerializer.Deserialize<T>(json, SerializerOptions);
    }

    private sealed record DeezerList<T>(List<T>? Data = null);

    private sealed record DeezerArtist(string? Name = null);

    private sealed record DeezerAlbum(
        long Id = 0,
        string? Title = null,
        DeezerArtist? Artist = null,
        [property: JsonPropertyName("cover_xl")] string? CoverXl = null,
        [property: JsonPropertyName("nb_tracks")] int NbTracks = 0,
        [property: JsonPropertyName("release_date")] string? ReleaseDate = null);

    private sealed record DeezerTrack(string? Title = null, DeezerArtist? Artist = null, DeezerAlbum? Album = null);
}
