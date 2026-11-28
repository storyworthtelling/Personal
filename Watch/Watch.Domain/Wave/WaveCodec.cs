using System.Text.Encodings.Web;
using System.Text.Json;
using Watch.Domain.Dash;
using Watch.Domain.Updates;

namespace Watch.Domain.Wave;

/// <summary>
/// Wave's message codec (plan §2.5, P14 C1): UTF-8 JSON with an integer <c>v</c> and a <c>kind</c>, one shape per contract,
/// read for the path it arrived on. Stricter than Dash's, as the handed-over token's is: each kind carries exactly its own
/// fields, once each, so nothing rides beside a track by any name, and the merged-library rule (A73) cannot be broken by a
/// field the codec did not know. A newer <c>v</c> is refused before anything else is read; a missing, mistyped, duplicated,
/// unknown, over-long or out-of-range field, or a message over <see cref="WaveLimits.MaxBytes"/>, refuses the whole message.
/// </summary>
public static class WaveCodec
{
    /// <summary>The version both ends write and read.</summary>
    public const int Version = 1;

    // Wire words, frozen: the envelope and the kinds.
    public const string VersionField = "v";
    public const string KindField = "kind";
    public const string AskKind = "ask";
    public const string TracksKind = "tracks";
    public const string PlaylistsKind = "playlists";
    public const string EpisodesKind = "episodes";
    public const string QueueKind = "queue";
    public const string PositionKind = "position";
    public const string RemoteKind = "remote";
    public const string DoneKind = "done";
    public const string SignalsKind = "signals";
    public const string KeptKind = "kept";
    public const string SettingsKind = "settings";
    public const string ArtKind = "art";

    // Wire words, frozen: the fields.
    public const string PartField = "part";
    public const string PageField = "page";
    public const string PagesField = "pages";
    public const string EditionField = "edition";
    public const string TracksField = "tracks";
    public const string PlaylistsField = "playlists";
    public const string EpisodesField = "episodes";
    public const string IdField = "id";
    public const string TitleField = "title";
    public const string ArtistField = "artist";
    public const string AlbumField = "album";
    public const string AlbumArtistField = "albumArtist";
    public const string GenreField = "genre";
    public const string NumberField = "number";
    public const string DiscField = "disc";
    public const string LengthField = "length";
    public const string BpmField = "bpm";
    public const string PhoneField = "phone";
    public const string NameField = "name";
    public const string ShowField = "show";
    public const string ShowTitleField = "showTitle";
    public const string PublishedField = "published";
    public const string PlayedField = "played";
    public const string MediumField = "medium";
    public const string ItemsField = "items";
    public const string ResumeField = "resume";
    public const string ResumeAtField = "resumeAt";
    public const string RevisionField = "revision";
    public const string ByField = "by";
    public const string AtField = "at";
    public const string PlayerField = "player";
    public const string ItemField = "item";
    public const string PositionField = "position";
    public const string PlayingField = "playing";
    public const string RateField = "rate";
    public const string VolumeField = "volume";
    public const string SeqField = "seq";
    public const string CommandField = "command";
    public const string LevelField = "level";
    public const string ToField = "to";
    public const string OutcomeField = "outcome";
    public const string HeardField = "heard";
    public const string TrackField = "track";
    public const string SignalField = "signal";
    public const string HourField = "hour";
    public const string SessionField = "session";
    public const string CountField = "count";
    public const string SkipSilenceField = "skipSilence";
    public const string ShowsField = "shows";
    public const string EqualizerField = "equalizer";
    public const string BandsField = "bands";
    public const string JpegField = "jpeg";

    // Wire words, frozen, in each enum's order.
    private static readonly string[] MediumWords = ["music", "podcast"];
    private static readonly string[] SideWords = ["phone", "watch"];
    private static readonly string[] PartWords = ["tracks", "playlists", "episodes"];
    private static readonly string[] CommandWords = ["play", "pause", "next", "previous", "seek", "volume", "move"];
    private static readonly string[] OutcomeWords = ["done", "nothing", "unknown", "failed"];
    private static readonly string[] SignalWords = ["completed", "skipped", "replayed", "album", "shuffle"];

