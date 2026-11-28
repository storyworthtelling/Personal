using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Watch.Domain;
using Watch.Domain.Updates;
using Watch.Domain.Wave;
using static Watch.Tests.Wave.WaveFixtures;

namespace Watch.Tests.Wave;

/// <summary>
/// Wave's contracts (plan §2.5, P14 C1): every message an integer <c>v</c> and UTF-8 JSON, read for the path it came on; a
/// newer <c>v</c> refused before anything else is read; and a malformed, misplaced, unknown, duplicated or over-limit field
/// refusing the whole message, so nothing rides beside a track that the codec did not name (A73).
/// </summary>
public class WaveCodecTests
{
    private static ContractRead<WaveMessage> Decode(string path, string json) => WaveCodec.Decode(path, Encoding.UTF8.GetBytes(json));

    private static JsonObject Json(string name) => JsonNode.Parse(WaveCodec.Encode(Messages[name]))!.AsObject();

    // A fixture's JSON with one field set to the JSON given (or removed, for null), by a path of names and indexes.
    private static string Changed(string name, string at, string? value)
    {
        var root = Json(name);
        var parts = at.Split('/');
        JsonNode node = root;
        foreach (var part in parts[..^1])
        {
            node = int.TryParse(part, out var index) ? node.AsArray()[index]! : node.AsObject()[part]!;
        }
        var last = parts[^1];
        if (node is JsonArray array)
        {
            array[int.Parse(last)] = value is null ? null : JsonNode.Parse(value);
        }
        else if (value is null)
        {
            node.AsObject().Remove(last);
        }
        else
        {
            node.AsObject()[last] = JsonNode.Parse(value);
        }
        return root.ToJsonString();
    }

    [Theory]
    [MemberData(nameof(WaveFixtures.Names), MemberType = typeof(WaveFixtures))]
    public void EveryMessageRoundTrips(string name)
    {
        var sent = Messages[name];
        var bytes = WaveCodec.Encode(sent);

        var read = WaveCodec.Decode(sent.Path, bytes);

        Assert.True(read.Accepted, $"{name}: {read.Refusal}");
        Assert.Equal(WaveCodec.Version, read.Version);
        Assert.Equal(sent.GetType(), read.Message!.GetType());
        Assert.Equal(bytes, WaveCodec.Encode(read.Message));
    }

    [Theory]
    [MemberData(nameof(WaveFixtures.Names), MemberType = typeof(WaveFixtures))]
    public void EveryMessageCarriesAnIntegerV(string name)
    {
        using var json = JsonDocument.Parse(WaveCodec.Encode(Messages[name]));

        Assert.Equal(JsonValueKind.Number, json.RootElement.GetProperty("v").ValueKind);
        Assert.Equal(WaveCodec.Version, json.RootElement.GetProperty("v").GetInt32());
    }

    [Theory]
    [MemberData(nameof(WaveFixtures.Names), MemberType = typeof(WaveFixtures))]
    public void EveryMessageTravelsOnAWavePath(string name)
    {
        Assert.Contains(Messages[name].Path, WatchIdentity.WavePaths);
    }

    [Fact]
    public void ATrackKeepsEveryField()
    {
        var page = Assert.IsType<LibraryTracks>(WaveCodec.Decode(WatchIdentity.WaveLibraryPath, WaveCodec.Encode(Messages["tracks"])).Message);

        Assert.Equal(0, page.Page);
        Assert.Equal(3, page.Pages);
        Assert.Equal(Edition, page.Edition);
        Assert.Equal([Owned, Second, Streamed], page.Tracks);
    }

    [Fact]
    public void ATracksTagsMayBeBlank()
    {
        var page = Assert.IsType<LibraryTracks>(WaveCodec.Decode(WatchIdentity.WaveLibraryPath, WaveCodec.Encode(Messages["blank tags"])).Message);

        Assert.Equal(new WaveTrack(LowTide, "", "", "", "", "", 0, 0, TimeSpan.Zero, 0, false), Assert.Single(page.Tracks));
    }

