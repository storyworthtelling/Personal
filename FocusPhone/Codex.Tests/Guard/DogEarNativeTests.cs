using System.Text.RegularExpressions;
using Codex.Tests.Design;
using Xunit;
using Storyworthtelling.Time;
using Storyworthtelling.Folds;

namespace Codex.Tests.Guard;

/// <summary>
/// R6 / remediation 3.5: the native dog-ear stays the same component as the MAUI kit's.
///
/// <para>The kit's <c>DogEar</c> gained two hues (Reference, Progress), an optional notice timestamp,
/// newest-first ordering and mockup 17's 40dp ear. The native one is Post's <c>FoldView</c> and is
/// separately drawn, so each of those is asserted here by reading <c>DogEar.cs</c> and
/// <c>WaitingActivity.cs</c> — <c>Codex.Ui.Android</c> is <c>net10.0-android</c> and cannot be
/// loaded in this plain run.</para>
/// </summary>
public class DogEarNativeTests
{
    /// <summary>
    /// Every hue the kit can carry has a native twin of the SAME NAME, so a caller moving between a
    /// MAUI app and a native head asks for "Progress" and gets the same colour.
    /// </summary>
    [Fact]
    public void EveryKitHueHasANativeHueOfTheSameName()
    {
        var names = Enum.GetNames<DogEarHue>();
        Assert.NotEmpty(names);

        var native = Hues();
        foreach (var name in names)
        {
            Assert.True(
                Regex.IsMatch(native, $@"public static Color {name}\s*=>"),
                $"The kit’s DogEarHue.{name} has no DogEar.Hues.{name} natively.");
        }
    }

    [Theory]
    [InlineData("Reference", "ReferenceMark")]
    [InlineData("Progress", "ProgressMark")]
    [InlineData("Problem", "ProblemMark")]
    [InlineData("Caution", "CautionMark")]
    [InlineData("Resolved", "ResolvedMark")]
    public void TheNativeHueIsTheRolesMarkFromPaperTheme(string hue, string theme)
    {
        Assert.Matches(new Regex($@"public static Color {hue}\s*=>\s*PaperTheme\.{theme};"), Hues());
    }

    [Fact]
    public void ActionIsThePaperThemeAccent_WhichIsTheActionMark()
    {
        Assert.Matches(new Regex(@"public static Color Action\s*=>\s*PaperTheme\.Accent;"), Hues());
    }

    /// <summary>Finding 6: 40dp, not 72, in both the undo and the notice fold.</summary>
    [Fact]
    public void TheEarIsFortyDp_NotSeventyTwo()
    {
        var source = DogEarSource();

        // Drawn at 40dp inside a 48dp touch box (W9.1, audit 10 §5): both folds take the box, the painter the fold.
        Assert.DoesNotContain("PaperTheme.Dp(context, 72)", source, StringComparison.Ordinal);
        Assert.Equal(2, Regex.Matches(source, @"var size = TargetSize\(context\);").Count);
        Assert.Contains("PaperTheme.Dp(context, DesignTokens.Shape.TouchTargetDp)", source, StringComparison.Ordinal);
        Assert.Contains("var drawn = DogEarGeometry.SizeDp * density;", source, StringComparison.Ordinal);
    }

    /// <summary>Finding 6: the arrow is a stroked path from the shared geometry, not the glyph.</summary>
    [Fact]
    public void TheBackTurnIsAStrokedPathNotAGlyphInAFont()
    {
        var source = DogEarSource();

        Assert.DoesNotContain("↶", source, StringComparison.Ordinal);
        Assert.DoesNotContain("SerifSemibold", source, StringComparison.Ordinal);
        Assert.Contains("DogEarGeometry.ArrowArc", source, StringComparison.Ordinal);
        Assert.Contains("DogEarGeometry.ArrowHead", source, StringComparison.Ordinal);
        Assert.Contains("DogEarGeometry.FlapTip", source, StringComparison.Ordinal);
    }

    /// <summary>Finding 1: a native notice may carry the moment its cause began, defaulting to none.</summary>
    [Fact]
    public void ANoticeMayCarryATimestampThatDefaultsToNull()
    {
        Assert.Matches(
            new Regex(@"record Notice\([^)]*DateTimeOffset\? At = null[,)]", RegexOptions.Singleline),
            DogEarSource());
    }

    /// <summary>Finding 2: the box orders through the shared rule, not a bare Insert(0, ...).</summary>
    [Fact]
    public void NoticesAreOrderedByTheSharedRuleNotInsertedAtTheFront()
    {
        var source = DogEarSource();

        Assert.DoesNotContain("Entries.Insert(0", source, StringComparison.Ordinal);
        Assert.Contains("NoticeOrder", source, StringComparison.Ordinal);
    }

    /// <summary>Finding 1: the native page prints each notice's date too.</summary>
    [Fact]
    public void TheWaitingActivityPrintsEachNoticesDate()
    {
        var source = File.ReadAllText(RepoFile("FocusPhone/Codex.Ui.Android/WaitingActivity.cs"));

        Assert.Contains("RelativeTime.Format", source, StringComparison.Ordinal);
        Assert.Contains("notice.At", source, StringComparison.Ordinal);
        Assert.DoesNotContain("minus the relative date", source, StringComparison.Ordinal);
    }

    /// <summary>
    /// A crash log showed the undo window's delayed fade-out (and its end action) touching a fold or host whose
    /// managed peer was already disposed (the screen had gone), throwing ObjectDisposedException. Both the
    /// delayed callback and the animation's end action must check that the views are still live first.
    /// </summary>
    [Fact]
    public void TheDelayedFadeOutChecksTheViewsAreStillLive()
    {
        var source = DogEarSource();
        var start = source.IndexOf("handler.PostDelayed(", StringComparison.Ordinal);
        Assert.True(start >= 0, "Show has no delayed fade-out.");
        var block = source[start..source.IndexOf("(long)window.TotalMilliseconds", start, StringComparison.Ordinal)];

        Assert.Matches(@"private static bool IsLive\(", source);
        Assert.Matches(new Regex(@"PostDelayed\(\(\) =>\s*\{\s*if \(!IsLive\(host\)"), block);
        Assert.Matches(new Regex(@"new Java\.Lang\.Runnable\(\(\) =>\s*\{\s*if \(!IsLive\(host\) \|\| !IsLive\(current\)"), block);
    }

    private static string Hues()
    {
        var match = Regex.Match(
            DogEarSource(), @"public static class Hues\s*\{(?<body>.*?)\n    \}", RegexOptions.Singleline);
        Assert.True(match.Success, "DogEar has no nested Hues class.");
        return match.Groups["body"].Value;
    }

    private static string DogEarSource() => File.ReadAllText(RepoFile("FocusPhone/Codex.Ui.Android/DogEar.cs"));

    private static string RepoFile(string relative) =>
        Path.Combine(Directory.GetParent(DesignTestHelpers.FocusPhoneRoot())!.FullName, relative.Replace('/', Path.DirectorySeparatorChar));
}
