using Watch.Domain.Wave;

namespace Watch.Tests.Wave;

/// <summary>
/// One message of each shape Wave's contracts carry, with invented music (The Juniper Trio, Robin Hale) and invented shows
/// (The Long Field, Kitchen Science), and literal ids in the shape <see cref="WaveIds"/> writes, so the fixtures stand on
/// their own. <see cref="Streamed"/> is a track that plays only through the phone; nothing else marks it.
/// </summary>
internal static class WaveFixtures
{
    public const string FieldNotes = "t0123456789abcdef";
    public const string LowTide = "t1111111111111111";
    public const string HarborLights = "t2222222222222222";
    public const string RoadTrip = "l0123456789abcdef";
    public const string LongField = "s0123456789abcdef";
    public const string KitchenScience = "s1111111111111111";
    public const string Episode42 = "p0123456789abcdef";
    public const string Bread = "p1111111111111111";
    public const string Edition = "e0123456789abcdef";

    public static readonly DateTimeOffset T0 = new(2026, 11, 28, 16, 20, 0, 0, TimeSpan.Zero);

    /// <summary>The start of a JPEG (its SOI marker, then an APP0 marker) and a few bytes: not a picture, but a JPEG's shape.</summary>
    public static readonly byte[] Jpeg = [0xFF, 0xD8, 0xFF, 0xE0, 0x00, 0x10, 0x4A, 0x46, 0x49, 0x46, 0x00, 0x01, 0xFF, 0xD9];

    public static readonly WaveTrack Owned =
        new(FieldNotes, "Field Notes", "The Juniper Trio", "Low Country", "The Juniper Trio", "Folk", 1, 1, TimeSpan.FromSeconds(222), 118, Phone: false);

    public static readonly WaveTrack Second =
        new(LowTide, "Low Tide", "The Juniper Trio", "Low Country", "The Juniper Trio", "Folk", 2, 1, TimeSpan.FromSeconds(251), 0, Phone: false);

    /// <summary>A streamed track: it plays only through the phone, and the wire says so by one flag alone (A62, A73).</summary>
    public static readonly WaveTrack Streamed =
        new(HarborLights, "Harbor Lights", "Robin Hale", "Coastline", "Robin Hale", "Indie", 4, 1, TimeSpan.FromSeconds(245), 0, Phone: true);

    public static readonly WaveEpisode Episode =
        new(Episode42, LongField, "The Long Field", "Episode 42", T0.AddDays(-2), TimeSpan.FromMinutes(52), Played: false);

    public static readonly WaveQueue MusicQueue = new(
        WaveMedium.Music,
        [
            new QueueEntry(FieldNotes, TimeSpan.FromSeconds(90), T0.AddMinutes(-3)),
            new QueueEntry(LowTide, TimeSpan.Zero, DateTimeOffset.UnixEpoch),
            new QueueEntry(HarborLights, TimeSpan.Zero, DateTimeOffset.UnixEpoch),
        ],
        Revision: 3,
        WaveSide.Watch,
        T0);

    public static readonly WaveQueue PodcastQueue = new(
        WaveMedium.Podcast,
        [
            new QueueEntry(Episode42, TimeSpan.FromMinutes(14), T0.AddHours(-20)),
            new QueueEntry(Bread, TimeSpan.Zero, DateTimeOffset.UnixEpoch),
        ],
        Revision: 12,
        WaveSide.Phone,
        T0.AddHours(-1));

    public static readonly Dictionary<string, WaveMessage> Messages = new(StringComparer.Ordinal)
    {
        ["tracks ask"] = new LibraryAsk(LibraryPart.Tracks, 0),
        ["playlists ask"] = new LibraryAsk(LibraryPart.Playlists, 2),
        ["episodes ask"] = new LibraryAsk(LibraryPart.Episodes, 0),
        ["tracks"] = new LibraryTracks(0, 3, Edition, [Owned, Second, Streamed]),
        ["no tracks"] = new LibraryTracks(0, 1, Edition, []),
        ["blank tags"] = new LibraryTracks(1, 3, Edition, [new WaveTrack(LowTide, "", "", "", "", "", 0, 0, TimeSpan.Zero, 0, Phone: false)]),
        ["playlists"] = new LibraryPlaylists(0, 1, Edition, [new WavePlaylist(RoadTrip, "Road trip", [LowTide, FieldNotes, HarborLights])]),
        ["episodes"] = new LibraryEpisodes(0, 1, Edition,
            [Episode, new WaveEpisode(Bread, KitchenScience, "Kitchen Science", "Bread, again", T0.AddDays(-5), TimeSpan.Zero, Played: true)]),
        ["queue ask"] = new QueueAsk(WaveMedium.Podcast),
        ["music queue"] = MusicQueue,
        ["podcast queue"] = PodcastQueue,
        ["empty queue"] = new WaveQueue(WaveMedium.Music, [], 0, WaveSide.Phone, DateTimeOffset.UnixEpoch),
        ["position ask"] = new PositionAsk(),
        ["playing"] = new WavePosition(new NowPlaying(WaveSide.Phone, WaveMedium.Music, FieldNotes, TimeSpan.FromSeconds(90), true, 1000, 60), 7, T0),
        ["paused episode"] = new WavePosition(new NowPlaying(WaveSide.Watch, WaveMedium.Podcast, Episode42, TimeSpan.FromMinutes(20), false, 1500, 40), 8, T0),
        ["nothing playing"] = new WavePosition(null, 9, T0),
        ["play"] = new WaveRemote("ctl-1", RemoteCommand.Play),
        ["play an item"] = new WaveRemote("ctl-2", RemoteCommand.Play) { Item = Episode42, Medium = WaveMedium.Podcast },
        ["pause"] = new WaveRemote("ctl-3", RemoteCommand.Pause),
        ["next"] = new WaveRemote("ctl-4", RemoteCommand.Next),
        ["previous"] = new WaveRemote("ctl-5", RemoteCommand.Previous),
        ["seek"] = new WaveRemote("ctl-6", RemoteCommand.Seek) { Position = TimeSpan.FromSeconds(120) },
        ["volume"] = new WaveRemote("ctl-7", RemoteCommand.Volume) { Level = 35 },
        ["move"] = new WaveRemote("ctl-8", RemoteCommand.Move) { To = WaveSide.Watch },
        ["done"] = new RemoteDone("ctl-1", RemoteOutcome.Done),
        ["unknown item"] = new RemoteDone("ctl-2", RemoteOutcome.Unknown),
        ["signals"] = new WaveSignals("heard-1",
        [
            new WaveHeard(FieldNotes, WaveSignal.Completed, 7, "sitting-1", T0.AddMinutes(-9)),
            new WaveHeard(LowTide, WaveSignal.Skipped, 7, "sitting-1", T0.AddMinutes(-5)),
            new WaveHeard(HarborLights, WaveSignal.FromShuffle, 7, "sitting-1", T0),
        ]),
        ["kept"] = new SignalsKept("heard-1", 3),
        ["settings ask"] = new SettingsAsk(),
        ["settings"] = new WaveSettings(1000, false, [new ShowSettings(LongField, 1500, true)], true, [300, 0, -150, 0, 450]),
        ["no settings of their own"] = new WaveSettings(1200, true, [], false, []),
        ["art ask"] = new ArtAsk(FieldNotes),
        ["art"] = new WaveArt(Episode42, Jpeg),
    };

    public static IEnumerable<object[]> Names() => Messages.Keys.Select(name => new object[] { name });
}