    [Fact]
    public void APlaylistKeepsItsOrder()
    {
        var page = Assert.IsType<LibraryPlaylists>(WaveCodec.Decode(WatchIdentity.WaveLibraryPath, WaveCodec.Encode(Messages["playlists"])).Message);

        var playlist = Assert.Single(page.Playlists);
        Assert.Equal(RoadTrip, playlist.Id);
        Assert.Equal("Road trip", playlist.Name);
        Assert.Equal([LowTide, FieldNotes, HarborLights], playlist.Tracks);
    }

    [Fact]
    public void AnEpisodeKeepsEveryField()
    {
        var page = Assert.IsType<LibraryEpisodes>(WaveCodec.Decode(WatchIdentity.WaveLibraryPath, WaveCodec.Encode(Messages["episodes"])).Message);

        Assert.Equal(Episode, page.Episodes[0]);
        Assert.True(page.Episodes[1].Played);
        Assert.Equal(TimeSpan.Zero, page.Episodes[1].Length);
    }

    [Fact]
    public void AQueueKeepsItsOrderAndResumePoints()
    {
        var queue = Assert.IsType<WaveQueue>(WaveCodec.Decode(WatchIdentity.WaveQueuePath, WaveCodec.Encode(MusicQueue)).Message);

        Assert.Equal(WaveMedium.Music, queue.Medium);
        Assert.Equal(MusicQueue.Items, queue.Items);
        Assert.Equal(3, queue.Revision);
        Assert.Equal(WaveSide.Watch, queue.By);
        Assert.Equal(T0, queue.At);
    }

    [Fact]
    public void APositionKeepsEveryField()
    {
        var position = Assert.IsType<WavePosition>(WaveCodec.Decode(WatchIdentity.WavePositionPath, WaveCodec.Encode(Messages["paused episode"])).Message);

        Assert.Equal(new NowPlaying(WaveSide.Watch, WaveMedium.Podcast, Episode42, TimeSpan.FromMinutes(20), false, 1500, 40), position.Now);
        Assert.Equal(8, position.Seq);
        Assert.Equal(T0, position.At);
    }

    [Fact]
    public void NothingPlayingIsTheRunAndTheMomentAlone()
    {
        Assert.Equal(["v", "kind", "seq", "at"], Json("nothing playing").Select(field => field.Key));
        var position = Assert.IsType<WavePosition>(WaveCodec.Decode(WatchIdentity.WavePositionPath, WaveCodec.Encode(Messages["nothing playing"])).Message);
        Assert.Null(position.Now);
    }

    [Theory]
    [InlineData("play", new[] { "v", "kind", "id", "command" })]
    [InlineData("play an item", new[] { "v", "kind", "id", "command", "medium", "item" })]
    [InlineData("pause", new[] { "v", "kind", "id", "command" })]
    [InlineData("next", new[] { "v", "kind", "id", "command" })]
    [InlineData("previous", new[] { "v", "kind", "id", "command" })]
    [InlineData("seek", new[] { "v", "kind", "id", "command", "position" })]
    [InlineData("volume", new[] { "v", "kind", "id", "command", "level" })]
    [InlineData("move", new[] { "v", "kind", "id", "command", "to" })]
    public void EachControlCarriesOnlyWhatItNeeds(string name, string[] fields)
    {
        Assert.Equal(fields, Json(name).Select(field => field.Key));
    }

    [Fact]
    public void AControlKeepsWhatItCarries()
    {
        var play = Assert.IsType<WaveRemote>(WaveCodec.Decode(WatchIdentity.WaveRemotePath, WaveCodec.Encode(Messages["play an item"])).Message);
        var seek = Assert.IsType<WaveRemote>(WaveCodec.Decode(WatchIdentity.WaveRemotePath, WaveCodec.Encode(Messages["seek"])).Message);
        var volume = Assert.IsType<WaveRemote>(WaveCodec.Decode(WatchIdentity.WaveRemotePath, WaveCodec.Encode(Messages["volume"])).Message);
        var move = Assert.IsType<WaveRemote>(WaveCodec.Decode(WatchIdentity.WaveRemotePath, WaveCodec.Encode(Messages["move"])).Message);

        Assert.Equal((RemoteCommand.Play, Episode42, WaveMedium.Podcast), (play.Command, play.Item, play.Medium));
        Assert.Equal(TimeSpan.FromSeconds(120), seek.Position);
        Assert.Equal(35, volume.Level);
        Assert.Equal(WaveSide.Watch, move.To);
    }

