using Folio.Domain.External;
using Folio.Domain.Jackets;
using Folio.Infrastructure.Jackets;
using Moq;
using Xunit;

namespace Folio.Tests.Jackets;

public class JacketPainterTests
{
    private static readonly byte[] First = [1];
    private static readonly byte[] Second = [2];
    private static readonly byte[] Wordless = [3];

    private readonly Mock<IClaudeAnalysisClient> claude = new();
    private readonly Mock<IGeminiImageClient> gemini = new();

    private JacketPainter Painter() => new(claude.Object, gemini.Object);

    private void BriefIs(string brief) =>
        claude.Setup(c => c.WriteJacketBrief("The Salt Line", "Literary", "A keeper stays.", "Synopsis.", It.IsAny<CancellationToken>()))
            .ReturnsAsync(brief);

    [Fact]
    public async Task AJacketLetteredRightFirstTimeIsKept()
    {
        BriefIs("A quiet prize-list painting.");
        gemini.Setup(g => g.GenerateJacket("The Salt Line", "A quiet prize-list painting.", true, It.IsAny<CancellationToken>()))
            .ReturnsAsync(First);
        claude.Setup(c => c.ReadJacketLettering(First, It.IsAny<CancellationToken>())).ReturnsAsync("THE SALT LINE");

        var jacket = await Painter().PaintAsync("The Salt Line", "Literary", "A keeper stays.", "Synopsis.", CancellationToken.None);

        Assert.Same(First, jacket.Image);
        Assert.True(jacket.Lettered);
        Assert.Equal(1, jacket.Pictures);
    }

    [Fact]
    public async Task AMisspeltJacketIsPaintedAgain()
    {
        BriefIs("Brief.");
        gemini.SetupSequence(g => g.GenerateJacket("The Salt Line", "Brief.", true, It.IsAny<CancellationToken>()))
            .ReturnsAsync(First).ReturnsAsync(Second);
        claude.Setup(c => c.ReadJacketLettering(First, It.IsAny<CancellationToken>())).ReturnsAsync("The Slat Line");
        claude.Setup(c => c.ReadJacketLettering(Second, It.IsAny<CancellationToken>())).ReturnsAsync("The Salt Line");

        var jacket = await Painter().PaintAsync("The Salt Line", "Literary", "A keeper stays.", "Synopsis.", CancellationToken.None);

        Assert.Same(Second, jacket.Image);
        Assert.True(jacket.Lettered);
        Assert.Equal(2, jacket.Pictures);
    }

    [Fact]
    public async Task TwoMissesFallBackToAWordlessJacket()
    {
        BriefIs("Brief.");
        gemini.Setup(g => g.GenerateJacket("The Salt Line", "Brief.", true, It.IsAny<CancellationToken>()))
            .ReturnsAsync(First);
        gemini.Setup(g => g.GenerateJacket("The Salt Line", "Brief.", false, It.IsAny<CancellationToken>()))
            .ReturnsAsync(Wordless);
        claude.Setup(c => c.ReadJacketLettering(First, It.IsAny<CancellationToken>())).ReturnsAsync("The Slat Line");

        var jacket = await Painter().PaintAsync("The Salt Line", "Literary", "A keeper stays.", "Synopsis.", CancellationToken.None);

        Assert.Same(Wordless, jacket.Image);
        Assert.False(jacket.Lettered);
        Assert.Equal(JacketLettering.Tries + 1, jacket.Pictures);
        gemini.Verify(g => g.GenerateJacket("The Salt Line", "Brief.", true, It.IsAny<CancellationToken>()), Times.Exactly(JacketLettering.Tries));
    }

    [Fact]
    public async Task WithNoBriefTheGenreStandsInForIt()
    {
        BriefIs("  ");
        gemini.Setup(g => g.GenerateJacket("The Salt Line", It.IsAny<string>(), true, It.IsAny<CancellationToken>()))
            .ReturnsAsync(First);
        claude.Setup(c => c.ReadJacketLettering(First, It.IsAny<CancellationToken>())).ReturnsAsync("The Salt Line");

        await Painter().PaintAsync("The Salt Line", "Literary", "A keeper stays.", "Synopsis.", CancellationToken.None);

        gemini.Verify(g => g.GenerateJacket("The Salt Line",
            It.Is<string>(brief => brief.Contains("Literary") && brief.Contains("A keeper stays.")), true, It.IsAny<CancellationToken>()));
    }
}
