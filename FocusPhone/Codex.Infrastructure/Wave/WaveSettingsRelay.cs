using Codex.Domain.Audio;
using Codex.Domain.Music;
using Watch.Domain.Wave;

namespace Codex.Infrastructure.Wave;

/// <summary>
/// The phone's playback settings for the wrist (A18, P14 C2): the default speed and skip-silence, each show the owner set
/// apart from the default (by its digest), and the equalizer curve in force, on or off, a band at a time in millibels.
/// Speeds go as thousandths within Score's own 0.5× to 3×, at most <see cref="WaveLimits.Shows"/> shows in their feeds'
/// order, at most <see cref="WaveLimits.Bands"/> bands, each held to <see cref="WaveLimits.BandGain"/>.
/// </summary>
public static class WaveSettingsRelay
{
    public static WaveSettings From(PlaybackSettingsSnapshot playback, EqualizerSettings? equalizer)
    {
        var standard = playback.Default;
        var shows = playback.PerFeed
            .Where(show => Rate(show.Value.Speed) != Rate(standard.Speed) || show.Value.SkipSilence != standard.SkipSilence)
            .OrderBy(show => show.Key, StringComparer.Ordinal)
            .Take(WaveLimits.Shows)
            .Select(show => new ShowSettings(WaveIds.Show(show.Key), Rate(show.Value.Speed), show.Value.SkipSilence))
            .ToList();
        var bands = equalizer is null
            ? []
            : equalizer.BandGains.Take(WaveLimits.Bands).Select(gain => Math.Clamp((int)gain, -WaveLimits.BandGain, WaveLimits.BandGain)).ToList();
        return new WaveSettings(Rate(standard.Speed), standard.SkipSilence, shows, equalizer?.Enabled ?? false, bands);
    }

    /// <summary>A speed as thousandths, within the wire's range.</summary>
    public static int Rate(float speed) =>
        float.IsFinite(speed)
            ? (int)Math.Clamp(Math.Round(speed * 1000.0), WaveLimits.SlowestRate, WaveLimits.FastestRate)
            : 1000;
}