    // Each kind's whole set of fields: the envelope's, then its own. A field not named here refuses the message.
    private static readonly string[] Envelope = [VersionField, KindField];
    private static readonly string[] PageFields = [PageField, PagesField, EditionField];
    private static readonly string[] TrackFields =
        [IdField, TitleField, ArtistField, AlbumField, AlbumArtistField, GenreField, NumberField, DiscField, LengthField, BpmField, PhoneField];
    private static readonly string[] PlaylistFields = [IdField, NameField, TracksField];
    private static readonly string[] EpisodeFields = [IdField, ShowField, ShowTitleField, TitleField, PublishedField, LengthField, PlayedField];
    private static readonly string[] EntryFields = [IdField, ResumeField, ResumeAtField];
    private static readonly string[] NowFields = [PlayerField, MediumField, ItemField, PositionField, PlayingField, RateField, VolumeField];
    private static readonly string[] HeardFields = [TrackField, SignalField, HourField, SessionField, AtField];
    private static readonly string[] ShowSettingFields = [ShowField, RateField, SkipSilenceField];

    // The latest instant a DateTimeOffset holds, in Unix milliseconds.
    private const long LastInstant = 253_402_300_799_999;

    // Every character a library can hold is written as itself, not as \uXXXX, so a page keeps to its budget. This is JSON
    // between two of the suite's own apps, never HTML, which is the only place the relaxed escaping is unsafe.
    private static readonly JsonWriterOptions Writing = new() { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    private static readonly long LongestLength = (long)WaveLimits.Length.TotalMilliseconds;

    public static byte[] Encode(WaveMessage message)
    {
        using var json = new MemoryStream();
        using (var writer = new Utf8JsonWriter(json, Writing))
        {
            writer.WriteStartObject();
            writer.WriteNumber(VersionField, Version);
            switch (message)
            {
                case LibraryAsk ask:
                    writer.WriteString(KindField, AskKind);
                    writer.WriteString(PartField, Word(ask.Part));
                    writer.WriteNumber(PageField, ask.Page);
                    break;
                case LibraryTracks tracks:
                    writer.WriteString(KindField, TracksKind);
                    WritePage(writer, tracks.Page, tracks.Pages, tracks.Edition);
                    WriteItems(writer, TracksField, tracks.Tracks, WriteTrack);
                    break;
                case LibraryPlaylists playlists:
                    writer.WriteString(KindField, PlaylistsKind);
                    WritePage(writer, playlists.Page, playlists.Pages, playlists.Edition);
                    WriteItems(writer, PlaylistsField, playlists.Playlists, WritePlaylist);
                    break;
                case LibraryEpisodes episodes:
                    writer.WriteString(KindField, EpisodesKind);
                    WritePage(writer, episodes.Page, episodes.Pages, episodes.Edition);
                    WriteItems(writer, EpisodesField, episodes.Episodes, WriteEpisode);
                    break;
                case QueueAsk ask:
                    writer.WriteString(KindField, AskKind);
                    writer.WriteString(MediumField, Word(ask.Medium));
                    break;
                case WaveQueue queue:
                    writer.WriteString(KindField, QueueKind);
                    writer.WriteString(MediumField, Word(queue.Medium));
                    WriteItems(writer, ItemsField, queue.Items, WriteEntry);
                    writer.WriteNumber(RevisionField, queue.Revision);
                    writer.WriteString(ByField, Word(queue.By));
                    writer.WriteNumber(AtField, queue.At.ToUnixTimeMilliseconds());
                    break;
                case PositionAsk or SettingsAsk:
                    writer.WriteString(KindField, AskKind);
                    break;
                case WavePosition position:
                    writer.WriteString(KindField, PositionKind);
                    if (position.Now is { } now)
                    {
                        WriteNow(writer, now);
                    }
                    writer.WriteNumber(SeqField, position.Seq);
                    writer.WriteNumber(AtField, position.At.ToUnixTimeMilliseconds());
                    break;
                case WaveRemote remote:
                    writer.WriteString(KindField, RemoteKind);
                    WriteRemote(writer, remote);
                    break;
                case RemoteDone done:
                    writer.WriteString(KindField, DoneKind);
                    writer.WriteString(IdField, done.Id);
                    writer.WriteString(OutcomeField, Word(done.Outcome));
                    break;
                case WaveSignals signals:
                    writer.WriteString(KindField, SignalsKind);
                    writer.WriteString(IdField, signals.Id);
                    WriteItems(writer, HeardField, signals.Heard, WriteHeard);
                    break;
                case SignalsKept kept:
                    writer.WriteString(KindField, KeptKind);
                    writer.WriteString(IdField, kept.Id);
                    writer.WriteNumber(CountField, kept.Count);
                    break;
                case WaveSettings settings:
                    writer.WriteString(KindField, SettingsKind);
                    writer.WriteNumber(RateField, settings.Rate);
                    writer.WriteBoolean(SkipSilenceField, settings.SkipSilence);
                    WriteItems(writer, ShowsField, settings.Shows, WriteShow);
                    writer.WriteBoolean(EqualizerField, settings.Equalizer);
                    writer.WritePropertyName(BandsField);
                    writer.WriteStartArray();
                    foreach (var band in settings.Bands)
                    {
                        writer.WriteNumberValue(band);
                    }
                    writer.WriteEndArray();
                    break;
                case ArtAsk ask:
                    writer.WriteString(KindField, AskKind);
                    writer.WriteString(IdField, ask.Id);
                    break;
                case WaveArt art:
                    writer.WriteString(KindField, ArtKind);
                    writer.WriteString(IdField, art.Id);
                    writer.WriteBase64String(JpegField, art.Jpeg);
                    break;
                default:
                    throw new ArgumentException($"{message.GetType().Name} is not a Wave message.", nameof(message));
            }
            writer.WriteEndObject();
        }
        return json.ToArray();
    }

    /// <summary>The message that arrived on <paramref name="path"/>, or why it was refused.</summary>
    public static ContractRead<WaveMessage> Decode(string? path, byte[]? bytes)
    {
        if (path is null || !WatchIdentity.WavePaths.Contains(path, StringComparer.Ordinal)
            || bytes is null || bytes.Length == 0 || bytes.Length > WaveLimits.MaxBytes)
        {
            return ContractRead<WaveMessage>.Refused(ContractRefusal.Unreadable, 0);
        }
        try
        {
            using var document = JsonDocument.Parse(bytes);
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
            {
                return ContractRead<WaveMessage>.Refused(ContractRefusal.Unreadable, 0);
            }

            var version = ContractVersion.Of(root, VersionField);
            if (version <= 0)
            {
                return ContractRead<WaveMessage>.Refused(ContractRefusal.Unreadable, 0);
            }
            if (version > Version)
            {
                return ContractRead<WaveMessage>.Refused(ContractRefusal.Newer, version);
            }

            var kind = root.TryGetProperty(KindField, out var said) && said.ValueKind == JsonValueKind.String ? said.GetString() : null;
            var message = Read(path, kind, root);
            return message is null
                ? ContractRead<WaveMessage>.Refused(ContractRefusal.Unreadable, version)
                : ContractRead<WaveMessage>.Read(message, version);
        }
        catch (JsonException)
        {
            // Not JSON: nothing in it can be trusted, so it is refused as unreadable, and the line says so.
            return ContractRead<WaveMessage>.Refused(ContractRefusal.Unreadable, 0);
        }
    }

    public static string Word(WaveMedium medium) => MediumWords[(int)medium];

    public static string Word(WaveSide side) => SideWords[(int)side];

    public static string Word(LibraryPart part) => PartWords[(int)part];

    public static string Word(RemoteCommand command) => CommandWords[(int)command];

    public static string Word(RemoteOutcome outcome) => OutcomeWords[(int)outcome];

    public static string Word(WaveSignal signal) => SignalWords[(int)signal];

    // ---- writing ----

    private static void WritePage(Utf8JsonWriter writer, int page, int pages, string edition)
    {
        writer.WriteNumber(PageField, page);
        writer.WriteNumber(PagesField, pages);
        writer.WriteString(EditionField, edition);
    }

    private static void WriteItems<T>(Utf8JsonWriter writer, string field, IReadOnlyList<T> items, Action<Utf8JsonWriter, T> write)
    {
        writer.WritePropertyName(field);
        writer.WriteStartArray();
        foreach (var item in items)
        {
            writer.WriteStartObject();
            write(writer, item);
            writer.WriteEndObject();
        }
        writer.WriteEndArray();
    }

    private static void WriteTrack(Utf8JsonWriter writer, WaveTrack track)
    {
        writer.WriteString(IdField, track.Id);
        writer.WriteString(TitleField, track.Title);
        writer.WriteString(ArtistField, track.Artist);
        writer.WriteString(AlbumField, track.Album);
        writer.WriteString(AlbumArtistField, track.AlbumArtist);
        writer.WriteString(GenreField, track.Genre);
        writer.WriteNumber(NumberField, track.Number);
        writer.WriteNumber(DiscField, track.Disc);
        writer.WriteNumber(LengthField, Milliseconds(track.Length));
        writer.WriteNumber(BpmField, track.Bpm);
        writer.WriteBoolean(PhoneField, track.Phone);
    }

    private static void WritePlaylist(Utf8JsonWriter writer, WavePlaylist playlist)
    {
        writer.WriteString(IdField, playlist.Id);
        writer.WriteString(NameField, playlist.Name);
        writer.WritePropertyName(TracksField);
        writer.WriteStartArray();
        foreach (var track in playlist.Tracks)
        {
            writer.WriteStringValue(track);
        }
        writer.WriteEndArray();
    }

    private static void WriteEpisode(Utf8JsonWriter writer, WaveEpisode episode)
    {
        writer.WriteString(IdField, episode.Id);
        writer.WriteString(ShowField, episode.Show);
        writer.WriteString(ShowTitleField, episode.ShowTitle);
        writer.WriteString(TitleField, episode.Title);
        writer.WriteNumber(PublishedField, episode.Published.ToUnixTimeMilliseconds());
        writer.WriteNumber(LengthField, Milliseconds(episode.Length));
        writer.WriteBoolean(PlayedField, episode.Played);
    }

    private static void WriteEntry(Utf8JsonWriter writer, QueueEntry entry)
    {
        writer.WriteString(IdField, entry.Id);
        writer.WriteNumber(ResumeField, Milliseconds(entry.Resume));
        writer.WriteNumber(ResumeAtField, entry.ResumeAt.ToUnixTimeMilliseconds());
    }

    private static void WriteNow(Utf8JsonWriter writer, NowPlaying now)
    {
        writer.WriteString(PlayerField, Word(now.Player));
        writer.WriteString(MediumField, Word(now.Medium));
        writer.WriteString(ItemField, now.Item);
        writer.WriteNumber(PositionField, Milliseconds(now.Position));
        writer.WriteBoolean(PlayingField, now.Playing);
        writer.WriteNumber(RateField, now.Rate);
        writer.WriteNumber(VolumeField, now.Volume);
    }

    // The control and exactly what it carries; anything a command does not use is left out.
    private static void WriteRemote(Utf8JsonWriter writer, WaveRemote remote)
    {
        writer.WriteString(IdField, remote.Id);
        writer.WriteString(CommandField, Word(remote.Command));
        switch (remote.Command)
        {
            case RemoteCommand.Play when remote is { Item: { } item, Medium: { } medium }:
                writer.WriteString(MediumField, Word(medium));
                writer.WriteString(ItemField, item);
                break;
            case RemoteCommand.Seek:
                writer.WriteNumber(PositionField, Milliseconds(remote.Position ?? TimeSpan.Zero));
                break;
            case RemoteCommand.Volume:
                writer.WriteNumber(LevelField, remote.Level ?? 0);
                break;
            case RemoteCommand.Move:
                writer.WriteString(ToField, Word(remote.To ?? WaveSide.Phone));
                break;
        }
    }

    private static void WriteHeard(Utf8JsonWriter writer, WaveHeard heard)
    {
        writer.WriteString(TrackField, heard.Track);
        writer.WriteString(SignalField, Word(heard.Signal));
        writer.WriteNumber(HourField, heard.Hour);
        writer.WriteString(SessionField, heard.Session);
        writer.WriteNumber(AtField, heard.At.ToUnixTimeMilliseconds());
    }

    private static void WriteShow(Utf8JsonWriter writer, ShowSettings show)
    {
        writer.WriteString(ShowField, show.Show);
        writer.WriteNumber(RateField, show.Rate);
        writer.WriteBoolean(SkipSilenceField, show.SkipSilence);
    }

    private static long Milliseconds(TimeSpan span) => (long)span.TotalMilliseconds;

    // ---- reading ----

    private static WaveMessage? Read(string path, string? kind, JsonElement root) => (path, kind) switch
    {
        (WatchIdentity.WaveLibraryPath, AskKind) => ReadLibraryAsk(root),
        (WatchIdentity.WaveLibraryPath, TracksKind) => ReadTracks(root),
        (WatchIdentity.WaveLibraryPath, PlaylistsKind) => ReadPlaylists(root),
        (WatchIdentity.WaveLibraryPath, EpisodesKind) => ReadEpisodes(root),
        (WatchIdentity.WaveQueuePath, AskKind) => Exactly(root, [MediumField]) && Pick(root, MediumField, MediumWords, out var medium)
            ? new QueueAsk((WaveMedium)medium)
            : null,
        (WatchIdentity.WaveQueuePath, QueueKind) => ReadQueue(root),
        (WatchIdentity.WavePositionPath, AskKind) => Exactly(root, []) ? new PositionAsk() : null,
        (WatchIdentity.WavePositionPath, PositionKind) => ReadPosition(root),
        (WatchIdentity.WaveRemotePath, RemoteKind) => ReadRemote(root),
        (WatchIdentity.WaveRemotePath, DoneKind) => Exactly(root, [IdField, OutcomeField]) && Act(root, IdField, out var id) && Pick(root, OutcomeField, OutcomeWords, out var outcome)
            ? new RemoteDone(id, (RemoteOutcome)outcome)
            : null,
        (WatchIdentity.WaveSignalsPath, SignalsKind) => ReadSignals(root),
        (WatchIdentity.WaveSignalsPath, KeptKind) => Exactly(root, [IdField, CountField]) && Act(root, IdField, out var batch)
            && Whole(root, CountField, 0, WaveLimits.Signals, out var count)
            ? new SignalsKept(batch, (int)count)
            : null,
        (WatchIdentity.WaveSettingsPath, AskKind) => Exactly(root, []) ? new SettingsAsk() : null,
        (WatchIdentity.WaveSettingsPath, SettingsKind) => ReadSettings(root),
        (WatchIdentity.WaveArtPath, AskKind) => Exactly(root, [IdField]) && Id(root, IdField, IsPictured, out var pictured) ? new ArtAsk(pictured) : null,
        (WatchIdentity.WaveArtPath, ArtKind) => ReadArt(root),
        _ => null,
    };

    private static LibraryAsk? ReadLibraryAsk(JsonElement root) =>
        Exactly(root, [PartField, PageField]) && Pick(root, PartField, PartWords, out var part)
        && Whole(root, PageField, 0, WaveLimits.LibraryPages - 1, out var page)
            ? new LibraryAsk((LibraryPart)part, (int)page)
            : null;

    // A page's number among its pages, and its edition.
    private static bool Page(JsonElement root, out int page, out int pages, out string edition)
    {
        page = pages = 0;
        edition = string.Empty;
        if (!Whole(root, PagesField, 1, WaveLimits.LibraryPages, out var all) || !Whole(root, PageField, 0, all - 1, out var one)
            || !Id(root, EditionField, WaveIds.IsEdition, out edition))
        {
            return false;
        }
        page = (int)one;
        pages = (int)all;
        return true;
    }

    private static LibraryTracks? ReadTracks(JsonElement root)
    {
        if (!Exactly(root, [.. PageFields, TracksField]) || !Page(root, out var page, out var pages, out var edition)
            || !Items(root, TracksField, WaveLimits.TracksPerPage, out var entries))
        {
            return null;
        }

        var tracks = new List<WaveTrack>();
        foreach (var entry in entries)
        {
            if (!Only(entry, TrackFields)
                || !Id(entry, IdField, WaveIds.IsTrack, out var id)
                || !Text(entry, TitleField, WaveLimits.Title, out var title)
                || !Text(entry, ArtistField, WaveLimits.Name, out var artist)
                || !Text(entry, AlbumField, WaveLimits.Name, out var album)
                || !Text(entry, AlbumArtistField, WaveLimits.Name, out var albumArtist)
                || !Text(entry, GenreField, WaveLimits.Genre, out var genre)
                || !Whole(entry, NumberField, 0, WaveLimits.Number, out var number)
                || !Whole(entry, DiscField, 0, WaveLimits.Disc, out var disc)
                || !Span(entry, LengthField, out var length)
                || !Whole(entry, BpmField, 0, WaveLimits.Bpm, out var bpm)
                || !Flag(entry, PhoneField, out var phone))
            {
                return null;
            }
            tracks.Add(new WaveTrack(id, title, artist, album, albumArtist, genre, (int)number, (int)disc, length, (int)bpm, phone));
        }
        return new LibraryTracks(page, pages, edition, tracks);
    }

    private static LibraryPlaylists? ReadPlaylists(JsonElement root)
    {
        if (!Exactly(root, [.. PageFields, PlaylistsField]) || !Page(root, out var page, out var pages, out var edition)
            || !Items(root, PlaylistsField, WaveLimits.PlaylistsPerPage, out var entries))
        {
            return null;
        }

        var playlists = new List<WavePlaylist>();
        foreach (var entry in entries)
        {
            if (!Only(entry, PlaylistFields)
                || !Id(entry, IdField, WaveIds.IsPlaylist, out var id)
                || !Text(entry, NameField, WaveLimits.Name, out var name) || name.Length == 0
                || !Items(entry, TracksField, WaveLimits.PlaylistTracks, out var named))
            {
                return null;
            }

            var tracks = new List<string>();
            foreach (var track in named)
            {
                if (track.ValueKind != JsonValueKind.String || !WaveIds.IsTrack(track.GetString()))
                {
                    return null;
                }
                tracks.Add(track.GetString()!);
            }
            playlists.Add(new WavePlaylist(id, name, tracks));
        }
        return new LibraryPlaylists(page, pages, edition, playlists);
    }

    private static LibraryEpisodes? ReadEpisodes(JsonElement root)
    {
        if (!Exactly(root, [.. PageFields, EpisodesField]) || !Page(root, out var page, out var pages, out var edition)
            || !Items(root, EpisodesField, WaveLimits.EpisodesPerPage, out var entries))
        {
            return null;
        }

        var episodes = new List<WaveEpisode>();
        foreach (var entry in entries)
        {
            if (!Only(entry, EpisodeFields)
                || !Id(entry, IdField, WaveIds.IsEpisode, out var id)
                || !Id(entry, ShowField, WaveIds.IsShow, out var show)
                || !Text(entry, ShowTitleField, WaveLimits.Name, out var showTitle)
                || !Text(entry, TitleField, WaveLimits.Title, out var title)
                || !Instant(entry, PublishedField, out var published)
                || !Span(entry, LengthField, out var length)
                || !Flag(entry, PlayedField, out var played))
            {
                return null;
            }
            episodes.Add(new WaveEpisode(id, show, showTitle, title, published, length, played));
        }
        return new LibraryEpisodes(page, pages, edition, episodes);
    }

    // A queue's items are its medium's kind, each once, each with a resume point and when it was taken.
    private static WaveQueue? ReadQueue(JsonElement root)
    {
        if (!Exactly(root, [MediumField, ItemsField, RevisionField, ByField, AtField])
            || !Pick(root, MediumField, MediumWords, out var picked)
            || !Items(root, ItemsField, WaveLimits.QueueItems, out var entries)
            || !Whole(root, RevisionField, 0, long.MaxValue, out var revision)
            || !Pick(root, ByField, SideWords, out var by)
            || !Instant(root, AtField, out var at))
        {
            return null;
        }

        var medium = (WaveMedium)picked;
        var items = new List<QueueEntry>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var entry in entries)
        {
            if (!Only(entry, EntryFields)
                || !Id(entry, IdField, id => WaveIds.IsItem(medium, id), out var id)
                || !seen.Add(id)
                || !Span(entry, ResumeField, out var resume)
                || !Instant(entry, ResumeAtField, out var resumeAt))
            {
                return null;
            }
            items.Add(new QueueEntry(id, resume, resumeAt));
        }
        return new WaveQueue(medium, items, revision, (WaveSide)by, at);
    }