    [Fact]
    public void TheSignalsKeepEveryField()
    {
        var signals = Assert.IsType<WaveSignals>(WaveCodec.Decode(WatchIdentity.WaveSignalsPath, WaveCodec.Encode(Messages["signals"])).Message);

        Assert.Equal("heard-1", signals.Id);
        Assert.Equal(((WaveSignals)Messages["signals"]).Heard, signals.Heard);
    }

    [Fact]
    public void TheSettingsKeepEveryField()
    {
        var settings = Assert.IsType<WaveSettings>(WaveCodec.Decode(WatchIdentity.WaveSettingsPath, WaveCodec.Encode(Messages["settings"])).Message);

        Assert.Equal(1000, settings.Rate);
        Assert.False(settings.SkipSilence);
        Assert.Equal([new ShowSettings(LongField, 1500, true)], settings.Shows);
        Assert.True(settings.Equalizer);
        Assert.Equal([300, 0, -150, 0, 450], settings.Bands);
    }

    [Fact]
    public void ArtIsItsJpeg()
    {
        var art = Assert.IsType<WaveArt>(WaveCodec.Decode(WatchIdentity.WaveArtPath, WaveCodec.Encode(Messages["art"])).Message);

        Assert.Equal(Episode42, art.Id);
        Assert.Equal(Jpeg, art.Jpeg);
    }

    [Fact]
    public void AnInstantIsMilliseconds()
    {
        Assert.Equal(T0.ToUnixTimeMilliseconds(), Json("music queue")["at"]!.GetValue<long>());
        Assert.Equal(90_000, Json("music queue")["items"]![0]!["resume"]!.GetValue<long>());
        Assert.Equal(222_000, Json("tracks")["tracks"]![0]!["length"]!.GetValue<long>());
    }

    [Fact]
    public void WordsAreWrittenAsThemselves()
    {
        var bytes = WaveCodec.Encode(new LibraryPlaylists(0, 1, Edition, [new WavePlaylist(RoadTrip, "Café — late", [FieldNotes])]));

        Assert.Contains("Café — late", Encoding.UTF8.GetString(bytes), StringComparison.Ordinal);
    }

    [Fact]
    public void ANewerVersionIsRefused()
    {
        var read = Decode(WatchIdentity.WaveQueuePath, "{\"v\":2,\"kind\":\"ask\",\"medium\":\"music\"}");

        Assert.Equal(ContractRefusal.Newer, read.Refusal);
        Assert.Equal(2, read.Version);
        Assert.Null(read.Message);
    }

    [Fact]
    public void ANewerVersionIsRefusedBeforeItsKindIsRead()
    {
        var read = Decode(WatchIdentity.WaveQueuePath, "{\"v\":7,\"kind\":\"shuffle everything\",\"what\":[1,2]}");

        Assert.Equal(ContractRefusal.Newer, read.Refusal);
        Assert.Equal(7, read.Version);
    }

