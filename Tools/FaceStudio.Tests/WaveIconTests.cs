using Watch.Domain.Design;
using Watch.Domain.Kit;

namespace FaceStudio.Tests;

/// <summary>
/// Wave's launcher icon (P14 C3; WD §3, family A): one full sine wave in Wave's glass on a round black icon, drawn from the
/// kit's own glyph geometry so the icon and the app's glyph cannot drift apart (WD §13). Generated and committed like Dash's.
/// </summary>
public class WaveIconTests
{
    private static string Root => FaceRead.RepoRoot();

    [Fact]
    public void TheCommittedIconsAreCurrent()
    {
        var folder = Path.Combine(Root, WaveIcon.Folder);
        var generated = WaveIcon.All();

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
        var file = Assert.Single(WaveIcon.All(), file => file.Path == $"mipmap-{density}/ic_launcher.png");
        var picture = PngPixels.Read(file.Bytes);

        Assert.Equal((side, side), (picture.Width, picture.Height));
    }

    [Fact]
    public void TheIconIsRoundOnBlack()
    {
        var icon = WaveIcon.Draw(192);

        Assert.Equal(0, icon.AlphaAt(0, 0));
        Assert.Equal(0, icon.AlphaAt(191, 191));
        Assert.Equal(Srgb.Argb(WatchTokens.Ground), icon.ArgbAt(96, 20));
    }

    [Fact]
    public void TheWaveIsWavesGlassAtTheMockupsHour()
    {
        var glass = DayColour.At(WatchApp.Wave, DashIcon.DrawnAt);

        Assert.Equal(glass, WaveIcon.Glass());
        // The middle of the icon is on the sine (half a period in).
        AssertNear(Srgb.Argb(glass), WaveIcon.Draw(192).ArgbAt(96, 96));
    }

    [Fact]
    public void TheWaveIsTheKitsGlyph()
    {
        var side = 192;
        var icon = WaveIcon.Draw(side);
        var glass = Srgb.Argb(WaveIcon.Glass());
        var span = GlyphGeometry.WaveTo - GlyphGeometry.WaveFrom;

        // Its crest a quarter in rises by the lift; its trough three quarters in falls by it (y grows down).
        AssertNear(glass, icon.ArgbAt((int)Math.Round(side * (GlyphGeometry.WaveFrom + span / 4)), (int)Math.Round(side * (0.5 - GlyphGeometry.WaveLift))));
        AssertNear(glass, icon.ArgbAt((int)Math.Round(side * (GlyphGeometry.WaveFrom + span * 3 / 4)), (int)Math.Round(side * (0.5 + GlyphGeometry.WaveLift))));

        // Dark again well above the crest, and past the ends with their glow.
        Assert.Equal(Srgb.Argb(WatchTokens.Ground), icon.ArgbAt(side / 2, (int)(side * 0.12)));
        var beyond = (int)(side * (GlyphGeometry.WaveFrom - GlyphGeometry.WaveStroke / 2 - GlyphGeometry.Glow - 0.02));
        Assert.Equal(Srgb.Argb(WatchTokens.Ground), icon.ArgbAt(beyond, side / 2));
    }

    [Fact]
    public void WavesIconIsNotDashs()
    {
        Assert.NotEqual(DashIcon.Draw(96).Png(), WaveIcon.Draw(96).Png());
        Assert.NotEqual(DashIcon.Folder, WaveIcon.Folder);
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