    // The run and the moment, and either all of what is playing or none of it.
    private static WavePosition? ReadPosition(JsonElement root)
    {
        if (!Whole(root, SeqField, 0, long.MaxValue, out var seq) || !Instant(root, AtField, out var at))
        {
            return null;
        }
        if (Exactly(root, [SeqField, AtField]))
        {
            return new WavePosition(null, seq, at);
        }
        if (!Exactly(root, [.. NowFields, SeqField, AtField])
            || !Pick(root, PlayerField, SideWords, out var player)
            || !Pick(root, MediumField, MediumWords, out var picked)
            || !Id(root, ItemField, id => WaveIds.IsItem((WaveMedium)picked, id), out var item)
            || !Span(root, PositionField, out var position)
            || !Flag(root, PlayingField, out var playing)
            || !Whole(root, RateField, WaveLimits.SlowestRate, WaveLimits.FastestRate, out var rate)
            || !Whole(root, VolumeField, 0, WaveLimits.Loudest, out var volume))
        {
            return null;
        }
        return new WavePosition(new NowPlaying((WaveSide)player, (WaveMedium)picked, item, position, playing, (int)rate, (int)volume), seq, at);
    }

    // A control and exactly what its command carries.
    private static WaveRemote? ReadRemote(JsonElement root)
    {
        if (!Act(root, IdField, out var id) || !Pick(root, CommandField, CommandWords, out var said))
        {
            return null;
        }

        var command = (RemoteCommand)said;
        var remote = new WaveRemote(id, command);
        string[] head = [IdField, CommandField];
        return command switch
        {
            RemoteCommand.Play when Exactly(root, head) => remote,
            RemoteCommand.Play => Exactly(root, [.. head, MediumField, ItemField]) && Pick(root, MediumField, MediumWords, out var medium)
                && Id(root, ItemField, item => WaveIds.IsItem((WaveMedium)medium, item), out var item)
                    ? remote with { Medium = (WaveMedium)medium, Item = item }
                    : null,
            RemoteCommand.Pause or RemoteCommand.Next or RemoteCommand.Previous => Exactly(root, head) ? remote : null,
            RemoteCommand.Seek => Exactly(root, [.. head, PositionField]) && Span(root, PositionField, out var position) ? remote with { Position = position } : null,
            RemoteCommand.Volume => Exactly(root, [.. head, LevelField]) && Whole(root, LevelField, 0, WaveLimits.Loudest, out var level)
                ? remote with { Level = (int)level }
                : null,
            RemoteCommand.Move => Exactly(root, [.. head, ToField]) && Pick(root, ToField, SideWords, out var to) ? remote with { To = (WaveSide)to } : null,
            _ => null,
        };
    }

