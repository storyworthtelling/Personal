using System.Net;
using Pulp.Domain.Catalogue;
using Pulp.Domain.Ratings;
using Pulp.Infrastructure.Catalogue;

namespace Pulp.Tests.Infrastructure;

/// <summary>
/// Wikidata's published US film certification (D374), asked of its public SPARQL endpoint by IMDb id
/// (P345) for the MPA rating (P1657), keyless. Shapes are the SPARQL 1.1 JSON results format. Invented ids.
/// </summary>
public class WikidataRatingClientTests
{
    private readonly FakeHttpMessageHandler handler = new();
    private readonly LookupTally tally = new();

    private WikidataRatingClient Client() => new(new HttpClient(handler), tally);

    private static string Results(params string[] labels) =>
        "{\"head\":{\"vars\":[\"ratingLabel\"]},\"results\":{\"bindings\":[" +
        string.Join(",", labels.Select(label => "{\"ratingLabel\":{\"type\":\"literal\",\"xml:lang\":\"en\",\"value\":\"" + label + "\"}}")) +
        "]}}";

    [Fact]
    public async Task TheSparqlEndpointIsAskedByImdbIdWithNoKey()
    {
        handler.EnqueueOk(Results("PG-13"));

        var rating = await Client().GetRatingAsync("tt9900002", CancellationToken.None);

        var request = Assert.Single(handler.Requests);
        Assert.Equal("query.wikidata.org", request.Uri.Host);
        Assert.Equal("/sparql", request.Uri.AbsolutePath);
        var query = request.Query("query");
        Assert.NotNull(query);
        Assert.Contains("wdt:P345 \"tt9900002\"", query);
        Assert.Contains("wdt:P1657", query);
        Assert.True(request.Headers.ContainsKey("User-Agent"));
        Assert.Equal("PG-13", rating.Code);
        Assert.False(rating.IsGuess);
        Assert.Equal(1, tally.Count(LookupSource.Wikidata));
    }

    [Fact]
    public async Task SeveralCertificationsTakeTheMostRestrictive()
    {
        handler.EnqueueOk(Results("PG", "R"));

        var rating = await Client().GetRatingAsync("tt9900002", CancellationToken.None);

        Assert.Equal("R", rating.Code);
    }

    [Theory]
    [InlineData("Rated PG")]
    [InlineData("PG rating")]
    public async Task ALabelWithItsWordsAroundItIsStillRead(string label)
    {
        handler.EnqueueOk(Results(label));

        var rating = await Client().GetRatingAsync("tt9900002", CancellationToken.None);

        Assert.Equal("PG", rating.Code);
    }

    [Theory]
    [InlineData("{\"head\":{\"vars\":[\"ratingLabel\"]},\"results\":{\"bindings\":[]}}")]
    [InlineData("{\"head\":{\"vars\":[\"ratingLabel\"]},\"results\":{\"bindings\":[{\"ratingLabel\":{\"type\":\"literal\",\"value\":\"Approved\"}}]}}")]
    public async Task NoCertificationIsUnrated(string body)
    {
        handler.EnqueueOk(body);

        var rating = await Client().GetRatingAsync("tt9900002", CancellationToken.None);

        Assert.False(rating.IsRated);
    }

    [Theory]
    [InlineData("nm0000001")]
    [InlineData("tt12\" } ; DROP")]
    [InlineData("tt")]
    public async Task AnIdThatIsNotAnImdbTitleIsNeverSent(string id)
    {
        var rating = await Client().GetRatingAsync(id, CancellationToken.None);

        Assert.False(rating.IsRated);
        Assert.Empty(handler.Requests);
    }

    [Fact]
    public async Task ARateLimitIsThrottling()
    {
        handler.Enqueue(HttpStatusCode.TooManyRequests, "Too many requests");

        var thrown = await Assert.ThrowsAsync<CatalogueLookupException>(() => Client().GetRatingAsync("tt9900002", CancellationToken.None));

        Assert.Equal(LookupFailure.Throttled, thrown.Failure);
    }

    [Fact]
    public async Task AnAnswerThatIsNotTheResultsShapeIsMalformed()
    {
        handler.EnqueueOk("<html>maintenance</html>");

        var thrown = await Assert.ThrowsAsync<CatalogueLookupException>(() => Client().GetRatingAsync("tt9900002", CancellationToken.None));

        Assert.Equal(LookupFailure.Malformed, thrown.Failure);
    }
}
