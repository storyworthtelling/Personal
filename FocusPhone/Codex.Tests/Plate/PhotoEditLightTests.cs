using Codex.Domain.Plate;
using Xunit;

namespace Codex.Tests.Plate;

/// <summary>
/// The editor's new tools (the Plate card's approved boards 1 to 4): the straighten ruler, Light's exposure and
/// contrast, 4:5, As taken, and the crop's lines as well as its corners. Each can be put back, and putting it back
/// has to land on "unchanged" or an untouched picture is re-encoded for nothing.
/// </summary>
public class PhotoEditLightTests
{
    [Theory]
    [InlineData(3.3, 3.5)]
    [InlineData(-3.6, -3.5)]
    [InlineData(40, 15)]
    [InlineData(-22, -15)]
    public void StraighteningSnapsToHalfDegreesWithinTheRuler(double asked, double kept) =>
        Assert.Equal(kept, PhotoEdit.None.StraightenTo(asked).Straighten);

    [Fact]
    public void EveryNewToolPutBackIsUnchanged()
    {
        var edit = PhotoEdit.None.StraightenTo(4).ExposeBy(3).ContrastBy(-2)
            .StraightenTo(0).ExposeBy(-3).ContrastBy(2);

        Assert.True(edit.IsUnchanged);
    }

    [Fact]
    public void EachNewToolOnItsOwnIsAChange()
    {
        Assert.False(PhotoEdit.None.StraightenTo(0.5).IsUnchanged);
        Assert.False(PhotoEdit.None.ExposeBy(1).IsUnchanged);
        Assert.False(PhotoEdit.None.ContrastBy(-1).IsUnchanged);
    }

    [Fact]
    public void LightStaysWithinItsSteps()
    {
        Assert.Equal(PhotoEdit.LightSteps, PhotoEdit.None.ExposeBy(40).Exposure);
        Assert.Equal(-PhotoEdit.LightSteps, PhotoEdit.None.ContrastBy(-40).Contrast);
        Assert.Equal(3, PhotoEdit.None.ExposeTo(3).Exposure);
        Assert.Equal(-PhotoEdit.TintSteps, PhotoEdit.None.TintTo(-9).Tint);
    }

    [Fact]
    public void LevelNeedsNoEnlarging() => Assert.Equal(1, PhotoEdit.None.StraightenScale(3000, 4000), 6);

    [Fact]
    public void ATurnedPictureIsEnlargedJustEnoughToLeaveNoBlankCorner()
    {
        var edit = PhotoEdit.None.StraightenTo(-3.5);
        var radians = 3.5 * Math.PI / 180;
        var expected = Math.Cos(radians) + (Math.Sin(radians) * 4.0 / 3.0);

        Assert.Equal(expected, edit.StraightenScale(3000, 4000), 6);
        Assert.Equal(expected, edit.StraightenScale(4000, 3000), 6);
    }

    [Fact]
    public void AsTakenPutsTheFramingBackAndKeepsTheLightAndColour()
    {
        var edit = PhotoEdit.None.Turn().StraightenTo(2).CropTo(new CropBox(.1, .1, .9, .9))
            .ExposeBy(2).TintBy(1).With(PhotoFilter.Faded)
            .AsTaken();

        Assert.Equal(0, edit.QuarterTurns);
        Assert.Equal(0, edit.Straighten);
        Assert.True(edit.Crop.IsWhole);
        Assert.Equal(2, edit.Exposure);
        Assert.Equal(1, edit.Tint);
        Assert.Equal(PhotoFilter.Faded, edit.Filter);
    }

    [Fact]
    public void WhileCroppingTheWindowShowsTheWholeStraightenedPicture()
    {
        var edit = PhotoEdit.None.Turn().StraightenTo(2).CropTo(new CropBox(.1, .1, .9, .9)).ExposeBy(2);

        var shown = edit.ForCropping();

        Assert.True(shown.Crop.IsWhole);
        Assert.Equal(0, shown.QuarterTurns);
        Assert.Equal(2, shown.Straighten);
        Assert.Equal(2, shown.Exposure);
    }

    [Fact]
    public void FourFiveIsCentredAndTheRightShape()
    {
        var box = PhotoEdit.Shaped(CropShape.FourFive, 3000, 4000);

        var width = (box.Right - box.Left) * 3000;
        var height = (box.Bottom - box.Top) * 4000;
        Assert.Equal(0.8, width / height, 6);
        Assert.Equal(box.Top, 1 - box.Bottom, 6);
    }

    [Fact]
    public void LevelLightIsTheIdentity()
    {
        var matrix = PhotoLight.Matrix(0, 0);

        Assert.Equal([1f, 0, 0, 0, 0, 0, 1f, 0, 0, 0, 0, 0, 1f, 0, 0, 0, 0, 0, 1f, 0], matrix);
    }