    private static WaveSignals? ReadSignals(JsonElement root)
    {
        if (!Exactly(root, [IdField, HeardField]) || !Act(root, IdField, out var id)
            || !Items(root, HeardField, WaveLimits.Signals, out var entries) || entries.Count == 0)
        {
            return null;
        }

        var heard = new List<WaveHeard>();
        foreach (var entry in entries)
        {
            if (!Only(entry, HeardFields)
                || !Id(entry, TrackField, WaveIds.IsTrack, out var track)
                || !Pick(entry, SignalField, SignalWords, out var signal)
                || !Whole(entry, HourField, 0, 23, out var hour)
                || !Act(entry, SessionField, out var session)
                || !Instant(entry, AtField, out var at))
            {
                return null;
            }
            heard.Add(new WaveHeard(track, (WaveSignal)signal, (int)hour, session, at));
        }
        return new WaveSignals(id, heard);
    }

    private static WaveSettings? ReadSettings(JsonElement root)
    {
        if (!Exactly(root, [RateField, SkipSilenceField, ShowsField, EqualizerField, BandsField])
            || !Whole(root, RateField, WaveLimits.SlowestRate, WaveLimits.FastestRate, out var rate)
            || !Flag(root, SkipSilenceField, out var skipSilence)
            || !Items(root, ShowsField, WaveLimits.Shows, out var entries)
            || !Flag(root, EqualizerField, out var equalizer)
            || !Items(root, BandsField, WaveLimits.Bands, out var gains))
        {
            return null;
        }

        var shows = new List<ShowSettings>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var entry in entries)
        {
            if (!Only(entry, ShowSettingFields)
                || !Id(entry, ShowField, WaveIds.IsShow, out var show)
                || !seen.Add(show)
                || !Whole(entry, RateField, WaveLimits.SlowestRate, WaveLimits.FastestRate, out var showRate)
                || !Flag(entry, SkipSilenceField, out var showSkips))
            {
                return null;
            }
            shows.Add(new ShowSettings(show, (int)showRate, showSkips));
        }

