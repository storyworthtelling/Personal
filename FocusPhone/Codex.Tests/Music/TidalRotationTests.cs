using Codex.Infrastructure.Music;
using System.Text.RegularExpressions;
using Xunit;

namespace Codex.Tests.Music;

// P14 E3, W-9.2.1, A22: each person's TIDAL sign-in lives in their own personal vault so a reset restores it. TIDAL
// rotates the refresh token on a refresh and the old one stops working, so a rotation kept only on the phone left the
// vault holding a dead token: her reset would restore it and TIDAL would refuse it. A rotation is now backed up too, and
// the weekly log says whether it was, in words only.
public class TidalRotationTests
{
    private const string Held = "invented-refresh-held";

    [Fact]
    public void ANewRefreshTokenIsARotation()
    {
        var result = new TidalTokenPollResult(TidalTokenPollStatus.Success, "invented-access", "invented-refresh-new", 3600);

        Assert.Equal(TidalRotationKind.Rotated, TidalRotation.Of(Held, result));
    }

    [Fact]
    public void TheSameRefreshTokenBackIsNoRotation()
    {
        var result = new TidalTokenPollResult(TidalTokenPollStatus.Success, "invented-access", Held, 3600);

        Assert.Equal(TidalRotationKind.Unchanged, TidalRotation.Of(Held, result));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    public void NoRefreshTokenBackIsNoRotation(string? returned)
    {
        var result = new TidalTokenPollResult(TidalTokenPollStatus.Success, "invented-access", returned, 3600);

        Assert.Equal(TidalRotationKind.Unchanged, TidalRotation.Of(Held, result));
    }

    [Fact]
    public void AFailedRefreshIsNoRotationWhateverItCarries()
    {
        var result = new TidalTokenPollResult(TidalTokenPollStatus.Denied, null, "invented-refresh-new");

        Assert.Equal(TidalRotationKind.Unchanged, TidalRotation.Of(Held, result));
    }

    [Theory]
    [InlineData(TidalBackUp.Published, "TIDAL refresh token rotated; backed up to this person’s vault")]
    [InlineData(TidalBackUp.NotPublished, "TIDAL refresh token rotated; not backed up, so a reset would need a new sign-in")]
    [InlineData(TidalBackUp.Failed, "TIDAL refresh token rotated; the backup failed, so a reset would need a new sign-in")]
    public void TheLineSaysWhetherTheBackupLandedInWordsOnly(TidalBackUp backUp, string expected)
    {
        var line = TidalRotation.Line(backUp);

        Assert.Equal(expected, line);
        Assert.DoesNotContain("invented", line, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(TidalBackUp.Published, false)]
    [InlineData(TidalBackUp.NotPublished, true)]
    [InlineData(TidalBackUp.Failed, true)]
    public void OnlyALandedBackupIsQuiet(TidalBackUp backUp, bool problem)
    {
        Assert.Equal(problem, TidalRotation.IsProblem(backUp));
    }

    [Fact]
    public void TheBackupTakesWhatThePhoneHoldsWhenItPublishes()
    {
        // Release E fix round: two refreshes close together each started a backup carrying its own token, unawaited, so the older
        // could publish last and leave the vault a dead token. The backup reads the account store as it publishes, so the newest wins.
        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (root is not null && !Directory.Exists(Path.Combine(root.FullName, ".github")))
        {
            root = root.Parent;
        }
        Assert.NotNull(root);
        var code = Regex.Replace(File.ReadAllText(Path.Combine(root.FullName, "FocusPhone", "Score.Android", "Tidal", "TidalAccessTokenProvider.cs")), @"///.*|//.*", string.Empty);

        Assert.Contains("_ = BackUpRotationAsync();", code, StringComparison.Ordinal);
        var backUp = Regex.Match(code, @"private async Task BackUpRotationAsync\(\)[\s\S]*?\n    }").Value;
        Assert.Contains("new TidalAccountStore(context).Load()", backUp, StringComparison.Ordinal);
    }
}
