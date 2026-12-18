using Pulp.Domain.Catalogue;
using Pulp.Domain.Core;
using Pulp.Domain.Ratings;
using Pulp.Infrastructure.Catalogue;

namespace Pulp.Tests.Infrastructure;

/// <summary>
/// D374: a title's rating is Wikidata's published US certification when it has one, else Claude's
/// guess, marked as one; nothing found is unrated, which hides the title from a child (D128).
/// </summary>
public class RatingLookupTests
{
    private readonly FakePublished published = new();
    private readonly FakeGuesser guesser = new();

    private RatingLookup Lookup() => new(published, guesser);

    private static CatalogueTitle Title(TitleKind kind = TitleKind.Film, string? imdb = "tt9900002") => new()
    {
        Id = new TitleId("example-1"),
        Kind = kind,
        Name = "Harbour of Small Hours",
        ImdbId = imdb,
        Year = 2023,
    };

    [Fact]
    public async Task APublishedRatingWinsAndNothingIsGuessed()
    {
        published.Answer = ContentRating.Parse("PG");

        var rated = await Lookup().RateAsync(Title(), CancellationToken.None);

        Assert.Equal("PG", rated.Rating.Code);
        Assert.False(rated.Rating.IsGuess);
        Assert.Equal(RatingRoute.Published, rated.Route);
        Assert.Empty(guesser.Asked);
    }

    [Fact]
    public async Task NoPublishedRatingIsGuessed()
    {
        guesser.Answer = ContentRating.Parse("PG-13").AsGuess();

        var rated = await Lookup().RateAsync(Title(), CancellationToken.None);

        Assert.True(rated.Rating.IsGuess);
        Assert.Equal(RatingRoute.Guessed, rated.Route);
        Assert.Equal(new RatingQuestion("Harbour of Small Hours", 2023, TitleKind.Film), Assert.Single(guesser.Asked));
    }

    [Fact]
    public async Task AShowIsGuessedWithoutAskingWikidata()
    {
        guesser.Answer = ContentRating.Parse("TV-PG").AsGuess();

        var rated = await Lookup().RateAsync(Title(TitleKind.Show), CancellationToken.None);

        Assert.Equal(0, published.Calls);
        Assert.Equal("TV-PG", rated.Rating.Code);
    }

    [Fact]
    public async Task AFilmWithNoImdbIdIsGuessed()
    {
        guesser.Answer = ContentRating.Parse("G").AsGuess();

        var rated = await Lookup().RateAsync(Title(imdb: null), CancellationToken.None);

        Assert.Equal(0, published.Calls);
        Assert.Equal("G", rated.Rating.Code);
    }

    [Fact]
    public async Task AFailedWikidataLookupStillGuessesAndSaysWhy()
    {
        published.Failure = new CatalogueLookupException(LookupSource.Wikidata, LookupFailure.Throttled, 429, "slow down");
        guesser.Answer = ContentRating.Parse("R").AsGuess();

        var rated = await Lookup().RateAsync(Title(), CancellationToken.None);

        Assert.Equal("R", rated.Rating.Code);
        Assert.Equal(LookupFailure.Throttled, rated.PublishedFailure);
    }

    [Fact]
    public async Task NothingFoundIsUnrated()
    {
        var rated = await Lookup().RateAsync(Title(), CancellationToken.None);

        Assert.False(rated.Rating.IsRated);
        Assert.Equal(RatingRoute.None, rated.Route);
    }

    private sealed class FakePublished : IPublishedRatings
    {
        public ContentRating Answer { get; set; } = ContentRating.Unrated;

        public CatalogueLookupException? Failure { get; set; }

        public int Calls { get; private set; }

        public Task<ContentRating> GetRatingAsync(string imdbId, CancellationToken cancellationToken)
        {
            Calls++;
            return Failure is null ? Task.FromResult(Answer) : Task.FromException<ContentRating>(Failure);
        }
    }

    private sealed class FakeGuesser : IRatingGuesser
    {
        public ContentRating Answer { get; set; } = ContentRating.Unrated;

        public List<RatingQuestion> Asked { get; } = [];

        public Task<RatingGuess> GuessAsync(RatingQuestion question, CancellationToken cancellationToken)
        {
            Asked.Add(question);
            return Task.FromResult(new RatingGuess(Answer, Answer.IsRated ? RatingGuessOutcome.Guessed : RatingGuessOutcome.NoIdea));
        }
    }
}
