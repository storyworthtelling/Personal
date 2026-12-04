namespace Watch.Domain.Wave;

/// <summary>
/// The library as the phone sent it (P14 C4, W-6.1.6): its tracks, playlists and podcast episodes, each in Score's own order,
/// held in memory for browse and search. Names, never where a track lives (A73).
/// </summary>
public sealed record LibraryShelves(IReadOnlyList<WaveTrack> Tracks, IReadOnlyList<WavePlaylist> Playlists, IReadOnlyList<WaveEpisode> Episodes)
{
    public static LibraryShelves Empty { get; } = new([], [], []);

    public override string ToString() => $"LibraryShelves {{ {Tracks.Count} tracks, {Playlists.Count} playlists, {Episodes.Count} episodes }}";
}

/// <summary>One part of the library gathered whole, from one edition.</summary>
public sealed record GatheredPart(LibraryPart Part, string Edition, LibraryShelves Shelves);

/// <summary>A part gathered whole, or what stood in the way of it.</summary>
public sealed record PartFetch(GatheredPart? Gathered, WaveTrouble? Trouble);
