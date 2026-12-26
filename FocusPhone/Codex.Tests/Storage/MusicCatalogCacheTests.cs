using Codex.Domain.Music;
using Codex.Infrastructure.Storage;
using Microsoft.Data.Sqlite;
using Xunit;

namespace Codex.Tests.Storage;

public class MusicCatalogCacheTests : IDisposable
{
    private readonly SqliteConnection connection;
    private readonly MusicCatalogCache cache;

    public MusicCatalogCacheTests()
    {
        connection = new SqliteConnection("Data Source=:memory:");
        connection.Open();
        cache = new MusicCatalogCache(connection);
    }

    public void Dispose() => connection.Dispose();

    private static Track Tr(string id, string title = "Song", string? artRef = null) =>
        new(id, title, "Artist", "Album", "Artist", 1, 1, "Rock", TimeSpan.FromMinutes(3), artRef);

    [Fact]
    public void Upsert_ThenLoadAll_RoundTrips()
    {
        cache.Upsert([Tr("1", "First"), Tr("2", "Second", artRef: "/art/2.jpg")]);

        var tracks = cache.LoadAll().OrderBy(track => track.Id).ToList();

        Assert.Equal(2, tracks.Count);
        Assert.Equal("First", tracks[0].Title);
        Assert.Null(tracks[0].ArtRef);
        Assert.Equal("/art/2.jpg", tracks[1].ArtRef);
        Assert.Equal(TimeSpan.FromMinutes(3), tracks[1].Duration);
    }

    [Fact]
    public void TheReplayGainRoundTrips()
    {
        cache.Upsert([Tr("1") with { ReplayGainDb = -7.25 }, Tr("2")]);

        var tracks = cache.LoadAll().OrderBy(track => track.Id).ToList();
        Assert.Equal(-7.25, tracks[0].ReplayGainDb);
        Assert.Null(tracks[1].ReplayGainDb);
    }

    [Fact]
    public void Upsert_UpdatesExistingTrackById()
    {
        cache.Upsert([Tr("1", "Old")]);
        cache.Upsert([Tr("1", "New")]);

        var track = Assert.Single(cache.LoadAll());
        Assert.Equal("New", track.Title);
    }

    [Fact]
    public void Delete_RemovesTrack()
    {
        cache.Upsert([Tr("1"), Tr("2")]);

        cache.Delete("1");

        Assert.Equal("2", Assert.Single(cache.LoadAll()).Id);
    }

    // A file that was split into two rows is still one physical file to the scan's
    // delete list — it only ever names the file's own id, never knowing it produced
    // two rows. Deleting by that id has to take both with it, or a removed file would
    // leave its hidden-track half behind forever.
    [Fact]
    public void Delete_RemovesEveryHiddenTrackSplitSegmentOfTheDeletedFile()
    {
        cache.Upsert([
            Tr("file#0") with { SourceFileId = "file", ClipStart = TimeSpan.Zero },
            Tr("file#1") with { SourceFileId = "file", ClipStart = TimeSpan.FromMinutes(4) },
            Tr("2"),
        ]);

        cache.Delete("file");

        Assert.Equal("2", Assert.Single(cache.LoadAll()).Id);
    }

    [Fact]
    public void Clear_EmptiesTheCache()
    {
        cache.Upsert([Tr("1"), Tr("2")]);

        cache.Clear();

        Assert.Empty(cache.LoadAll());
    }

    [Fact]
    public void LoadedTracks_BuildIntoACatalog()
    {
        cache.Upsert([Tr("1", "Alpha"), Tr("2", "Bravo")]);

        var catalog = new MusicCatalog(cache.LoadAll());

        Assert.Equal(["Alpha", "Bravo"], catalog.Songs().Select(track => track.DisplayTitle).ToArray());
    }

    [Fact]
    public void VersionedUpsert_RoundTripsThroughLoadVersions()
    {
        cache.Upsert([
            (Tr("1"), new MusicFileVersion(1000, 2048)),
            (Tr("2"), new MusicFileVersion(3000, 4096)),
        ]);

        var versions = cache.LoadVersions();

        Assert.Equal(new MusicFileVersion(1000, 2048), versions["1"]);
        Assert.Equal(new MusicFileVersion(3000, 4096), versions["2"]);
    }

    [Fact]
    public void VersionedUpsert_UpdatesSignatureOnReupsert()
    {
        cache.Upsert([(Tr("1"), new MusicFileVersion(1000, 2048))]);
        cache.Upsert([(Tr("1"), new MusicFileVersion(5000, 9000))]);

        Assert.Equal(new MusicFileVersion(5000, 9000), cache.LoadVersions()["1"]);
    }

    [Fact]
    public void TrackOnlyUpsert_StoresZeroVersion()
    {
        cache.Upsert([Tr("1")]);

        Assert.Equal(new MusicFileVersion(0, 0), cache.LoadVersions()["1"]);
    }

