using Pulp.Domain.Ratings;

namespace Pulp.Tests.Ratings;

/// <summary>
/// A rating Claude guessed (D374) is a rating like any other for the filters, but it says it is a
/// guess wherever it is shown, and an unrated title cannot become a guess.
/// </summary>
public class GuessedRatingTests
{
    [Fact]
    public void ARatingFromASourceIsNotAGuess() =>
        Assert.False(ContentRating.Parse("PG").IsGuess);

    [Fact]
    public void AGuessKeepsItsCodeAndStep()
    {
        var guess = ContentRating.Parse("TV-14").AsGuess();

        Assert.True(guess.IsGuess);
        Assert.Equal("TV-14", guess.Code);
        Assert.Equal(RatingStep.Teen, guess.Step);
        Assert.NotEqual(ContentRating.Parse("TV-14"), guess);
    }

    [Fact]
    public void UnratedStaysUnratedAndIsNeverAGuess()
    {
        var guess = ContentRating.Unrated.AsGuess();

        Assert.Same(ContentRating.Unrated, guess);
        Assert.False(guess.IsGuess);
    }

    [Fact]
    public void TheChipSaysAGuessIsLikely()
    {
        var chip = RatingChip.For(ContentRating.Parse("PG-13").AsGuess());

        Assert.Equal("Likely PG-13", chip.Label);
        Assert.Equal(ChipRole.Reference, chip.Role);
        Assert.False(chip.Outlined);
    }

    [Fact]
    public void TheChipOfASourcedRatingIsItsCode() =>
        Assert.Equal("PG-13", RatingChip.For(ContentRating.Parse("PG-13")).Label);

    [Fact]
    public void TheMostRestrictiveOfSeveralWins()
    {
        var picked = ContentRating.MostRestrictive([ContentRating.Parse("PG"), ContentRating.Parse("R"), ContentRating.Unrated]);

        Assert.Equal("R", picked.Code);
    }

    [Fact]
    public void NothingRatedAmongThemIsUnrated() =>
        Assert.False(ContentRating.MostRestrictive([ContentRating.Unrated]).IsRated);
}