    [Theory]
    // the envelope
    [InlineData("tracks ask", "v", null)]
    [InlineData("tracks ask", "v", "\"1\"")]
    [InlineData("tracks ask", "v", "0")]
    [InlineData("tracks ask", "v", "1.5")]
    [InlineData("tracks ask", "kind", null)]
    [InlineData("tracks ask", "kind", "\"tracks\"")]
    // the library
    [InlineData("tracks ask", "part", "\"albums\"")]
    [InlineData("tracks ask", "page", "-1")]
    [InlineData("tracks ask", "page", "1000")]
    [InlineData("tracks", "page", "3")]
    [InlineData("tracks", "pages", "0")]
    [InlineData("tracks", "pages", "1001")]
    [InlineData("tracks", "edition", "\"c0123456789abcdef\"")]
    [InlineData("tracks", "tracks/0/id", "\"p0123456789abcdef\"")]
    [InlineData("tracks", "tracks/0/id", "\"1AbCdEfGhIjKlMnOp\"")]
    [InlineData("tracks", "tracks/0/title", null)]
    [InlineData("tracks", "tracks/0/title", "7")]
    [InlineData("tracks", "tracks/0/number", "-1")]
    [InlineData("tracks", "tracks/0/number", "1000")]
    [InlineData("tracks", "tracks/0/disc", "100")]
    [InlineData("tracks", "tracks/0/length", "-1")]
    [InlineData("tracks", "tracks/0/length", "86400001")]
    [InlineData("tracks", "tracks/0/bpm", "401")]
    [InlineData("tracks", "tracks/0/phone", "\"true\"")]
    [InlineData("tracks", "tracks/0/phone", null)]
    [InlineData("playlists", "playlists/0/id", "\"t0123456789abcdef\"")]
    [InlineData("playlists", "playlists/0/name", "\"\"")]
    [InlineData("playlists", "playlists/0/tracks/1", "\"p0123456789abcdef\"")]
    [InlineData("episodes", "episodes/0/id", "\"t0123456789abcdef\"")]
    [InlineData("episodes", "episodes/0/show", "\"p0123456789abcdef\"")]
    [InlineData("episodes", "episodes/0/published", "-1")]
    [InlineData("episodes", "episodes/0/played", null)]
    // the queue
    [InlineData("queue ask", "medium", "\"films\"")]
    [InlineData("queue ask", "medium", null)]
    [InlineData("music queue", "items/0/id", "\"p0123456789abcdef\"")]
    [InlineData("podcast queue", "items/0/id", "\"t0123456789abcdef\"")]
    [InlineData("music queue", "items/1/id", "\"t0123456789abcdef\"")]
    [InlineData("music queue", "items/0/resume", "-1")]
    [InlineData("music queue", "items/0/resumeAt", null)]
    [InlineData("music queue", "revision", "-1")]
    [InlineData("music queue", "by", "\"tablet\"")]
    [InlineData("music queue", "at", "\"now\"")]
    // the position
    [InlineData("playing", "player", null)]
    [InlineData("playing", "player", "\"speaker\"")]
    [InlineData("playing", "item", "\"p0123456789abcdef\"")]
    [InlineData("playing", "position", "-1")]
    [InlineData("playing", "rate", "499")]
    [InlineData("playing", "rate", "3001")]
    [InlineData("playing", "volume", "101")]
    [InlineData("playing", "volume", "-1")]
    [InlineData("playing", "seq", "-1")]
    [InlineData("nothing playing", "item", "\"t0123456789abcdef\"")]
    [InlineData("nothing playing", "playing", "true")]
    // the controls
    [InlineData("play", "id", "\"Ctl 1\"")]
    [InlineData("play", "command", "\"shuffle\"")]
    [InlineData("play an item", "medium", null)]
    [InlineData("play an item", "item", "\"t0123456789abcdef\"")]
    [InlineData("pause", "level", "20")]
    [InlineData("next", "item", "\"t0123456789abcdef\"")]
    [InlineData("seek", "position", null)]
    [InlineData("seek", "position", "-5")]
    [InlineData("volume", "level", "101")]
    [InlineData("volume", "level", null)]
    [InlineData("volume", "to", "\"watch\"")]
    [InlineData("move", "to", "\"car\"")]
    [InlineData("move", "to", null)]
    [InlineData("done", "outcome", "\"maybe\"")]
    // what was heard
    [InlineData("signals", "heard", "[]")]
    [InlineData("signals", "heard/0/track", "\"p0123456789abcdef\"")]
    [InlineData("signals", "heard/0/signal", "\"loved\"")]
    [InlineData("signals", "heard/0/hour", "24")]
    [InlineData("signals", "heard/0/session", "\"Sitting One\"")]
    [InlineData("kept", "count", "-1")]
    [InlineData("kept", "count", "101")]
    // the settings
    [InlineData("settings", "rate", "3500")]
    [InlineData("settings", "shows/0/show", "\"t0123456789abcdef\"")]
    [InlineData("settings", "shows/0/rate", "100")]
    [InlineData("settings", "bands/0", "3001")]
    [InlineData("settings", "bands/0", "1.5")]
    [InlineData("settings", "equalizer", null)]
    // the art
    [InlineData("art ask", "id", "\"l0123456789abcdef\"")]
    [InlineData("art", "jpeg", "\"bm90IGEganBlZw==\"")]
    [InlineData("art", "jpeg", "\"%%%\"")]
    public void AMalformedMessageIsUnreadable(string name, string at, string? value)
    {
        var read = Decode(Messages[name].Path, Changed(name, at, value));

        Assert.Equal(ContractRefusal.Unreadable, read.Refusal);
        Assert.Null(read.Message);
    }

