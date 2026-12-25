using System.Globalization;
using System.Net.Http.Headers;
using System.Text.Json;
using System.Text.Json.Serialization;
using Codex.Domain.Design;
using Codex.Domain.Music;

namespace Codex.Infrastructure.Music;

/// <summary>What a look for an artist's releases found, and one word on how it went (for the log, never the artist's
/// name). <see cref="Answered"/> is false when Deezer could not be asked at all.</summary>
public sealed record ArtistReleasesFound(IReadOnlyList<ArtistRelease> Releases, string Outcome, bool Answered = true);

/// <summary>
/// An owned artist's releases, from Deezer's public catalogue (keyless, where the pile's covers already come from):
/// the artist found by name, only the same artist taken, then the albums Deezer lists for them with their dates
/// (the Score card's board 2). Every failure is an outcome, never an exception.
/// </summary>
public sealed class ArtistReleaseFinder(HttpClient httpClient)
{
    private static readonly JsonSerializerOptions SerializerOptions = new() { PropertyNameCaseInsensitive = true };

    public async Task<ArtistReleasesFound> FindAsync(string artist, CancellationToken cancellationToken)
    {
        try
        {
            var query = Uri.EscapeDataString(artist.Trim());
            var found = await Read<DeezerList<DeezerArtist>>($"https://api.deezer.com/search/artist?q={query}", cancellationToken);
            // The name alone has to agree, exactly: with no title to check it against, the looser credit match that
            // pairs collaborations would take a tribute act for the artist.
            var match = (found?.Data ?? []).FirstOrDefault(candidate => FilterMatch.Equals(candidate.Name, artist));
            if (match is null)
            {
                return new([], "no match");
            }

            var albums = await Read<DeezerList<DeezerAlbum>>(
                $"https://api.deezer.com/artist/{match.Id.ToString(CultureInfo.InvariantCulture)}/albums?limit=25", cancellationToken);
            var releases = (albums?.Data ?? [])
                .Where(album => !string.IsNullOrWhiteSpace(album.Title))
                .Select(album => DateOnly.TryParseExact(
                    album.ReleaseDate, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var released)
                    ? new ArtistRelease(artist.Trim(), album.Title!.Trim(), released)
                    : null)
                .OfType<ArtistRelease>()
                .ToList();
            return new(releases, "found");
        }
        catch (Exception e) when (e is HttpRequestException or JsonException or TaskCanceledException or UriFormatException)
        {
            return new([], $"failed ({e.GetType().Name})", Answered: false);
        }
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

    private sealed record DeezerArtist(long Id = 0, string? Name = null);

    private sealed record DeezerAlbum(
        long Id = 0,
        string? Title = null,
        [property: JsonPropertyName("release_date")] string? ReleaseDate = null);
}