    // A hidden-track split file's rows carry their own generated ids, never the source file's —
    // the scan diffs by Drive file id, so LoadVersions has to answer to that id (via sourceId)
    // the same way Delete already does, or a split file is seen as "never scanned" forever and
    // re-read on every single pass regardless of whether it changed.
    [Fact]
    public void LoadVersions_FindsAHiddenTrackSplitFileByItsSourceId()
    {
        cache.Upsert(
        [
            (Tr("file#0") with { SourceFileId = "file", ClipStart = TimeSpan.Zero }, new MusicFileVersion(1000, 2048)),
            (Tr("file#1") with { SourceFileId = "file", ClipStart = TimeSpan.FromMinutes(4) }, new MusicFileVersion(1000, 2048)),
        ]);

        Assert.Equal(new MusicFileVersion(1000, 2048), cache.LoadVersions()["file"]);
    }

    [Fact]
    public void Migration_AddsVersionColumnsToAPreexistingTracksTable()
    {
        // Simulate an older cache: a tracks table without the change-signature columns.
        using (var legacy = connection.CreateCommand())
        {
            legacy.CommandText = "DROP TABLE tracks";
            legacy.ExecuteNonQuery();
        }

        using (var legacy = connection.CreateCommand())
        {
            legacy.CommandText = """
                CREATE TABLE tracks (
                    id TEXT NOT NULL PRIMARY KEY, title TEXT NOT NULL, artist TEXT NOT NULL,
                    album TEXT NOT NULL, albumArtist TEXT NOT NULL, trackNumber INTEGER NOT NULL,
                    discNumber INTEGER NOT NULL, genre TEXT NOT NULL, durationTicks INTEGER NOT NULL, artRef TEXT)
                """;
            legacy.ExecuteNonQuery();
        }

        // Re-opening the cache over the legacy table must add the columns without losing rows.
        var upgraded = new MusicCatalogCache(connection);
        upgraded.Upsert([(Tr("1"), new MusicFileVersion(7000, 1234))]);

        Assert.Equal(new MusicFileVersion(7000, 1234), upgraded.LoadVersions()["1"]);
    }

    [Fact]
    public void Upsert_ThenLoadAll_KeepsTheTempo()
    {
        cache.Upsert([Tr("1") with { Bpm = 128 }]);

        Assert.Equal(128, cache.LoadAll().Single().Bpm);
    }

    // Why the Workout tab never kept what it found: a learned tempo was written onto the scan's own row, and the next scan
    // read the file's tags again and wrote "unknown" back over it.
    [Fact]
    public void ALearnedTempoOutlivesTheNextScanOfItsFile()
    {
        var version = new MusicFileVersion(100, 200);
        cache.Upsert([(Tr("1"), version)], readerVersion: 4);
        cache.Tempos.Save("1", new TempoEntry(128, TempoOrigin.Heard));

        Assert.Equal(version, cache.LoadVersions()["1"]);
        cache.Delete("1", releaseSetAside: false);
        cache.Upsert([(Tr("1"), version)], readerVersion: 5);

        Assert.Equal(128, cache.LoadAll().Single().Bpm);
    }

    [Fact]
    public void AFilesOwnTagWinsOverALearnedTempo()
    {
        cache.Upsert([(Tr("1") with { Bpm = 90 }, new MusicFileVersion(1, 1))], readerVersion: 4);
        cache.Tempos.Save("1", new TempoEntry(128, TempoOrigin.Heard));

        Assert.Equal(90, cache.LoadAll().Single().Bpm);
    }

    // What the old lookup did find is on rows with their file's signature taken off, about to be read again.
    [Fact]
    public void ATempoTheOldLookupFoundIsTakenAcross()
    {
        cache.Upsert([Tr("1") with { Bpm = 128 }]);

        var reopened = new MusicCatalogCache(connection);
        reopened.Upsert([(Tr("1"), new MusicFileVersion(100, 200))], readerVersion: 4);

        Assert.Equal(128, reopened.LoadAll().Single().Bpm);
    }

    [Fact]
    public void TheTempoStoreKeepsEverythingItIsGiven()
    {
        var entry = new TempoEntry(0, TempoOrigin.None, new DateTimeOffset(2026, 12, 26, 8, 0, 0, TimeSpan.Zero), 1, 2);
        cache.Tempos.Save("1", entry);

        Assert.Equal(entry, cache.Tempos.LoadAll()["1"]);
    }