    [Theory]
    [MemberData(nameof(WaveFixtures.Names), MemberType = typeof(WaveFixtures))]
    public void AnUnknownFieldRefusesTheMessage(string name)
    {
        var json = Json(name);
        json["service"] = "streaming";

        Assert.Equal(ContractRefusal.Unreadable, Decode(Messages[name].Path, json.ToJsonString()).Refusal);
    }

    [Theory]
    [InlineData("tracks", "tracks/0")]
    [InlineData("playlists", "playlists/0")]
    [InlineData("episodes", "episodes/0")]
    [InlineData("music queue", "items/0")]
    [InlineData("signals", "heard/0")]
    [InlineData("settings", "shows/0")]
    public void AnUnknownFieldInsideAnItemRefusesTheMessage(string name, string at)
    {
        var root = Json(name);
        JsonNode item = root;
        foreach (var part in at.Split('/'))
        {
            item = int.TryParse(part, out var index) ? item.AsArray()[index]! : item.AsObject()[part]!;
        }
        item.AsObject()["source"] = "1AbCdEfGhIjKlMnOp";

        Assert.Equal(ContractRefusal.Unreadable, Decode(Messages[name].Path, root.ToJsonString()).Refusal);
    }

    [Fact]
    public void ADuplicatedFieldRefusesTheMessage()
    {
        var read = Decode(WatchIdentity.WaveRemotePath, "{\"v\":1,\"kind\":\"remote\",\"id\":\"ctl-1\",\"command\":\"pause\",\"command\":\"next\"}");

        Assert.Equal(ContractRefusal.Unreadable, read.Refusal);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("not json")]
    [InlineData("[1,2,3]")]
    [InlineData("\"queue\"")]
    [InlineData("{}")]
    public void NothingIsUnreadable(string? json)
    {
        var read = WaveCodec.Decode(WatchIdentity.WaveQueuePath, json is null ? null : Encoding.UTF8.GetBytes(json));

        Assert.Equal(ContractRefusal.Unreadable, read.Refusal);
    }

    [Theory]
    [MemberData(nameof(WaveFixtures.Names), MemberType = typeof(WaveFixtures))]
    public void AKindIsReadOnlyOnItsOwnPath(string name)
    {
        var sent = Messages[name];
        var bytes = WaveCodec.Encode(sent);
        foreach (var path in WatchIdentity.WavePaths.Where(path => path != sent.Path))
        {
            var read = WaveCodec.Decode(path, bytes);
            // An ask that carries only its kind is whatever the path it arrives on asks for.
            if (read.Accepted)
            {
                Assert.True(sent is PositionAsk or SettingsAsk, $"{name} was read on {path}");
                Assert.IsType(path == WatchIdentity.WavePositionPath ? typeof(PositionAsk) : typeof(SettingsAsk), read.Message);
            }
        }
    }

    [Theory]
    [InlineData(WatchIdentity.DashPeoplePath)]
    [InlineData(WatchIdentity.GoogleKeysPath)]
    [InlineData(WatchIdentity.UpdateInstalledPath)]
    [InlineData("/wave/")]
    [InlineData(null)]
    public void NoOtherPathReadsAWaveMessage(string? path)
    {
        Assert.Equal(ContractRefusal.Unreadable, WaveCodec.Decode(path, WaveCodec.Encode(Messages["queue ask"])).Refusal);
    }

    [Fact]
    public void TooLargeIsUnreadable()
    {
        var padding = new string(' ', WaveLimits.MaxBytes);
        var read = Decode(WatchIdentity.WaveQueuePath, "{\"v\":1,\"kind\":\"ask\",\"medium\":\"music\"}" + padding);

        Assert.Equal(ContractRefusal.Unreadable, read.Refusal);
    }

