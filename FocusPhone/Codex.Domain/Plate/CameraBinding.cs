namespace Codex.Domain.Plate;

/// <summary>What the camera is bound with: the lens, the ratio the sensor reads out, and the shutter's flash.</summary>
public readonly record struct CameraSetup(Lens Lens, CaptureRatio Ratio, Flash Flash);

/// <summary>What asking for a preview should do to the camera.</summary>
public enum BindStep
{
    /// <summary>Unbind everything and bind again: nothing is bound, or the lens or ratio changed.</summary>
    Bind,

    /// <summary>Hand the live camera the new preview window, leaving every use case (and any recording) running.</summary>
    MovePreview,

    /// <summary>Only the flash changed: set it on the shutter, which needs no new binding.</summary>
    SetFlash,

    /// <summary>A setting changed while a recording runs; it waits, since binding again would end the recording.</summary>
    Hold,
}

/// <summary>
/// When the camera may be bound again. Every redraw of the Camera page asks for a preview, and binding again unbinds
/// the video use case too, which ended a recording a moment after it started (owner's report, Dec 2026). So a redraw
/// with the same setup only moves the preview, and nothing that would bind again happens while a recording runs.
/// </summary>
public static class CameraBinding
{
    public static BindStep Decide(CameraSetup? bound, CameraSetup wanted, bool recording)
    {
        if (bound is not { } current)
        {
            return BindStep.Bind;
        }

        if (current == wanted)
        {
            return BindStep.MovePreview;
        }

        if (recording)
        {
            return BindStep.Hold;
        }

        return current.Lens == wanted.Lens && current.Ratio == wanted.Ratio ? BindStep.SetFlash : BindStep.Bind;
    }
}