        var bands = new List<int>();
        foreach (var gain in gains)
        {
            if (gain.ValueKind != JsonValueKind.Number || !gain.TryGetInt32(out var band) || band < -WaveLimits.BandGain || band > WaveLimits.BandGain)
            {
                return null;
            }
            bands.Add(band);
        }
        return new WaveSettings((int)rate, skipSilence, shows, equalizer, bands);
    }

    // A track's or an episode's art: no more than the budget, and a JPEG by its own first bytes.
    private static WaveArt? ReadArt(JsonElement root)
    {
        if (!Exactly(root, [IdField, JpegField]) || !Id(root, IdField, IsPictured, out var id)
            || !root.TryGetProperty(JpegField, out var said) || said.ValueKind != JsonValueKind.String
            || !said.TryGetBytesFromBase64(out var jpeg)
            || jpeg is null || jpeg.Length > WaveLimits.ArtBytes || !PhotoFit.IsJpeg(jpeg))
        {
            return null;
        }
        return new WaveArt(id, jpeg);
    }

    private static bool IsPictured(string? id) => WaveIds.IsTrack(id) || WaveIds.IsEpisode(id);

    // ---- fields ----

    // A message: the envelope's fields and the kind's own, each once, and no other.
    private static bool Exactly(JsonElement root, string[] fields) => Only(root, [.. Envelope, .. fields]);

    // An object holding these fields, each once, and no other.
    private static bool Only(JsonElement element, string[] fields)
    {
        if (element.ValueKind != JsonValueKind.Object)
        {
            return false;
        }

        var names = element.EnumerateObject().Select(property => property.Name).ToList();
        return names.Count == fields.Length && names.Distinct(StringComparer.Ordinal).Count() == names.Count
            && names.All(name => fields.Contains(name, StringComparer.Ordinal));
    }

    // A string of up to the longest characters, empty allowed.
    private static bool Text(JsonElement element, string field, int longest, out string value)
    {
        value = string.Empty;
        if (!element.TryGetProperty(field, out var said) || said.ValueKind != JsonValueKind.String
            || said.GetString() is not { } text || text.Length > longest)
        {
            return false;
        }
        value = text;
        return true;
    }

    private static bool Id(JsonElement element, string field, Func<string?, bool> shape, out string value) =>
        Text(element, field, WaveIds.MaxActLength, out value) && shape(value);

    private static bool Act(JsonElement element, string field, out string value) => Id(element, field, WaveIds.IsAct, out value);

    private static bool Flag(JsonElement element, string field, out bool value)
    {
        value = false;
        if (!element.TryGetProperty(field, out var said) || said.ValueKind is not (JsonValueKind.True or JsonValueKind.False))
        {
            return false;
        }
        value = said.GetBoolean();
        return true;
    }

    // A whole number from the least to the most, both included.
    private static bool Whole(JsonElement element, string field, long least, long most, out long value)
    {
        value = 0;
        return element.TryGetProperty(field, out var said) && said.ValueKind == JsonValueKind.Number && said.TryGetInt64(out value)
            && value >= least && value <= most;
    }

    // Whole milliseconds, from nothing to the longest a track may be.
    private static bool Span(JsonElement element, string field, out TimeSpan value)
    {
        value = TimeSpan.Zero;
        if (!Whole(element, field, 0, LongestLength, out var milliseconds))
        {
            return false;
        }
        value = TimeSpan.FromMilliseconds(milliseconds);
        return true;
    }

    // Whole Unix milliseconds, no earlier than 1970 and within what a DateTimeOffset holds.
    private static bool Instant(JsonElement element, string field, out DateTimeOffset value)
    {
        value = default;
        if (!Whole(element, field, 0, LastInstant, out var milliseconds))
        {
            return false;
        }
        value = DateTimeOffset.FromUnixTimeMilliseconds(milliseconds);
        return true;
    }

    private static bool Pick(JsonElement element, string field, string[] words, out int index)
    {
        index = -1;
        if (!element.TryGetProperty(field, out var said) || said.ValueKind != JsonValueKind.String)
        {
            return false;
        }
        index = Array.IndexOf(words, said.GetString());
        return index >= 0;
    }

    private static bool Items(JsonElement element, string field, int most, out List<JsonElement> items)
    {
        items = [];
        if (!element.TryGetProperty(field, out var said) || said.ValueKind != JsonValueKind.Array || said.GetArrayLength() > most)
        {
            return false;
        }
        items = [.. said.EnumerateArray()];
        return true;
    }
}