    public static IEnumerable<object[]> PastALimit()
    {
        var track = Owned;
        yield return ["tracks", new LibraryTracks(0, 1, Edition, [.. Enumerable.Repeat(track, WaveLimits.TracksPerPage + 1)])];
        yield return ["title", new LibraryTracks(0, 1, Edition, [track with { Title = new string('x', WaveLimits.Title + 1) }])];
        yield return ["artist", new LibraryTracks(0, 1, Edition, [track with { Artist = new string('x', WaveLimits.Name + 1) }])];
        yield return ["genre", new LibraryTracks(0, 1, Edition, [track with { Genre = new string('x', WaveLimits.Genre + 1) }])];
        yield return ["playlists", new LibraryPlaylists(0, 1, Edition, [.. Enumerable.Repeat(new WavePlaylist(RoadTrip, "Road trip", []), WaveLimits.PlaylistsPerPage + 1)])];
        yield return ["a playlist's tracks", new LibraryPlaylists(0, 1, Edition, [new WavePlaylist(RoadTrip, "Road trip", [.. Enumerable.Repeat(FieldNotes, WaveLimits.PlaylistTracks + 1)])])];
        yield return ["episodes", new LibraryEpisodes(0, 1, Edition, [.. Enumerable.Repeat(Episode, WaveLimits.EpisodesPerPage + 1)])];
        yield return ["queue", new WaveQueue(WaveMedium.Music,
            [.. Enumerable.Range(0, WaveLimits.QueueItems + 1).Select(index => new QueueEntry($"t{index:x16}", TimeSpan.Zero, DateTimeOffset.UnixEpoch))], 1, WaveSide.Phone, T0)];
        yield return ["signals", new WaveSignals("heard-2", [.. Enumerable.Repeat(new WaveHeard(FieldNotes, WaveSignal.Completed, 7, "sitting-1", T0), WaveLimits.Signals + 1)])];
        yield return ["shows", new WaveSettings(1000, false,
            [.. Enumerable.Range(0, WaveLimits.Shows + 1).Select(index => new ShowSettings($"s{index:x16}", 1000, false))], false, [])];
        yield return ["bands", new WaveSettings(1000, false, [], true, [.. Enumerable.Repeat(0, WaveLimits.Bands + 1)])];
        yield return ["art", new WaveArt(FieldNotes, [.. Jpeg, .. new byte[WaveLimits.ArtBytes]])];
    }

    [Theory]
    [MemberData(nameof(PastALimit))]
    public void PastALimitIsUnreadable(string what, WaveMessage message)
    {
        var read = WaveCodec.Decode(message.Path, WaveCodec.Encode(message));

        Assert.True(read.Refusal == ContractRefusal.Unreadable, what);
    }

    [Fact]
    public void TheFullestMessagesFitTheBudget()
    {
        // Three bytes a character, every list at its limit: every page, queue, batch and setting still fits one message.
        const char Wide = '漢';
        string Full(int length) => new(Wide, length);
        var longest = (long)WaveLimits.Length.TotalMilliseconds;
        var track = new WaveTrack(FieldNotes, Full(WaveLimits.Title), Full(WaveLimits.Name), Full(WaveLimits.Name), Full(WaveLimits.Name), Full(WaveLimits.Genre),
            WaveLimits.Number, WaveLimits.Disc, WaveLimits.Length, WaveLimits.Bpm, true);
        var episode = new WaveEpisode(Episode42, LongField, Full(WaveLimits.Name), Full(WaveLimits.Title), DateTimeOffset.MaxValue.AddDays(-1), WaveLimits.Length, true);
        var playlist = new WavePlaylist(RoadTrip, Full(WaveLimits.Name), [.. Enumerable.Repeat(FieldNotes, WaveLimits.PlaylistTracks)]);
        var item = new QueueEntry(FieldNotes, WaveLimits.Length, DateTimeOffset.MaxValue.AddDays(-1));
        var session = new string('s', WaveIds.MaxActLength);
        var messages = new WaveMessage[]
        {
            new LibraryTracks(WaveLimits.LibraryPages - 1, WaveLimits.LibraryPages, Edition, [.. Enumerable.Repeat(track, WaveLimits.TracksPerPage)]),
            new LibraryEpisodes(WaveLimits.LibraryPages - 1, WaveLimits.LibraryPages, Edition, [.. Enumerable.Repeat(episode, WaveLimits.EpisodesPerPage)]),
            new LibraryPlaylists(WaveLimits.LibraryPages - 1, WaveLimits.LibraryPages, Edition, [.. Enumerable.Repeat(playlist, WaveLimits.PlaylistsPerPage)]),
            new WaveQueue(WaveMedium.Music,
                [.. Enumerable.Range(0, WaveLimits.QueueItems).Select(index => item with { Id = $"t{index:x16}" })], long.MaxValue, WaveSide.Watch, DateTimeOffset.MaxValue.AddDays(-1)),
            new WaveSignals(session, [.. Enumerable.Repeat(new WaveHeard(FieldNotes, WaveSignal.FromShuffle, 23, session, DateTimeOffset.MaxValue.AddDays(-1)), WaveLimits.Signals)]),
            new WaveSettings(WaveLimits.FastestRate, true,
                [.. Enumerable.Range(0, WaveLimits.Shows).Select(index => new ShowSettings($"s{index:x16}", WaveLimits.FastestRate, true))], true,
                [.. Enumerable.Repeat(-WaveLimits.BandGain, WaveLimits.Bands)]),
            new WaveArt(Episode42, [.. Jpeg, .. new byte[WaveLimits.ArtBytes - Jpeg.Length]]),
        };

        Assert.True(longest > 0);
        Assert.All(messages, message =>
        {
            var bytes = WaveCodec.Encode(message);
            Assert.True(bytes.Length <= WaveLimits.MaxBytes, $"{message.GetType().Name}: {bytes.Length} bytes");
            Assert.True(WaveCodec.Decode(message.Path, bytes).Accepted, message.GetType().Name);
        });
    }

