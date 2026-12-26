namespace Watch.Domain.Wave;

/// <summary>How an item plays on the wrist: its speed (thousandths of recorded) and whether silences are skipped.</summary>
public sealed record WristSpeed(int Rate, bool SkipSilence);

/// <summary>
/// Podcasts on the wrist (P14 C4, W-6.1.3, A18): an episode plays at the speed and skip-silence the phone set for its show,
/// else the phone's own (<c>wave/settings</c>), and starts from its resume point in the shared queue unless it was all but
/// finished. Music always plays as recorded, with no skipping (owner's ruling, Dec 2026). With no settings heard yet, an
/// episode keeps the rate given.
/// </summary>
public static class PodcastPlayback
{
    /// <summary>A resume point this close to the end is a finished episode, started again rather than ending at once.</summary>
    public static readonly TimeSpan Finished = TimeSpan.FromSeconds(30);

    public static WristSpeed For(WaveMedium medium, string? show, WaveSettings? settings, int rate)
    {
        if (medium != WaveMedium.Podcast)
        {
            return new WristSpeed(PlaybackRate.Recorded, false);
        }
        if (settings is null)
        {
            return new WristSpeed(Clamp(rate), false);
        }
        var own = show is null ? null : settings.Shows.FirstOrDefault(each => each.Show == show);
        return own is null ? new WristSpeed(Clamp(settings.Rate), settings.SkipSilence) : new WristSpeed(Clamp(own.Rate), own.SkipSilence);
    }

    /// <summary>Where an item starts: its resume point, the start for one all but finished or a point before it, kept with no length known.</summary>
    public static TimeSpan ResumeFrom(TimeSpan resume, TimeSpan length)
    {
        if (resume <= TimeSpan.Zero)
        {
            return TimeSpan.Zero;
        }
        return length > TimeSpan.Zero && resume >= length - Finished ? TimeSpan.Zero : resume;
    }

    private static int Clamp(int rate) => Math.Clamp(rate, WaveLimits.SlowestRate, WaveLimits.FastestRate);
}
