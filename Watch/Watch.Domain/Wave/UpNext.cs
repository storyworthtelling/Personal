namespace Watch.Domain.Wave;

/// <summary>One row of Up next: the item, its words, and a quieter line under them.</summary>
public sealed record UpNextRow(string Id, string Label, string Detail);

/// <summary>
/// Up next (P14 C4; mock: Podcasts): what the queue plays after the item playing (the whole queue with nothing playing, or it no
/// longer queued), a song as its title over its artist, an episode as its show over its title and the time left from its resume
/// point. An item the library doesn't hold yet is untitled.
/// </summary>
public static class UpNext
{
    /// <summary>What a row offers: play it now, or take it out of the queue (undo-first).</summary>
    public static readonly IReadOnlyList<ItemChoice> Choices = [ItemChoice.Play, ItemChoice.Remove];

    public static IReadOnlyList<UpNextRow> Rows(WaveQueue queue, HeldLibrary library, string? playing)
    {
        var at = playing is null ? -1 : queue.Items.ToList().FindIndex(item => item.Id == playing);
        return queue.Items.Skip(at + 1).Select(item => Row(item, library)).ToList();
    }

    private static UpNextRow Row(QueueEntry item, HeldLibrary library)
    {
        if (library.Track(item.Id) is { } track)
        {
            return new UpNextRow(item.Id, WaveBrowse.Title(track), WaveBrowse.ArtistOf(track));
        }
        if (library.Episode(item.Id) is { } episode)
        {
            var title = string.IsNullOrWhiteSpace(episode.Title) ? WaveWords.Untitled : episode.Title.Trim();
            var resume = PodcastPlayback.ResumeFrom(item.Resume, episode.Length);
            var left = episode.Length <= TimeSpan.Zero ? null
                : resume > TimeSpan.Zero ? WaveWords.Left(episode.Length - resume)
                : Storyworthtelling.Time.Quantities.Duration(episode.Length);
            return new UpNextRow(item.Id, WaveBrowse.ShowOf(episode), left is null ? title : $"{title} · {left}");
        }
        return new UpNextRow(item.Id, WaveWords.Untitled, string.Empty);
    }
}
