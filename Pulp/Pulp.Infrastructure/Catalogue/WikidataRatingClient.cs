using System.Text.RegularExpressions;
using Pulp.Domain.Catalogue;
using Pulp.Domain.Ratings;

namespace Pulp.Infrastructure.Catalogue;

/// <summary>Where a title's published US certification is read from, by IMDb id (D374).</summary>
public interface IPublishedRatings
{
    Task<ContentRating> GetRatingAsync(string imdbId, CancellationToken cancellationToken);
}

/// <summary>
/// The published rating source since OMDb's key was retired (D374): Wikidata's public SPARQL endpoint,
/// keyless, asked for the film whose IMDb id (P345) is given and its MPA film rating (P1657), with the
/// rating's English label. Read for the certification and nothing else (D207; guarded by
/// <c>WikidataReadsTheRatingOnlyTests</c>). Several certifications take the most restrictive; none, or
/// one Pulp does not know, is unrated. Wikidata asks every client to name itself in its User-Agent;
/// this one names the app, never the household.
/// </summary>
public sealed class WikidataRatingClient : IPublishedRatings
{
    private static readonly Uri Endpoint = new("https://query.wikidata.org/sparql");

    private static readonly Dictionary<string, string> Headers = new()
    {
        ["User-Agent"] = "Pulp/1.0 (a household app)", // not copy: a wire header
        ["Accept"] = "application/sparql-results+json", // not copy: a wire header
    };

    // An IMDb title id is "tt" and digits; anything else is refused before it can reach the query text.
    private static readonly Regex ImdbTitle = new(@"^tt\d{4,10}$", RegexOptions.CultureInvariant);

    private readonly ProviderHttp http;

    public WikidataRatingClient(HttpClient httpClient, ILookupCounter? counter = null)
    {
        http = new ProviderHttp(httpClient, LookupSource.Wikidata, credentialId: null, counter, healthSink: null);
    }

    public async Task<ContentRating> GetRatingAsync(string imdbId, CancellationToken cancellationToken)
    {
        var id = imdbId?.Trim() ?? string.Empty;
        if (!ImdbTitle.IsMatch(id))
        {
            return ContentRating.Unrated;
        }

        var query =
            "SELECT ?ratingLabel WHERE { ?title wdt:P345 \"" + id + "\" . ?title wdt:P1657 ?rating . " +
            "SERVICE wikibase:label { bd:serviceParam wikibase:language \"en\" . } }"; // not copy: a SPARQL query
        var what = "a rating lookup";
        var response = await http.GetAsync(
            new Uri(Endpoint + "?format=json&query=" + Uri.EscapeDataString(query)),
            Headers, what, cancellationToken);

        using var document = http.Parse(response, what);
        var bindings = document.RootElement.Child("results").Child("bindings");
        if (bindings.ValueKind != System.Text.Json.JsonValueKind.Array)
        {
            throw http.Malformed(what, "no results.bindings list");
        }

        return ContentRating.MostRestrictive(bindings.Items()
            .Select(binding => ContentRating.Parse(Bare(binding.Child("ratingLabel").Text("value")))));
    }

    // A label may carry its own words around the code ("Rated PG", "PG rating"); only the code is kept.
    private static string? Bare(string? label)
    {
        if (label is null)
        {
            return null;
        }

        var bare = label.Trim();
        if (bare.StartsWith("Rated ", StringComparison.OrdinalIgnoreCase))
        {
            bare = bare["Rated ".Length..];
        }

        if (bare.EndsWith(" rating", StringComparison.OrdinalIgnoreCase))
        {
            bare = bare[..^" rating".Length];
        }

        return bare;
    }
}
