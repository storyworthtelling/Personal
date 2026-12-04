using Constitution.Domain.Recipes;
using Constitution.Domain.Recipes.Screens;
using Constitution.Tests.RecipeScan;
using Xunit;

namespace Constitution.Tests.RecipeLinks;

public class LinkedCardTests
{
    private static readonly RecipeReadPayload Soup = new("Sample Soup", ["1 onion", "4 cups broth"], ["Heat the oil.", "Simmer 10 minutes."]);

    [Fact]
    public void FillingFromAPageFillsTheBoxesAndSaysItWasLinked()
    {
        var entry = new TypedEntry();

        entry.FillFromPage(Soup);

        Assert.Equal("Sample Soup", entry.Title);
        Assert.Equal("1 onion\n4 cups broth", entry.IngredientsText);
        Assert.Equal("Heat the oil.\nSimmer 10 minutes.", entry.StepsText);
        Assert.Equal(ScanOrigin.Linked, entry.Origin);
        Assert.Equal(TypedEntry.ReadHeading, entry.PageHeading);
    }

    [Fact]
    public void ALinkedCardSaysTheWordsAreKeptNotThePage()
    {
        var entry = new TypedEntry();
        entry.FillFromPage(Soup);

        Assert.Equal(TypedEntry.LinkNote, entry.ReadNoteText);
        Assert.DoesNotContain("photo", TypedEntry.LinkNote, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void APhotoCardIsStillScannedAndTypedStillTyped()
    {
        var photo = new TypedEntry();
        photo.Fill(Soup);

        Assert.Equal(ScanOrigin.Scanned, photo.Origin);
        Assert.Equal(TypedEntry.ReadNote, photo.ReadNoteText);
        Assert.Equal(ScanOrigin.Typed, new TypedEntry().Origin);
        Assert.Null(new TypedEntry().ReadNoteText);
    }

    [Fact]
    public void ClearingForgetsWhereTheWordsCameFrom()
    {
        var entry = new TypedEntry();
        entry.FillFromPage(Soup);

        entry.Clear();

        Assert.Equal(ScanOrigin.Typed, entry.Origin);
    }

    [Fact]
    public void RestoringBringsBackWhereTheWordsCameFrom()
    {
        var held = new TypedEntry();
        held.FillFromPage(Soup);
        var entry = new TypedEntry();

        entry.Restore(held);

        Assert.Equal(ScanOrigin.Linked, entry.Origin);
    }

    [Fact]
    public void ALinkedCardIsKeptWithTheNytCookingLabelAndNeverAnAddress()
    {
        Assert.Equal("NYT Cooking", RecipeSource.Linked);
        Assert.False(RecipeSource.LooksLikeAddress(RecipeSource.Linked));

        var draft = ScanConfirmModel.From(Soup, null, ScanOrigin.Linked);
        var keeper = new RecordingKeeper();

        draft.Keep(keeper, new HashSet<RecipeId>());

        Assert.Equal(RecipeSource.Linked, Assert.Single(keeper.Kept).SourceLabel);
    }

    [Fact]
    public void ALinkedDraftNeverTalksAboutAPicture()
    {
        var draft = ScanConfirmModel.From(Soup, null, ScanOrigin.Linked);

        Assert.DoesNotContain("picture", draft.StatusSentence, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("scanned", draft.Label, StringComparison.OrdinalIgnoreCase);
    }
}
