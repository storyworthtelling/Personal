using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using Codex.Domain.Design;
using Codex.Domain.Music;

namespace Codex.Infrastructure.Music;

/// <summary>An album as Deezer's public catalogue has it: its cover's address and its songs' titles in order.</summary>
public sealed record DeezerAlbumFound(string? CoverUrl, IReadOnlyList<string> Songs);

/// <summary>
/// One album's cover and running order from Deezer's public catalogue (keyless, the one Score already asks for tempos and
/// covers), for a service that gives neither. Only the same record by the same artist; null when it has none or can't be asked.
/// </summary>
public sealed class DeezerAlbumFinder(HttpClient httpClient)
{
    private static readonly JsonSerializerOptions Json = new() { PropertyNameCaseInsensitive = true };

    public async Task<DeezerAlbumFound?> FindAsync(string artist, string album, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(artist) || string.IsNullOrWhiteSpace(album))
        {
            return null;
        }

        try
        {
            var query = Uri.EscapeDataString($"artist:\"{artist.Trim()}\" album:\"{album.Trim()}\"");
            var found = await ReadAsync<Listing<Album>>($"https://api.deezer.com/search/album?q={query}", cancellationToken);
            var match = (found?.Data ?? []).FirstOrDefault(entry =>
                FilterMatch.Equals(entry.Title, album) && TrackIdentity.SameArtist(entry.Artist?.Name, artist));
            if (match is null)
            {
                return null;
            }

            var whole = await ReadAsync<Album>(
                $"https://api.deezer.com/album/{match.Id.ToString(CultureInfo.InvariantCulture)}", cancellationToken);
            return whole is null ? null
                : new(whole.CoverXl ?? match.CoverXl, [.. (whole.Tracks?.Data ?? []).Select(song => song.Title ?? string.Empty)]);
        }
        catch (Exception e) when (e is HttpRequestException or JsonException
            || (e is TaskCanceledException && !cancellationToken.IsCancellationRequested))
        {
            return null;
        }
    }

    private async Task<T?> ReadAsync<T>(string address, CancellationToken cancellationToken) =>
        JsonSerializer.Deserialize<T>(await httpClient.GetStringAsync(address, cancellationToken), Json);

    private sealed record Listing<T>(List<T>? Data);

    private sealed record Album(
        long Id, string? Title, [property: JsonPropertyName("cover_xl")] string? CoverXl, Named? Artist, Listing<Song>? Tracks);

    private sealed record Named(string? Name);

    private sealed record Song(string? Title);
}
