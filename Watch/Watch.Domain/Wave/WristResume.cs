namespace Watch.Domain.Wave;

/// <summary>Where the player was in an item at its last tick.</summary>
public sealed record ResumeTick(string Item, TimeSpan Position)
{
    public override string ToString() => "ResumeTick { [an item and a point] }";
}

/// <summary>
/// The wrist's resume points (the release C fix round, findings 2 and 9). The item the player moves on to starts at its point
/// in the shared queue, as a start does (<see cref="PodcastPlayback.ResumeFrom"/>); the item being left keeps the point its
/// last tick saw, since by the time the player says it moved on its position is the new item's; nothing is kept or told in an
/// item's first seconds, since a point of about nothing, taken later, would win the merge over a real one (Score's progress
/// book takes it through <c>WaveQueues.Heard</c>); and while an episode plays its point is told every few minutes, so a watch
/// that dies mid-episode loses minutes, not the hour.
/// </summary>
public static class WristResume
{
    /// <summary>An item's first seconds: a point inside them is no point (chosen).</summary>
    public static readonly TimeSpan FirstSeconds = TimeSpan.FromSeconds(10);

    /// <summary>How often an episode playing on the watch tells its point (chosen).</summary>
    public static readonly TimeSpan EpisodeEvery = TimeSpan.FromMinutes(3);

    /// <summary>Where <paramref name="item"/> starts when the player moves on to it: its point in <paramref name="queue"/>.</summary>
    public static TimeSpan StartAt(WaveQueue queue, string item, TimeSpan length)
    {
        var resume = queue.Items.FirstOrDefault(entry => string.Equals(entry.Id, item, StringComparison.Ordinal))?.Resume ?? TimeSpan.Zero;
        return PodcastPlayback.ResumeFrom(resume, length);
    }

    /// <summary>Whether a point is worth keeping and telling: past an item's first seconds.</summary>
    public static bool Worth(TimeSpan position) => position >= FirstSeconds;

    /// <summary>
    /// The point kept for the item being left when the player moved on to <paramref name="arrived"/>: the last tick's, when it
    /// was another item's and worth keeping; else none.
    /// </summary>
    public static ResumeTick? Leaving(ResumeTick? lastTick, string? arrived) =>
        lastTick is { } tick && !string.Equals(tick.Item, arrived, StringComparison.Ordinal) && Worth(tick.Position) ? tick : null;

    /// <summary>Whether an episode playing at <paramref name="position"/> tells its point now: every <see cref="EpisodeEvery"/>.</summary>
    public static bool Due(WaveMedium medium, TimeSpan position, DateTimeOffset? lastTold, DateTimeOffset now) =>
        medium == WaveMedium.Podcast && Worth(position) && (lastTold is not { } told || now - told >= EpisodeEvery);
}
