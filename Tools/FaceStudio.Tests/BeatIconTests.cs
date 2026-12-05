using Watch.Domain.Design;
using Watch.Domain.Kit;

namespace FaceStudio.Tests;

/// <summary>
/// Beat's launcher icon (P14 D3; WD §3, family A): one heartbeat trace in Beat's glass on a round black icon, drawn from the
/// kit's own glyph geometry so the icon and the app's glyph cannot drift apart (WD §13). Generated and committed like Wave's.
/// </summary>
public class BeatIconTests
{
    private static string Root => FaceRead.RepoRoot();

    [Fact]
    public void TheCommittedIconsAreCurrent()
    {
        var folder = Path.Combine(Root, BeatIcon.Folder);
        var generated = BeatIcon.All();

        foreach (var file in generated)
        {
            var path = Path.Combine(folder, file.Path);
            Assert.True(File.Exists(path), $"{file.Path} is not committed; run FaceStudio.");
            Assert.True(FaceFiles.Same(file.Path, file.Bytes, File.ReadAllBytes(path)), $"{file.Path} differs from what FaceStudio makes.");
        }

        var committed = Directory.EnumerateFiles(folder, "ic_launcher*", SearchOption.AllDirectories)
            .Select(path => Path.GetRelativePath(folder, path).Replace('\\', '/'))
            .ToList();
        Assert.Equal(generated.Select(file => file.Path).Order(), committed.Order());
    }

    [Theory]
    [InlineData("mdpi", 48)]
    [InlineData("hdpi", 72)]
    [InlineData("xhdpi", 96)]
    [InlineData("xxhdpi", 144)]
    [InlineData("xxxhdpi", 192)]
    public void EveryDensityIsALauncherIcon(string density, int side)
    {
        var file = Assert.Single(BeatIcon.All(), file => file.Path == $"mipmap-{density}/ic_launcher.png");
        var picture = PngPixels.Read(file.Bytes);

        Assert.Equal((side, side), (picture.Width, picture.Height));
    }

    [Fact]
    public void TheIconIsRoundOnBlack()
    {
        var icon = BeatIcon.Draw(192);

        Assert.Equal(0, icon.AlphaAt(0, 0));
        Assert.Equal(0, icon.AlphaAt(191, 191));
        Assert.Equal(Srgb.Argb(WatchTokens.Ground), icon.ArgbAt(96, 20));
    }

    [Fact]
    public void TheTraceIsBeatsGlassAndTheKitsGlyph()
    {
        var side = 192;
        var icon = BeatIcon.Draw(side);
        var glass = Srgb.Argb(BeatIcon.Glass());

        Assert.Equal(DayColour.At(WatchApp.Beat, DashIcon.DrawnAt), BeatIcon.Glass());
        // Every corner of the trace is on it; the space above the flat line, left of the rise, is dark.
        foreach (var (x, y) in GlyphGeometry.BeatTrace)
        {
            AssertNear(glass, icon.ArgbAt((int)Math.Round(side * x), (int)Math.Round(side * y)));
        }
        Assert.Equal(Srgb.Argb(WatchTokens.Ground), icon.ArgbAt((int)(side * 0.3), (int)(side * 0.3)));
    }

    [Fact]
    public void BeatsIconIsItsOwn()
    {
        Assert.NotEqual(WaveIcon.Draw(96).Png(), BeatIcon.Draw(96).Png());
        Assert.NotEqual(DashIcon.Draw(96).Png(), BeatIcon.Draw(96).Png());
        Assert.Equal("Watch/Beat.Wear/Resources", BeatIcon.Folder);
    }

    private static void AssertNear(int expected, int actual)
    {
        for (var shift = 0; shift <= 24; shift += 8)
        {
            var want = (expected >> shift) & 0xFF;
            var got = (actual >> shift) & 0xFF;
            Assert.True(Math.Abs(want - got) <= 2, $"Expected {expected:X8}, got {actual:X8}.");
        }
    }
}