    // A cache written before tempo existed must keep its rows and read them back as
    // unknown, so the next scan fills them in rather than the library emptying.
    [Fact]
    public void Cache_AddsTheTempoColumnToAnOlderCache()
    {
        using var older = new SqliteConnection("Data Source=:memory:");
        older.Open();
        using (var create = older.CreateCommand())
        {
            create.CommandText = """
                CREATE TABLE tracks (
                    id TEXT NOT NULL PRIMARY KEY, title TEXT NOT NULL, artist TEXT NOT NULL,
                    album TEXT NOT NULL, albumArtist TEXT NOT NULL, trackNumber INTEGER NOT NULL,
                    discNumber INTEGER NOT NULL, genre TEXT NOT NULL, durationTicks INTEGER NOT NULL,
                    artRef TEXT);
                INSERT INTO tracks VALUES ('1','Old','A','Al','A',1,1,'Rock',0,NULL);
                """;
            create.ExecuteNonQuery();
        }

        var upgraded = new MusicCatalogCache(older).LoadAll().Single();

        Assert.Equal("Old", upgraded.Title);
        Assert.Equal(0, upgraded.Bpm);
    }

    // What the cache remembers about the reader that filled it, so a reader that has
    // learned to read a new tag can tell that every row predates it.
    [Fact]
    public void ReaderVersion_StartsAtZero()
    {
        Assert.Equal(0, cache.ReaderVersion);
    }

    [Fact]
    public void ReaderVersion_RoundTrips()
    {
        cache.ReaderVersion = 2;

        Assert.Equal(2, cache.ReaderVersion);
        Assert.Equal(2, new MusicCatalogCache(connection).ReaderVersion);
    }

    // Each row remembers which reader filled it, so a re-read after the reader learns a new
    // tag is kept file by file: a run that is cut short keeps what it re-read.
    [Fact]
    public void StaleFiles_AreThoseReadByAnOlderReader()
    {
        cache.Upsert([(Tr("old"), new MusicFileVersion(1, 1))], readerVersion: 3);
        cache.Upsert([(Tr("new"), new MusicFileVersion(1, 1))], readerVersion: 4);

        Assert.Equal(["old"], cache.StaleFiles(4));
    }

    [Fact]
    public void StaleFiles_AnswerToASplitFilesSourceId()
    {
        cache.Upsert(
            [(Tr("file#1") with { SourceFileId = "file", ClipStart = TimeSpan.FromMinutes(4) }, new MusicFileVersion(1, 1))],
            readerVersion: 3);

        Assert.Equal(["file"], cache.StaleFiles(4));
    }

    // A cache from before the per-row column: its rows were filled by whichever reader last
    // finished a pass, so they take that version rather than all being stale at once.
    [Fact]
    public void Migration_SeedsEachRowsReaderFromTheLastFinishedPass()
    {
        using var older = new SqliteConnection("Data Source=:memory:");
        older.Open();
        using (var create = older.CreateCommand())
        {
            create.CommandText = """
                CREATE TABLE tracks (
                    id TEXT NOT NULL PRIMARY KEY, title TEXT NOT NULL, artist TEXT NOT NULL,
                    album TEXT NOT NULL, albumArtist TEXT NOT NULL, trackNumber INTEGER NOT NULL,
                    discNumber INTEGER NOT NULL, genre TEXT NOT NULL, durationTicks INTEGER NOT NULL,
                    artRef TEXT);
                INSERT INTO tracks VALUES ('1','Old','A','Al','A',1,1,'Rock',0,NULL);
                CREATE TABLE meta (key TEXT NOT NULL PRIMARY KEY, value TEXT NOT NULL);
                INSERT INTO meta VALUES ('readerVersion', '4');
                """;
            create.ExecuteNonQuery();
        }

        var upgraded = new MusicCatalogCache(older);

        Assert.Empty(upgraded.StaleFiles(4));
        Assert.Equal(["1"], upgraded.StaleFiles(5));
    }

    // The other half of the report. A duplicate set aside used to be deleted outright while
    // its file was still in Drive, so the next scan found it "new", read it, and deleted it
    // again — every scan, for every duplicate. Set aside, it stays known.
    [Fact]
    public void ASetAsideDuplicate_StaysKnownButIsNotInTheCatalog()
    {
        cache.Upsert([(Tr("keep"), new MusicFileVersion(1, 10)), (Tr("dupe"), new MusicFileVersion(2, 20))], readerVersion: 4);

        cache.SetAside([("dupe", "keep")]);

        Assert.Equal(["keep"], cache.LoadAll().Select(track => track.Id));
        Assert.Equal(new MusicFileVersion(2, 20), cache.LoadVersions()["dupe"]);
        Assert.Empty(cache.StaleFiles(4));
        Assert.Equal(["dupe", "keep"], cache.StaleFiles(5).Order());
    }

    // When the copy that was kept leaves Drive, the one set aside is the song now: it is
    // forgotten so the next scan reads it back in.
    [Fact]
    public void DeletingTheKeptCopy_ReleasesWhatWasSetAsideForIt()
    {
        cache.Upsert([(Tr("keep"), new MusicFileVersion(1, 10)), (Tr("dupe"), new MusicFileVersion(2, 20))], readerVersion: 4);
        cache.SetAside([("dupe", "keep")]);

        cache.Delete("keep");

        Assert.False(cache.LoadVersions().ContainsKey("dupe"));
    }

