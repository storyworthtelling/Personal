using Watch.Domain.Kit;

namespace Watch.Domain.Wave;

/// <summary>
/// The volume as the wrist holds it (A19, A72): a level from 0 to 100, the one the wire carries (<see cref="NowPlaying.Volume"/>,
/// <see cref="WaveRemote.Level"/>), which Now playing draws as the wave's height (<see cref="WaveGeometry.AmplitudeFor"/>).
/// One crown detent is one of the kit's height steps; the watch's own music stream has its own steps, so a level is turned
/// into one of them and back.
/// </summary>
public static class WaveVolume
{
    /// <summary>The level drawn when nothing has said one yet.</summary>
    public const int Middle = 50;

    /// <summary>The wave's height for a level (clamped to 0–100).</summary>
    public static double AmplitudeFor(int level) => WaveGeometry.AmplitudeFor(Clamp(level) / (double)WaveLimits.Loudest);

    /// <summary>The level a wave's height stands for, the nearest whole one.</summary>
    public static int LevelFor(double amplitude)
    {
        var height = Math.Clamp(amplitude, WaveGeometry.Quietest, WaveGeometry.Loudest);
        return (int)Math.Round((height - WaveGeometry.Quietest) / (WaveGeometry.Loudest - WaveGeometry.Quietest) * WaveLimits.Loudest, MidpointRounding.AwayFromZero);
    }

    /// <summary>The level after the crown turns by <paramref name="detents"/> (negative is quieter): one height step a detent.</summary>
    public static int Nudge(int level, int detents) => LevelFor(WaveGeometry.Nudge(AmplitudeFor(level), detents));

    /// <summary>The watch's music stream's step for a level, on a stream of <paramref name="max"/> steps.</summary>
    public static int IndexFor(int level, int max) =>
        max <= 0 ? 0 : (int)Math.Round(Clamp(level) * max / (double)WaveLimits.Loudest, MidpointRounding.AwayFromZero);

    /// <summary>The level a stream step stands for.</summary>
    public static int LevelOf(int index, int max) =>
        max <= 0 ? 0 : (int)Math.Round(Math.Clamp(index, 0, max) * (double)WaveLimits.Loudest / max, MidpointRounding.AwayFromZero);

    private static int Clamp(int level) => Math.Clamp(level, 0, WaveLimits.Loudest);
}
