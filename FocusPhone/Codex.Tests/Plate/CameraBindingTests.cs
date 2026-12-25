using Codex.Domain.Plate;
using Xunit;

namespace Codex.Tests.Plate;

/// <summary>
/// The owner's report (Dec 2026): tapping Video went straight back to photos. Starting a recording redraws the
/// Camera page, the redraw asked for a preview, and asking for a preview unbound the whole camera, which ends a
/// recording a moment after it starts. These hold the rule that a redraw only hands the live camera its new window.
/// </summary>
public class CameraBindingTests
{
    private static readonly CameraSetup Back34 = new(Lens.Back, CaptureRatio.ThreeFour, Flash.Off);

    [Fact]
    public void NothingBoundYetBindsTheCamera() =>
        Assert.Equal(BindStep.Bind, CameraBinding.Decide(null, Back34, recording: false));

    [Fact]
    public void ARedrawWithTheSameSetupOnlyMovesThePreview() =>
        Assert.Equal(BindStep.MovePreview, CameraBinding.Decide(Back34, Back34, recording: false));

    [Fact]
    public void ARedrawWhileRecordingNeverUnbindsTheCamera() =>
        Assert.Equal(BindStep.MovePreview, CameraBinding.Decide(Back34, Back34, recording: true));

    [Fact]
    public void ANewLensOrRatioBindsAgain()
    {
        Assert.Equal(BindStep.Bind, CameraBinding.Decide(Back34, Back34 with { Lens = Lens.Front }, recording: false));
        Assert.Equal(BindStep.Bind,
            CameraBinding.Decide(Back34, Back34 with { Ratio = CaptureRatio.NineSixteen }, recording: false));
    }

    [Fact]
    public void AFlashChangeIsSetOnTheShutterWithoutBindingAgain() =>
        Assert.Equal(BindStep.SetFlash, CameraBinding.Decide(Back34, Back34 with { Flash = Flash.On }, recording: false));

    [Fact]
    public void NoSettingChangesWhileARecordingRuns()
    {
        Assert.Equal(BindStep.Hold, CameraBinding.Decide(Back34, Back34 with { Lens = Lens.Front }, recording: true));
        Assert.Equal(BindStep.Hold,
            CameraBinding.Decide(Back34, Back34 with { Ratio = CaptureRatio.NineSixteen }, recording: true));
        Assert.Equal(BindStep.Hold, CameraBinding.Decide(Back34, Back34 with { Flash = Flash.Auto }, recording: true));
    }
}
