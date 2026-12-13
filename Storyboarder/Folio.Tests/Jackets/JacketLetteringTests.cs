using Folio.Domain.Jackets;
using Xunit;

namespace Folio.Tests.Jackets;

public class JacketLetteringTests
{
    [Theory]
    [InlineData("The Salt Line", "The Salt Line")]
    [InlineData("The Salt Line", "THE SALT LINE")]
    [InlineData("The Glassmaker’s Apprentice", "The Glassmaker's Apprentice")]
    [InlineData("Nine Minutes to Halden", "NINE MINUTES\nTO HALDEN")]
    [InlineData("Ash, and After", "Ash and After")]
    public void TheTitleSpeltRightReads(string title, string lettered)
    {
        Assert.True(JacketLettering.Reads(title, lettered));
    }

    [Theory]
    [InlineData("The Salt Line", "The Slat Line")]
    [InlineData("The Salt Line", "The Salt")]
    [InlineData("The Salt Line", "The Salt Line A Novel")]
    [InlineData("The Salt Line", "")]
    [InlineData("The Salt Line", null)]
    [InlineData("Nine Minutes to Halden", "Nine Minutes to Haldon")]
    public void AnythingElseDoesNot(string title, string? lettered)
    {
        Assert.False(JacketLettering.Reads(title, lettered));
    }

    [Fact]
    public void AJacketIsLetteredAtMostTwiceBeforeItGoesWordless()
    {
        Assert.Equal(2, JacketLettering.Tries);
    }
}