    [Fact]
    public void BrighterLiftsEveryChannelAndDarkerLowersIt()
    {
        Assert.True(PhotoLight.Apply(PhotoLight.Matrix(4, 0), 100) > 100);
        Assert.True(PhotoLight.Apply(PhotoLight.Matrix(-4, 0), 100) < 100);
    }

    [Fact]
    public void ContrastTurnsAboutMiddleGrey()
    {
        var more = PhotoLight.Matrix(0, 5);

        Assert.Equal(128, PhotoLight.Apply(more, 128), 3);
        Assert.True(PhotoLight.Apply(more, 200) > 200);
        Assert.True(PhotoLight.Apply(more, 50) < 50);
    }

    [Theory]
    [InlineData(0, "level")]
    [InlineData(-3.5, "3.5° to the left")]
    [InlineData(2, "2° to the right")]
    public void StraightenSaysWhichWay(double degrees, string words) =>
        Assert.Equal(words, EditWords.Straighten(degrees));

    [Fact]
    public void TheTracksAreNamedInWords()
    {
        Assert.Equal("as taken", EditWords.Exposure(0));
        Assert.Equal("brighter 4", EditWords.Exposure(4));
        Assert.Equal("darker 2", EditWords.Exposure(-2));
        Assert.Equal("more 2", EditWords.Contrast(2));
        Assert.Equal("less 1", EditWords.Contrast(-1));
        Assert.Equal("warm 2", EditWords.Warmth(2));
        Assert.Equal("cool 1", EditWords.Warmth(-1));
    }

    [Fact]
    public void TheStatusSaysWhatWasDoneAndThatNothingIsSavedYet()
    {
        Assert.Equal("As taken", EditWords.Status(PhotoEdit.None));
        Assert.Equal("Cropped · not saved until you send",
            EditWords.Status(PhotoEdit.None.CropTo(new CropBox(.1, .1, .9, .9))));
        Assert.Equal("Straightened, lighter · not saved until you send",
            EditWords.Status(PhotoEdit.None.StraightenTo(1).ExposeBy(2)));
        Assert.Equal("Faded · not saved until you send", EditWords.Status(PhotoEdit.None.With(PhotoFilter.Faded)));
    }

    [Fact]
    public void ATouchOnTheMiddleOfAnEdgeGrabsThatEdge()
    {
        var box = new CropBox(.1, .1, .9, .9);

        Assert.Equal(CropHandle.Right, CropGesture.Nearest(box, 1000, 1000, 902, 500, 30));
        Assert.Equal(CropHandle.Top, CropGesture.Nearest(box, 1000, 1000, 480, 95, 30));
    }

    [Fact]
    public void ACornerStillWinsNearItsCorner() =>
        Assert.Equal(CropHandle.TopRight,
            CropGesture.Nearest(new CropBox(.1, .1, .9, .9), 1000, 1000, 895, 110, 30));

    [Fact]
    public void ATouchInsideTheFrameGrabsNothing() =>
        Assert.Null(CropGesture.Nearest(new CropBox(.1, .1, .9, .9), 1000, 1000, 500, 500, 30));

    [Fact]
    public void DraggingAnEdgeMovesOnlyThatEdge()
    {
        var moved = CropGesture.Moved(new CropBox(.1, .1, .9, .9), CropHandle.Bottom, 1000, 1000, 300, 700);

        Assert.Equal(new CropBox(.1, .1, .9, .7), moved);
    }

    [Fact]
    public void TheRulerMapsAcrossItsWidthAndAPointBackToItsPlace()
    {
        Assert.Equal(-15, EditorDrawing.AngleAt(0));
        Assert.Equal(0, EditorDrawing.AngleAt(.5));
        Assert.Equal(15, EditorDrawing.AngleAt(1.2));
        Assert.Equal(.5, EditorDrawing.PlaceOf(0), 6);
    }

    [Fact]
    public void TheRulerIsDrawnInsideItsBox()
    {
        var strokes = EditorDrawing.Ruler(260f);

        Assert.All(strokes.SelectMany(stroke => stroke.Points), point =>
        {
            Assert.InRange(point.X, 0f, 260f);
            Assert.InRange(point.Y, 0f, EditorDrawing.RulerHeightDp);
        });
        Assert.Equal(2 + (2 * PhotoEdit.StraightenRange) + 1, strokes.Count);
    }

    [Fact]
    public void TheCropFrameHasItsBoxFourCornersAndFourEdgeHandles() =>
        Assert.Equal(9, EditorDrawing.CropFrame(10, 10, 200, 300).Count);
}
