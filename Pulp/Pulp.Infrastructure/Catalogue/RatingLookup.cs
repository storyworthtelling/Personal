using Pulp.Domain.Catalogue;
using Pulp.Domain.Core;
using Pulp.Domain.Ratings;

namespace Pulp.Infrastructure.Catalogue;

/// <summary>Where a title's rating came from, for the diagnostics line.</summary>
public enum RatingRoute
{
    Published,
    Guessed,
    None,
}

/// <summary>
/// A rating and how it was found: <see cref="PublishedFailure"/> is set when Wikidata could not be
/// asked or answered badly, and <see cref="GuessOutcome"/> when Claude was asked.
/// </summary>
public sealed record RatedTitle(ContentRating Rating, RatingRoute Route, LookupFailure? PublishedFailure, RatingGuessOutcome? GuessOutcome);

/// <summary>
/// D374, the owner's ruling: a title's rating is its published US certification from Wikidata when a
/// film has one, else Claude's guess, marked as one. Wikidata holds the MPA film rating only, so a show,
/// or a film with no IMDb id, goes straight to the guess. Nothing found is unrated (D128). The parent's
/// allow and block still win over any rating (ChildFilter).
/// </summary>
public sealed class RatingLookup
{
    private readonly IPublishedRatings published;
    private readonly IRatingGuesser guesser;

    public RatingLookup(IPublishedRatings published, IRatingGuesser guesser)
    {
        ArgumentNullException.ThrowIfNull(published);
        ArgumentNullException.ThrowIfNull(guesser);
        this.published = published;
        this.guesser = guesser;
    }

    public async Task<RatedTitle> RateAsync(CatalogueTitle title, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(title);
        LookupFailure? failure = null;
        if (title.Kind == TitleKind.Film && !string.IsNullOrWhiteSpace(title.ImdbId))
        {
            try
            {
                var rating = await published.GetRatingAsync(title.ImdbId, cancellationToken);
                if (rating.IsRated)
                {
                    return new RatedTitle(rating, RatingRoute.Published, null, null);
                }
            }
            catch (CatalogueLookupException exception)
            {
                failure = exception.Failure;
            }
        }

        var guess = await guesser.GuessAsync(new RatingQuestion(title.Name, title.Year, title.Kind), cancellationToken);
        return guess.Rating.IsRated
            ? new RatedTitle(guess.Rating, RatingRoute.Guessed, failure, guess.Outcome)
            : new RatedTitle(ContentRating.Unrated, RatingRoute.None, failure, guess.Outcome);
    }
}
