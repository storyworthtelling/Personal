namespace Codex.Domain.Audio;

/// <summary>
/// One log line per episode started: where it began and the saved place that put it there, so an episode that opens
/// partway through can be told from one that was left there. Never the episode's name or id.
/// </summary>
public static class PodcastStartLine
{
    public static string For(PlaybackProgress? saved, TimeSpan startedAt, DateTimeOffset now)
    {
        if (saved is null)
        {
            return "PODCAST START from the beginning: no saved place";
        }

        if (saved.IsComplete)
        {
            return "PODCAST START from the beginning: finished before";
        }

        var length = saved.Duration is { } duration ? $"{(long)duration.TotalSeconds} s" : "an unknown length";
        return $"PODCAST START at {(long)startedAt.TotalSeconds} s of {length}, saved {(long)(now - saved.UpdatedUtc).TotalMinutes} min ago";
    }
}
