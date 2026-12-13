namespace Constitution.Tests.RecipeScan;

/// <summary>
/// Phase 2, release 1: the head's half of reading recipe photos better, read by its source because the Android head has no test project.
/// A page is turned upright by its EXIF orientation before the EXIF is lost in re-encoding (a sideways page read as garble), it is cut by
/// <c>RecipePagePieces</c>, and the read asks the careful model tier.
/// </summary>
public class RecipePageScalerGuardTests
{
    private static string Head(string relative) =>
        File.ReadAllText(Path.Combine(ConstitutionSource.Root(), relative.Replace('/', Path.DirectorySeparatorChar)));

    [Fact]
    public void ThePageIsTurnedUprightAndCutIntoPieces()
    {
        var scaler = Head("Constitution.Android/MealsTab/RecipePageScaler.cs");

        Assert.Contains("TagOrientation", scaler, StringComparison.Ordinal);
        Assert.Contains("RecipePagePieces.Plan(", scaler, StringComparison.Ordinal);
    }

    [Fact]
    public void TheScanReadsThroughThePageScalerNotTheMealPhotos()
    {
        var area = Head("Constitution.Android/MealsArea.cs");

        Assert.Contains("RecipePageScaler.Read(", area, StringComparison.Ordinal);
    }

    [Fact]
    public void TheReadAsksTheCarefulTier()
    {
        Assert.Contains("ClaudeModels.Strong", Head("Constitution.Android/Services/RecipeReaderServices.cs"), StringComparison.Ordinal);
    }
}
