namespace Watch.Domain.Wave;

/// <summary>
/// A message on one of Wave's contracts (plan §2.5, P14 E6, chunk C1): Score on the phone and Wave on the watch, over the
/// Data Layer. Each knows the path it travels on; <see cref="WaveCodec"/> writes every one with an integer <c>v</c> and
/// refuses one it cannot read. The merged-library rule (A73) holds on the wire: no message names where a track lives or
/// what service carries it. A track that plays through the phone alone says so as one flag (<see cref="WaveTrack.Phone"/>),
/// which the wrist needs in order to say "Needs your phone nearby", and nothing more. Titles and names cross on
/// <c>wave/library</c> only; the log lines (<see cref="WaveLogLines"/>) never carry any of them.
/// </summary>
public abstract record WaveMessage
{
    /// <summary>The Data Layer path this message travels on (<see cref="WatchIdentity"/>).</summary>
    public abstract string Path { get; }
}

/// <summary>Which of Score's two queues (music, podcasts): each survives the other (Score's <c>QueueStore</c>).</summary>
public enum WaveMedium
{
    Music,
    Podcast,
}

/// <summary>One of the two devices.</summary>
public enum WaveSide
{
    Phone,
    Watch,
}

// ---- wave/library ----

/// <summary>Which part of the library a page holds.</summary>
public enum LibraryPart
{
    Tracks,
    Playlists,
    Episodes,
}

/// <summary>Wave asking for one page of one part of the library, from the first (0).</summary>
public sealed record LibraryAsk(LibraryPart Part, int Page) : WaveMessage
{
    public override string Path => WatchIdentity.WaveLibraryPath;
}

/// <summary>
/// One track of the merged library (A17, A73), by an opaque id (<see cref="WaveIds.Track"/>), with its tags as the phone
/// read them (any may be empty: the wrist says its own words for a missing one), its track and disc numbers (0 unknown),
/// its length and its tempo (<paramref name="Bpm"/>, 0 unknown, for cadence, W-6.1.9). <paramref name="Phone"/> is true for
/// a track that plays only through the phone (A62): a streamed one. It is the only difference the wire carries between a
/// streamed track and one the owner has, and it names nothing (A73).
/// </summary>
public sealed record WaveTrack(
    string Id, string Title, string Artist, string Album, string AlbumArtist, string Genre, int Number, int Disc, TimeSpan Length, int Bpm, bool Phone);

/// <summary>
/// Score's answer: one page of the library's tracks, in Score's own order. <paramref name="Pages"/> says how many there are,
/// and <paramref name="Edition"/> (<see cref="WaveIds.Edition"/>) which state of the library they were cut from, so the wrist
/// gathers pages that belong together and starts again when the library changed under it (as Dash's Rolodex does).
/// </summary>
public sealed record LibraryTracks(int Page, int Pages, string Edition, IReadOnlyList<WaveTrack> Tracks) : WaveMessage
{
    public override string Path => WatchIdentity.WaveLibraryPath;
}

/// <summary>One playlist: its name and its tracks by id, in order (at most <see cref="WaveLimits.PlaylistTracks"/>).</summary>
public sealed record WavePlaylist(string Id, string Name, IReadOnlyList<string> Tracks);

/// <summary>Score's answer: one page of the playlists, as <see cref="LibraryTracks"/>.</summary>
public sealed record LibraryPlaylists(int Page, int Pages, string Edition, IReadOnlyList<WavePlaylist> Playlists) : WaveMessage
{
    public override string Path => WatchIdentity.WaveLibraryPath;
}

/// <summary>
/// One podcast episode: its id (<see cref="WaveIds.Episode"/>), its show by id and title, its own title, when it was
/// published, its length (zero when the feed did not say) and whether the owner has heard it.
/// </summary>
public sealed record WaveEpisode(string Id, string Show, string ShowTitle, string Title, DateTimeOffset Published, TimeSpan Length, bool Played);

/// <summary>Score's answer: one page of the subscribed shows' episodes, newest first, as <see cref="LibraryTracks"/>.</summary>
public sealed record LibraryEpisodes(int Page, int Pages, string Edition, IReadOnlyList<WaveEpisode> Episodes) : WaveMessage
{
    public override string Path => WatchIdentity.WaveLibraryPath;
}

// ---- wave/queue ----

/// <summary>Wave asking for one of the two queues.</summary>
public sealed record QueueAsk(WaveMedium Medium) : WaveMessage
{
    public override string Path => WatchIdentity.WaveQueuePath;
}

/// <summary>
/// One item of a queue: a track or an episode by its id, and its resume point (<paramref name="Resume"/>) with when it was
/// taken (<paramref name="ResumeAt"/>), so each side's latest resume point survives a merge (A18). Never played: zero, at
/// the epoch.
/// </summary>
public sealed record QueueEntry(string Id, TimeSpan Resume, DateTimeOffset ResumeAt);

/// <summary>
/// The one queue both devices hold (A18): its items in order, and the edit it is (<paramref name="Revision"/>, one past the
/// last edit the side that made it had heard; <paramref name="By"/> and <paramref name="At"/>, who made it and when). Either
/// side sends its own; <see cref="QueueMerge"/> makes the one both hold.
/// </summary>
public sealed record WaveQueue(WaveMedium Medium, IReadOnlyList<QueueEntry> Items, long Revision, WaveSide By, DateTimeOffset At) : WaveMessage
{
    public override string Path => WatchIdentity.WaveQueuePath;
}

// ---- wave/position ----

/// <summary>Wave asking what is playing.</summary>
public sealed record PositionAsk : WaveMessage
{
    public override string Path => WatchIdentity.WavePositionPath;
}

