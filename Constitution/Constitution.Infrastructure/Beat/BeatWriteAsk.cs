using Constitution.Domain.Health;

namespace Constitution.Infrastructure.Beat;

/// <summary>
/// When Constitution asks for Beat's four Health Connect writes (<see cref="HealthPermissions.BeatWrites"/>; P14 release D fix
/// round). They were declared and never asked for, so every session from the wrist waited for a write Health Connect refused. They
/// are asked for in the app, through the platform's own permission request as the Body signals are, only while a session waits for
/// them (the app asks for nothing up front), once a run, and never on top of another permission's dialog. Pure.
/// </summary>
public static class BeatWriteAsk
{
    /// <summary>The request code the ask uses: its own, beside the Body signals' 7311 and the notices' 7417.</summary>
    public const int RequestCode = 7312;

    /// <summary>The writes not yet granted, in <see cref="HealthPermissions.BeatWrites"/>'s order.</summary>
    public static IReadOnlyList<string> Missing(Func<string, bool> granted)
    {
        ArgumentNullException.ThrowIfNull(granted);
        return [.. HealthPermissions.BeatWrites.Where(permission => !granted(permission))];
    }

    /// <param name="waiting">Kept sessions Health Connect does not have yet.</param>
    /// <param name="missing">The writes not yet granted.</param>
    /// <param name="askedThisRun">Whether this process has asked already.</param>
    /// <param name="anotherAskOpen">Whether another permission's dialog was just asked for.</param>
    public static bool ShouldAsk(int waiting, IReadOnlyCollection<string> missing, bool askedThisRun, bool anotherAskOpen)
    {
        ArgumentNullException.ThrowIfNull(missing);
        return waiting > 0 && missing.Count > 0 && !askedThisRun && !anotherAskOpen;
    }
}