    [Fact]
    public void TheLimitsAreTheDecidedOnes()
    {
        // Chosen, not measured (P14 C1): each page's fullest form fits the 64 KB Dash's messages keep.
        Assert.Equal(64 * 1024, WaveLimits.MaxBytes);
        Assert.Equal(
            (40, 5, 500, 50, 1000, 500, 100, 200, 16, 3000),
            (WaveLimits.TracksPerPage, WaveLimits.PlaylistsPerPage, WaveLimits.PlaylistTracks, WaveLimits.EpisodesPerPage, WaveLimits.LibraryPages,
                WaveLimits.QueueItems, WaveLimits.Signals, WaveLimits.Shows, WaveLimits.Bands, WaveLimits.BandGain));
        Assert.Equal((100, 80, 40, 999, 99, 400), (WaveLimits.Title, WaveLimits.Name, WaveLimits.Genre, WaveLimits.Number, WaveLimits.Disc, WaveLimits.Bpm));
        Assert.Equal((500, 3000, 100), (WaveLimits.SlowestRate, WaveLimits.FastestRate, WaveLimits.Loudest));
        Assert.Equal(TimeSpan.FromHours(24), WaveLimits.Length);
        Assert.Equal(24 * 1024, WaveLimits.ArtBytes);
    }

    [Fact]
    public void TheWordsAreFrozen()
    {
        Assert.Equal(["music", "podcast"], Enum.GetValues<WaveMedium>().Select(WaveCodec.Word));
        Assert.Equal(["phone", "watch"], Enum.GetValues<WaveSide>().Select(WaveCodec.Word));
        Assert.Equal(["tracks", "playlists", "episodes"], Enum.GetValues<LibraryPart>().Select(WaveCodec.Word));
        Assert.Equal(["play", "pause", "next", "previous", "seek", "volume", "move"], Enum.GetValues<RemoteCommand>().Select(WaveCodec.Word));
        Assert.Equal(["done", "nothing", "unknown", "failed"], Enum.GetValues<RemoteOutcome>().Select(WaveCodec.Word));
        Assert.Equal(["completed", "skipped", "replayed", "album", "shuffle"], Enum.GetValues<WaveSignal>().Select(WaveCodec.Word));
    }

    [Fact]
    public void TheWireNamesAreFrozen()
    {
        var names = typeof(WaveCodec).GetFields()
            .Where(field => field.IsLiteral && field.FieldType == typeof(string))
            .ToDictionary(field => field.Name, field => (string)field.GetRawConstantValue()!);

        Assert.Equal(
            "v kind ask tracks playlists episodes queue position remote done signals kept settings art part page pages edition tracks playlists episodes id "
            + "title artist album albumArtist genre number disc length bpm phone name show showTitle published played medium items resume resumeAt revision by at "
            + "player item position playing rate volume seq command level to outcome heard track signal hour session count skipSilence shows equalizer bands jpeg",
            string.Join(' ', names.Values));
    }
}
