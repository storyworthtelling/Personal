using IconStudio;
using SkiaSharp;

namespace IconStudio.Tests;

public class BrandAssetsTests : IDisposable
{
    private readonly string root = Path.Combine(Path.GetTempPath(), "iconstudio-brand-tests", Guid.NewGuid().ToString("N"));

    public BrandAssetsTests()
    {
        // BrandAssets needs the serif font under <root>/Fonts for the placeholder.
        var repoFonts = Path.Combine(RepoRoot(), "Fonts");
        var fonts = Path.Combine(root, "Fonts");
        Directory.CreateDirectory(fonts);
        File.Copy(Path.Combine(repoFonts, "SourceSerif4-Semibold.ttf"), Path.Combine(fonts, "SourceSerif4-Semibold.ttf"));
    }

    public void Dispose()
    {
        if (Directory.Exists(root))
        {
            Directory.Delete(root, recursive: true);
        }
    }

    private static string RepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null && !Directory.Exists(Path.Combine(dir.FullName, "Tools", "IconStudio")))
        {
            dir = dir.Parent;
        }
        return dir!.FullName;
    }

    [Fact]
    public void GrainTile_IsDeterministic_AndSubtle()
    {
        var first = GrainTile.RenderPng();
        var second = GrainTile.RenderPng();
        Assert.Equal(first, second);

        using var bitmap = SKBitmap.Decode(first);
        Assert.Equal(GrainTile.TileSize, bitmap.Width);
        var grainPixels = 0;
        for (var x = 0; x < bitmap.Width; x++)
        {
            for (var y = 0; y < bitmap.Height; y++)
            {
                var alpha = bitmap.GetPixel(x, y).Alpha;
                Assert.True(alpha == 0 || alpha == Storyworthtelling.Materials.Grain.Alpha, $"unexpected alpha {alpha}");
                if (alpha > 0)
                {
                    grainPixels++;
                }
            }
        }
        var fraction = grainPixels / (double)(bitmap.Width * bitmap.Height);
        Assert.InRange(fraction, 0.10, 0.25); // ~1 in 6 pixels
    }

    [Fact]
    public void Write_CreatesPlaceholderSource_AndAllConsumerCopies()
    {
        var written = BrandAssets.Write(root);

        Assert.True(File.Exists(Path.Combine(root, "Branding", "owners-mark.png")));
        Assert.True(File.Exists(Path.Combine(root, "Storyboarder", "Folio.Android", "Resources", "drawable-nodpi", "owner_medallion.png")));
        Assert.True(File.Exists(Path.Combine(root, "FocusPhone", "Codex.Ui.Android", "Resources", "drawable-nodpi", "paper_grain.png")));
        Assert.True(written.Count >= 7);

        // The medallion is circle-masked: corners transparent, center opaque, ring present.
        var medallionPath = Path.Combine(root, "Storyboarder", "Folio.Android", "Resources", "drawable-nodpi", "owner_medallion.png");
        using var medallion = SKBitmap.Decode(medallionPath);
        Assert.Equal(0, medallion.GetPixel(3, 3).Alpha);
        Assert.Equal(255, medallion.GetPixel(medallion.Width / 2, medallion.Height / 2).Alpha);
    }

    [Fact]
    public void Write_NeverClobbersAnExistingOwnersMark()
    {
        var markPath = Path.Combine(root, "Branding", "owners-mark.png");
        WriteSolid(markPath, Tokens.Accent);
        var original = File.ReadAllBytes(markPath);

        BrandAssets.Write(root);

        Assert.Equal(original, File.ReadAllBytes(markPath));
        // And the consumer medallion derives from the mark (accent center).
        using var medallion = SKBitmap.Decode(Path.Combine(
            root, "Storyboarder", "Folio.Android", "Resources", "drawable-nodpi", "owner_medallion.png"));
        Assert.Equal(Tokens.Accent, medallion.GetPixel(medallion.Width / 2, medallion.Height / 2));
    }

    // The old instructions said to drop a photo at Branding/owner.png. The repository is public and
    // every medallion copy ships in an APK, so a photo there must be ignored, not fanned out.
    [Fact]
    public void Write_IgnoresAPhotoAtTheRetiredOwnerPath()
    {
        WriteSolid(Path.Combine(root, "Branding", "owner.png"), Tokens.Accent);

        BrandAssets.Write(root);

        using var medallion = SKBitmap.Decode(Path.Combine(
            root, "Storyboarder", "Folio.Android", "Resources", "drawable-nodpi", "owner_medallion.png"));
        Assert.NotEqual(Tokens.Accent, medallion.GetPixel(medallion.Width / 2, medallion.Height / 2));
    }

    [Fact]
    public void TheRetiredOwnerPhotoPathIsGitignored()
    {
        var ignore = File.ReadAllLines(Path.Combine(RepoRoot(), ".gitignore"));
        Assert.Contains("/Branding/owner.png", ignore);
    }

    [Fact]
    public void TheCommittedOwnersMarkIsTheSource()
    {
        Assert.True(File.Exists(Path.Combine(RepoRoot(), "Branding", "owners-mark.png")));
        Assert.False(File.Exists(Path.Combine(RepoRoot(), "Branding", "owner.png")), "Branding/owner.png is the retired photo path; nothing reads it.");
    }

    private static void WriteSolid(string path, SKColor colour)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        using var surface = SKSurface.Create(new SKImageInfo(64, 64));
        surface.Canvas.Clear(colour);
        using var image = surface.Snapshot();
        using var data = image.Encode(SKEncodedImageFormat.Png, 100);
        File.WriteAllBytes(path, data.ToArray());
    }

    // The approved Constitution painting (POS.6), IconStudio's source for that icon and cover.
    [Fact]
    public void ConstitutionCoverIsTheApprovedSize()
    {
        var path = Path.Combine(RepoRoot(), "Branding", "constitution-cover.jpg");
        Assert.True(File.Exists(path), $"{path} is not committed.");

        using var codec = SKCodec.Create(path);
        Assert.NotNull(codec);
        Assert.Equal(SKEncodedImageFormat.Jpeg, codec.EncodedFormat);
        Assert.Equal(864, codec.Info.Width);
        Assert.Equal(1184, codec.Info.Height);
    }

    // C-1.3.3: Constitution's icon IS its cover (page 3, icon B): the approved painting, cropped
    // closer to the two runners, full bleed on the cerulean cloth, no keyline.
    [Fact]
    public void ConstitutionResourcesAreGenerated()
    {
        var spec = Assert.Single(IconSpecs.All, s => s.App == "Constitution");
        Assert.Equal("Constitution/Constitution.Android/Resources", spec.ResourceRoot);
        Assert.Equal("appicon", spec.Name);
        Assert.Equal(Tokens.ConstitutionClothHex, spec.BackgroundHex);
        Assert.Equal("Branding/constitution-cover.jpg", spec.PlateImage);
        Assert.Equal(Glyphs.FullBleedInset, spec.PlateInset);
        Assert.Equal("FocusPhone/Flyleaf.Android/Resources/drawable/cover_constitution.png", spec.CoverImage);
        Assert.Equal(new SourceCrop(40, 190, 784, 784), spec.Crop);

        var repo = RepoRoot();
        var resources = Path.Combine(repo, "Constitution", "Constitution.Android", "Resources");
        Assert.True(File.Exists(Path.Combine(resources, "mipmap-anydpi-v26", "appicon.xml")));
        Assert.True(File.Exists(Path.Combine(resources, "mipmap-xxxhdpi", "appicon_foreground.png")));
        Assert.True(File.Exists(Path.Combine(resources, "mipmap-mdpi", "appicon.png")));
        Assert.True(File.Exists(Path.Combine(repo, spec.CoverImage!)));
    }

    [Fact]
    public void ConstitutionPlateDrawsNoKeyline()
    {
        using var bitmap = new SKBitmap(64, 64);
        using (var canvas = new SKCanvas(bitmap))
        {
            canvas.Clear(SKColors.Transparent);
            Glyphs.ConstitutionPlate(canvas, 64);
        }
        Assert.All(bitmap.Pixels, pixel => Assert.Equal(0, pixel.Alpha));
    }

    // Binding's icon is its approved cover, the stitched house on its circuit board, full bleed on the gold cloth.
    [Fact]
    public void BindingResourcesAreGenerated()
    {
        var spec = Assert.Single(IconSpecs.All, s => s.App == "Binding");
        Assert.Equal(Tokens.BindingClothHex, spec.BackgroundHex);
        Assert.Null(spec.Crop);

        var repo = RepoRoot();
        using var codec = SKCodec.Create(Path.Combine(repo, spec.PlateImage!));
        Assert.Equal((1024, 1024), (codec.Info.Width, codec.Info.Height));
        Assert.True(File.Exists(Path.Combine(repo, spec.ResourceRoot, "mipmap-anydpi-v26", "appicon.xml")));
        Assert.True(File.Exists(Path.Combine(repo, spec.CoverImage!)));
    }
}