/// <summary>
/// What is playing (A20): on which device (<paramref name="Player"/>), from which queue, which item, how far in, whether it
/// is playing or paused, at what speed (<paramref name="Rate"/>, thousandths: 1000 is as recorded) and how loud on the
/// device playing it (<paramref name="Volume"/>, 0 to 100, which Wave draws as the wave's height, A72).
/// </summary>
public sealed record NowPlaying(WaveSide Player, WaveMedium Medium, string Item, TimeSpan Position, bool Playing, int Rate, int Volume);

/// <summary>
/// The device playing says where it is (<paramref name="Now"/>, or null when nothing plays), as one more of a run of reports
/// (<paramref name="Seq"/>, one past the last either side had heard, so the newest wins across a move whatever the two
/// clocks say), made at <paramref name="At"/> by the sender's clock.
/// </summary>
public sealed record WavePosition(NowPlaying? Now, long Seq, DateTimeOffset At) : WaveMessage
{
    public override string Path => WatchIdentity.WavePositionPath;
}

// ---- wave/remote ----

/// <summary>What one device asks the other's player to do (A19, A20).</summary>
public enum RemoteCommand
{
    Play,
    Pause,
    Next,
    Previous,
    Seek,
    Volume,

    /// <summary>Move playback to the side <see cref="WaveRemote.To"/> names, mid-song, with one tap (A20).</summary>
    Move,
}

/// <summary>
/// A control from one device for the player on the other (A20), named by the sender (<paramref name="Id"/>, its own act
/// id) so a control heard twice is done once. Each command carries exactly what it needs: <see cref="Item"/> and
/// <see cref="Medium"/> together, for a play that starts a queue item from its resume point; <see cref="Position"/> for a
/// seek; <see cref="Level"/> (0 to 100) for the volume; <see cref="To"/> for a move.
/// </summary>
public sealed record WaveRemote(string Id, RemoteCommand Command) : WaveMessage
{
    public override string Path => WatchIdentity.WaveRemotePath;

    public string? Item { get; init; }

    public WaveMedium? Medium { get; init; }

    public TimeSpan? Position { get; init; }

    public int? Level { get; init; }

    public WaveSide? To { get; init; }
}

/// <summary>How a control went.</summary>
public enum RemoteOutcome
{
    /// <summary>The player did it.</summary>
    Done,

    /// <summary>Nothing is playing or queued for it to act on.</summary>
    Nothing,

    /// <summary>The item named is in no queue the player has.</summary>
    Unknown,

    /// <summary>The player could not.</summary>
    Failed,
}

/// <summary>The player's answer to a control, on the same path, by the control's own id.</summary>
public sealed record RemoteDone(string Id, RemoteOutcome Outcome) : WaveMessage
{
    public override string Path => WatchIdentity.WaveRemotePath;
}

// ---- wave/signals ----

/// <summary>How the owner treated a track on the wrist: Score's own passive signals (no ratings), for the taste profile.</summary>
public enum WaveSignal
{
    Completed,
    Skipped,
    Replayed,
    FromAlbum,
    FromShuffle,
}

/// <summary>
/// One thing the wrist heard: the track by id, the signal, the owner's local hour (0 to 23), the listening sitting it
/// belongs to (<paramref name="Session"/>, the wrist's own name for it) and when.
/// </summary>
public sealed record WaveHeard(string Track, WaveSignal Signal, int Hour, string Session, DateTimeOffset At);

/// <summary>Wave telling Score what it heard (A18), as one batch named by the wrist (<paramref name="Id"/>).</summary>
public sealed record WaveSignals(string Id, IReadOnlyList<WaveHeard> Heard) : WaveMessage
{
    public override string Path => WatchIdentity.WaveSignalsPath;
}

/// <summary>Score's answer: the batch by its id, and how many of it Score kept, so the wrist lets the batch go.</summary>
public sealed record SignalsKept(string Id, int Count) : WaveMessage
{
    public override string Path => WatchIdentity.WaveSignalsPath;
}

// ---- wave/settings ----

/// <summary>Wave asking for the phone's playback settings.</summary>
public sealed record SettingsAsk : WaveMessage
{
    public override string Path => WatchIdentity.WaveSettingsPath;
}

/// <summary>One show's own speed (thousandths) and skip-silence, where the owner set them apart from the default.</summary>
public sealed record ShowSettings(string Show, int Rate, bool SkipSilence);

/// <summary>
/// The phone's playback settings (A18): the default speed and skip-silence, each show's own, and the equalizer the phone
/// has in force (on or off, and a gain per band in millibels, the unit Android's equalizer takes). The wrist adopts the
/// curve only where its own equalizer has the same number of bands.
/// </summary>
public sealed record WaveSettings(int Rate, bool SkipSilence, IReadOnlyList<ShowSettings> Shows, bool Equalizer, IReadOnlyList<int> Bands) : WaveMessage
{
    public override string Path => WatchIdentity.WaveSettingsPath;
}

// ---- wave/art ----

/// <summary>Wave asking for the small square of a track's or an episode's art (A55), by its id.</summary>
public sealed record ArtAsk(string Id) : WaveMessage
{
    public override string Path => WatchIdentity.WaveArtPath;
}

/// <summary>Score's answer: the art, shrunk and re-encoded on the phone as a JPEG of at most <see cref="WaveLimits.ArtBytes"/>.</summary>
public sealed record WaveArt(string Id, byte[] Jpeg) : WaveMessage
{
    public override string Path => WatchIdentity.WaveArtPath;
}