    // Re-reading the kept copy is not losing it: what was set aside for it stays set aside.
    [Fact]
    public void ReplacingTheKeptCopysRows_KeepsWhatWasSetAside()
    {
        cache.Upsert([(Tr("keep"), new MusicFileVersion(1, 10)), (Tr("dupe"), new MusicFileVersion(2, 20))], readerVersion: 4);
        cache.SetAside([("dupe", "keep")]);

        cache.Delete("keep", releaseSetAside: false);

        Assert.True(cache.LoadVersions().ContainsKey("dupe"));
    }

    [Fact]
    public void DeletingASetAsideFile_ForgetsIt()
    {
        cache.Upsert([(Tr("keep"), new MusicFileVersion(1, 10)), (Tr("dupe"), new MusicFileVersion(2, 20))], readerVersion: 4);
        cache.SetAside([("dupe", "keep")]);

        cache.Delete("dupe");

        Assert.False(cache.LoadVersions().ContainsKey("dupe"));
    }

    [Fact]
    public void Upsert_ThenLoadAll_RoundTripsAHiddenTrackSplitSegment()
    {
        cache.Upsert([Tr("file#1", "Bonus") with { SourceFileId = "file", ClipStart = TimeSpan.FromMinutes(4) }]);

        var track = cache.LoadAll().Single();

        Assert.Equal("file", track.SourceFileId);
        Assert.Equal(TimeSpan.FromMinutes(4), track.ClipStart);
        Assert.Equal("file", track.ResolvedSourceId);
    }

    // An ordinary track — never split — must not come back looking like a clip that
    // merely starts at zero; ClipStart has to round-trip as genuinely absent.
    [Fact]
    public void Upsert_ThenLoadAll_AnOrdinaryTrackHasNoClipStart()
    {
        cache.Upsert([Tr("1")]);

        var track = cache.LoadAll().Single();

        Assert.Null(track.SourceFileId);
        Assert.Null(track.ClipStart);
        Assert.Equal("1", track.ResolvedSourceId);
    }

    [Fact]
    public void Upsert_ThenLoadAll_KeepsTheBitrate()
    {
        cache.Upsert([Tr("1") with { Bitrate = 320 }]);

        Assert.Equal(320, cache.LoadAll().Single().Bitrate);
    }

    [Fact]
    public void Cache_AddsTheBitrateColumnToAnOlderCache()
    {
        using var older = new SqliteConnection("Data Source=:memory:");
        older.Open();
        using (var create = older.CreateCommand())
        {
            create.CommandText = """
                CREATE TABLE tracks (
                    id TEXT NOT NULL PRIMARY KEY, title TEXT NOT NULL, artist TEXT NOT NULL,
                    album TEXT NOT NULL, albumArtist TEXT NOT NULL, trackNumber INTEGER NOT NULL,
                    discNumber INTEGER NOT NULL, genre TEXT NOT NULL, durationTicks INTEGER NOT NULL,
                    artRef TEXT, bpm INTEGER NOT NULL DEFAULT 0);
                INSERT INTO tracks VALUES ('1','Old','A','Al','A',1,1,'Rock',0,NULL,0);
                """;
            create.ExecuteNonQuery();
        }

        var upgraded = new MusicCatalogCache(older).LoadAll().Single();

        Assert.Equal("Old", upgraded.Title);
        Assert.Equal(0, upgraded.Bitrate);
    }

    [Fact]
    public void Cache_AddsTheSplitColumnsToAnOlderCache()
    {
        using var older = new SqliteConnection("Data Source=:memory:");
        older.Open();
        using (var create = older.CreateCommand())
        {
            create.CommandText = """
                CREATE TABLE tracks (
                    id TEXT NOT NULL PRIMARY KEY, title TEXT NOT NULL, artist TEXT NOT NULL,
                    album TEXT NOT NULL, albumArtist TEXT NOT NULL, trackNumber INTEGER NOT NULL,
                    discNumber INTEGER NOT NULL, genre TEXT NOT NULL, durationTicks INTEGER NOT NULL,
                    artRef TEXT, bpm INTEGER NOT NULL DEFAULT 0);
                INSERT INTO tracks VALUES ('1','Old','A','Al','A',1,1,'Rock',0,NULL,0);
                """;
            create.ExecuteNonQuery();
        }

        var upgraded = new MusicCatalogCache(older).LoadAll().Single();

        Assert.Equal("Old", upgraded.Title);
        Assert.Null(upgraded.SourceFileId);
        Assert.Null(upgraded.ClipStart);
    }
}
