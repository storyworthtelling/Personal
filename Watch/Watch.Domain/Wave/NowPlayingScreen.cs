namespace Watch.Domain.Wave;

/// <summary>Whose playback Now playing shows.</summary>
public enum ShownFrom
{
    /// <summary>Nothing playing anywhere, and nothing queued.</summary>
    Nothing,

    /// <summary>The watch's own player.</summary>
    Watch,

    /// <summary>The phone's player, as its last report said.</summary>
    Phone,

    /// <summary>Nothing playing: the item a tap would start, at the head of a queue.</summary>
    Queue,
}

/// <summary>
/// Everything Now playing is drawn from (P14 C3): the watch's own player as it is now, the phone's last report and how long ago
/// it was heard, the two queues and the library as the wrist holds them, whether the phone is near (over Bluetooth) and
/// reachable at all, whether the watch has headphones, the watch's own music volume (0 to 100), whether the first answers are
/// still on their way, and the sentence the last act left to say (null for none).
/// </summary>
public sealed record WaveScene(
    NowPlaying? Watch,
    NowPlaying? Phone,
    TimeSpan PhoneHeardAgo,
    WaveQueue Music,
    WaveQueue Podcasts,
    HeldLibrary Library,
    bool PhoneNear,
    bool PhoneReachable,
    bool Headphones,
    int Volume,
    bool Finding,
    string? Said);

/// <summary>
/// What Now playing draws (A19, A72, A73): whose it is, the item, its words, how far through it is (0 to 1, the bright part),
/// the volume (the wave's height), whether the wave lies flat (paused), is dimmed (it cannot play: it needs the phone, which is
/// away) or carries its title quietly (paused), the quiet line, and one sentence in the quiet line's place when there is one to
/// say. <paramref name="Now"/> and <paramref name="HeardAgo"/> are the playback shown, for a move.
/// </summary>
public sealed record NowPlayingFace(
    ShownFrom From,
    WaveMedium Medium,
    string? Item,
    NowPlaying? Now,
    TimeSpan HeardAgo,
    string? Title,
    string? Artist,
    TimeSpan Length,
    bool PhoneOnly,
    double Progress,
    int Volume,
    bool Flat,
    bool Dim,
    bool Quiet,
    WaveLine Line,
    string? Sentence);

/// <summary>
/// Now playing, decided (A19, A20, A62, A72, A73; mock: Now playing, Paused, Next track, Playing on the phone, A streamed track
/// with the phone away). What shows: the watch's own playback while it plays, else the phone's while it plays, else whichever
/// holds a paused item (the watch first), else the item at the head of a queue (music first) that a tap would start, else
/// nothing. A streamed track looks no different from an owned one: only the quiet line says where it plays (A73).
/// </summary>
public static class NowPlayingScreen
{
    public static NowPlayingFace Of(WaveScene scene)
    {
        var (from, now, heardAgo) = Pick(scene);
        if (from == ShownFrom.Nothing)
        {
            var sentence = scene.Said ?? (scene.Finding ? WaveWords.Finding : !scene.PhoneReachable ? WaveWords.PhoneAway : WaveWords.NothingQueued);
            return new NowPlayingFace(
                ShownFrom.Nothing, WaveMedium.Music, null, null, TimeSpan.Zero, null, null, TimeSpan.Zero, false, 0, scene.Volume,
                Flat: true, Dim: false, Quiet: true, WaveLine.None, sentence);
        }

        var (medium, item, position, playing, volume) = from == ShownFrom.Queue
            ? Cued(scene)
            : (now!.Medium, now.Item, PlaybackOwner.Where(now, heardAgo, scene.Library.Item(now.Item)?.Length), now.Playing, now.Volume);
        var known = scene.Library.Item(item);
        var phoneOnly = known?.Phone ?? false;
        var length = known?.Length ?? TimeSpan.Zero;

        // A track only the phone plays, with the phone away, is dimmed and still, and says so (A62, A73); playing or not.
        var dim = phoneOnly && !scene.PhoneNear && from != ShownFrom.Phone;
        var progress = dim || known is null || length <= TimeSpan.Zero ? 0 : Math.Clamp(position / length, 0, 1);
        var line = playing
            ? PlaybackOwner.Line(now!.Player, phoneOnly, scene.PhoneNear)
            : phoneOnly && !scene.PhoneNear ? WaveLine.NeedsPhone : WaveLine.None;
        var said = scene.Said ?? (known is null ? WaveWords.Finding : null);

        return new NowPlayingFace(
            from, medium, item, now, heardAgo, known?.Title, known?.Artist, length, phoneOnly, progress, volume,
            Flat: !playing, Dim: dim, Quiet: !playing, said is null ? line : WaveLine.None, said);
    }

    // Whose playback shows: playing before paused, the watch before the phone, and with neither the head of a queue.
    private static (ShownFrom From, NowPlaying? Now, TimeSpan HeardAgo) Pick(WaveScene scene)
    {
        if (scene.Watch is { Playing: true } watching)
        {
            return (ShownFrom.Watch, watching, TimeSpan.Zero);
        }
        if (scene.Phone is { Playing: true } phoning)
        {
            return (ShownFrom.Phone, phoning, scene.PhoneHeardAgo);
        }
        if (scene.Watch is { } watch)
        {
            return (ShownFrom.Watch, watch, TimeSpan.Zero);
        }
        if (scene.Phone is { } phone)
        {
            return (ShownFrom.Phone, phone, scene.PhoneHeardAgo);
        }
        return Head(scene) is null ? (ShownFrom.Nothing, null, TimeSpan.Zero) : (ShownFrom.Queue, null, TimeSpan.Zero);
    }

    // The item a tap would start: the music queue's first, else the podcast queue's, from its resume point, paused.
    private static (WaveMedium Medium, string Item, TimeSpan Position, bool Playing, int Volume) Cued(WaveScene scene)
    {
        var (medium, entry) = Head(scene)!.Value;
        return (medium, entry.Id, entry.Resume, false, scene.Volume);
    }

    internal static (WaveMedium Medium, QueueEntry Entry)? Head(WaveScene scene)
    {
        if (scene.Music.Items.Count > 0)
        {
            return (WaveMedium.Music, scene.Music.Items[0]);
        }
        if (scene.Podcasts.Items.Count > 0)
        {
            return (WaveMedium.Podcast, scene.Podcasts.Items[0]);
        }
        return null;
    }
}
