using System.IO.Compression;
using System.Text;
using Codex.Domain.Music;
using Codex.Infrastructure.Music;
using Xunit;

namespace Codex.Tests.Music;

/// <summary>A YouTube Music library from a Google Takeout export, all of it invented.</summary>
public class YouTubeMusicExportTests
{
    private const string Root = "Takeout/YouTube and YouTube Music/";
    private const string Songs = Root + "music (library and uploads)/music library songs.csv";
    private const string SongList =
        "Video ID,Song Title,Album Title,Artist Name 1,Artist Name 2\n" +
        "aaaaaaaaaaa,Harbour Light,Low Tide,Mara Lind,Sol\r\n" +
        "-_bbbbbbbbb,\"Gulls, \"\"Again\"\"\",Low Tide,Mara Lind,\n";

    private static YouTubeMusicExport Export(params (string, string)[] files) => YouTubeMusicExport.Read(files);

    private static Track Answer(string id, string title = "A Video", int seconds = 200) =>
        new("ytm:" + id, title, "Some Channel", "", "", 0, 1, "", TimeSpan.FromSeconds(seconds), Availability: TrackAvailability.Streaming);

    private static YouTubeMusicImport Plan(
        YouTubeMusicExport export, Dictionary<string, Track?>? answers = null, string[]? saved = null, Playlist[]? playlists = null) =>
        YouTubeMusicImport.Plan(export, "ytm:", answers ?? [], (saved ?? []).ToHashSet(), playlists ?? []);

    [Fact]
    public void TheSongListIsReadByItsHeadings()
    {
        var songs = Export((Songs, SongList)).Songs;

        Assert.Equal(new ExportedSong("aaaaaaaaaaa", "Harbour Light", "Low Tide", "Mara Lind, Sol"), songs[0]);
        Assert.Equal(new ExportedSong("-_bbbbbbbbb", "Gulls, \"Again\"", "Low Tide", "Mara Lind"), songs[1]);
    }

    [Fact]
    public void AnotherOrderOfColumnsReadsTheSame()
    {
        var songs = Export((Songs, "\uFEFFSong Title,Artist Name 1,Album Title,Video ID\nHarbour Light,Mara Lind,Low Tide,aaaaaaaaaaa")).Songs;

        Assert.Equal([new ExportedSong("aaaaaaaaaaa", "Harbour Light", "Low Tide", "Mara Lind")], songs);
    }

    [Fact]
    public void APlaylistTakesItsOwnNameAndKeepsItsOrder()
    {
        var lists = Export(
            (Root + "playlists/Rain _ Shine-videos.csv", "Video ID,Playlist Video Creation Timestamp\nbbbbbbbbbbb,2024-01-01T00:00:00+00:00\naaaaaaaaaaa,2024-01-02T00:00:00+00:00\n"),
            (Root + "playlists/playlists.csv", "Playlist ID,Playlist Title (Original),Playlist Title (Original) Language\nPLx,Rain / Shine,en\n"),
            (Root + "playlists/Watch later-videos.csv", "Video ID,Playlist Video Creation Timestamp\nccccccccccc,2024-01-01T00:00:00+00:00\n")).Playlists;

        var list = Assert.Single(lists);
        Assert.Equal("Rain / Shine", list.Name);
        Assert.Equal(["bbbbbbbbbbb", "aaaaaaaaaaa"], list.VideoIds);
    }

    [Theory]
    [InlineData("Playlist ID,Title\nPLx,Rain\n\nVideo ID,Time Added\naaaaaaaaaaa,x\nbbbbbbbbbbb,x\n")]
    [InlineData("Identifiant,Ajout\naaaaaaaaaaa,x\nbbbbbbbbbbb,x\n")]
    public void AnOlderOrForeignPlaylistStillGivesItsVideos(string text) =>
        Assert.Equal(["aaaaaaaaaaa", "bbbbbbbbbbb"], Export(("Rain-videos.csv", text)).Playlists.Single().VideoIds);

    [Theory]
    [InlineData(Songs, true)]
    [InlineData(Root + "playlists/Rain-videos.csv", true)]
    [InlineData(Root + "playlists/playlists.csv", true)]
    [InlineData(Root + "music (library and uploads)/Harbour Light.mp3", false)]
    [InlineData(Root + "music (library and uploads)/music uploads metadata.csv", false)]
    public void OnlyTheListsAreWanted(string path, bool wanted) => Assert.Equal(wanted, YouTubeMusicExport.Wants(path));

    [Fact]
    public void TheListsNamesWinAndYouTubeGivesTheLength()
    {
        var song = Plan(Export((Songs, SongList)), new() { ["ytm:aaaaaaaaaaa"] = Answer("aaaaaaaaaaa") }).Songs[0];

        Assert.Equal(("ytm:aaaaaaaaaaa", "Harbour Light", "Mara Lind, Sol", "Low Tide", "Mara Lind"),
            (song.Id, song.Title, song.ArtistName, song.AlbumName, song.AlbumArtist));
        Assert.Equal(TimeSpan.FromSeconds(200), song.Duration);
        Assert.Equal(TrackAvailability.Streaming, song.Availability);
    }

    [Fact]
    public void EachSongIsCountedOnceAndOnlyNewOnesAreAdded()
    {
        var export = Export((Songs, SongList),
            ("Rain-videos.csv", "Video ID\naaaaaaaaaaa\nccccccccccc\nddddddddddd\neeeeeeeeeee\n"));
        var plan = Plan(export, new() { ["ytm:ccccccccccc"] = Answer("ccccccccccc", "Salt"), ["ytm:ddddddddddd"] = null }, saved: ["ytm:aaaaaaaaaaa"]);

        Assert.Equal(["ytm:-_bbbbbbbbb", "ytm:ccccccccccc"], plan.Songs.Select(song => song.Id));
        Assert.Equal((1, 1, 1), (plan.Already, plan.Gone, plan.Unnamed));
        // The unnamed one keeps its place, so the next time it is named it is in the list.
        Assert.Equal(["ytm:aaaaaaaaaaa", "ytm:ccccccccccc", "ytm:eeeeeeeeeee"], plan.Playlists.Single().TrackIds);
        Assert.Equal("YOUTUBE IMPORT 2 songs, 1 playlists; 1 saved already, 1 gone, 1 unnamed", plan.Log());
    }

    [Fact]
    public void BringingItOverTwiceAddsNothingTwice()
    {
        var export = Export((Songs, SongList), ("Rain-videos.csv", "Video ID\naaaaaaaaaaa\n"));
        var first = Plan(export);

        var again = Plan(export, saved: [.. first.Songs.Select(song => song.Id)], playlists: [.. first.Playlists]);

        Assert.True(again.IsEmpty);
        Assert.Equal("Everything in the export is here already.", again.Found());
    }

    [Fact]
    public void ThePageSaysWhatWouldBeAdded()
    {
        var plan = Plan(Export((Songs, SongList), ("Rain-videos.csv", "Video ID\naaaaaaaaaaa\n")));

        Assert.Equal("2 songs and 1 playlist to bring over.", plan.Found());
        Assert.Equal("2 songs and 1 playlist are in Music now. Covers come in a few at a time.", plan.Done());
    }

    [Fact]
    public void APlaylistFindsASongTheOwnerHasAsAFile()
    {
        var import = Plan(Export((Songs, SongList), ("Rain-videos.csv", "Video ID\naaaaaaaaaaa\n-_bbbbbbbbb\n")));
        var file = new Track("file", "Harbour Light", "Mara Lind", "Low Tide", "Mara Lind", 1, 1, "", TimeSpan.Zero);

        var library = LibraryMerge.Merge([file], import.Songs);

        Assert.Equal(["file", "ytm:-_bbbbbbbbb"], import.Playlists.Single().Tracks(library).Select(track => track.Id));
    }

    [Fact]
    public void AnAlbumsCoverIsAskedForOnce()
    {
        var runs = CoverRuns.Of([.. Plan(Export((Songs, SongList))).Songs, Answer("ccccccccccc"), Answer("ddddddddddd")]);

        Assert.Equal([2, 1, 1], runs.Select(run => run.Count));
    }

    private static byte[] Zip(params (string Path, string Text)[] files)
    {
        using var bytes = new MemoryStream();
        using (var zip = new ZipArchive(bytes, ZipArchiveMode.Create, leaveOpen: true))
        {
            foreach (var (path, text) in files)
            {
                using var entry = zip.CreateEntry(path, CompressionLevel.NoCompression).Open();
                entry.Write(Encoding.UTF8.GetBytes(text));
            }
        }

        return bytes.ToArray();
    }

    private static YouTubeMusicExport? Newest(Dictionary<string, byte[]> drive) => TakeoutArchives.Newest(
        [.. drive.Select(file => new TakeoutFile(file.Key, file.Key, file.Value.Length))],
        file => new BlockStream(new MemoryStream(drive[file.Id])), CancellationToken.None);

    [Fact]
    public void TheListsAreFoundInWhicheverZipHoldsThem()
    {
        var found = Newest(new()
        {
            ["takeout-20300506T070809Z-001.zip"] = Zip(("Takeout/archive_browser.html", "x")),
            ["takeout-20300506T070809Z-1-001.zip"] = Zip((Root + "music (library and uploads)/Salt.mp3", "x"), (Songs, SongList)),
            ["takeout-20300506T070809Z-1-002.zip"] = Zip((Root + "playlists/Rain-videos.csv", "Video ID\naaaaaaaaaaa\n")),
            ["takeout-20290304T050607Z-001.zip"] = Zip((Songs, "Video ID,Song Title\nzzzzzzzzzzz,Old\n")),
        });

        Assert.Equal((2, 1), (found!.Songs.Count, found.Playlists.Count));
    }

    [Fact]
    public void AnExportWithoutTheListsGivesWayToAnOlderOneThatHasThem()
    {
        var found = Newest(new()
        {
            ["takeout-20300506T070809Z-001.zip"] = Zip(("Takeout/archive_browser.html", "x")),
            ["takeout-20290304T050607Z-001.zip"] = Zip((Songs, SongList)),
        });

        Assert.Equal(2, found!.Songs.Count);
    }

    [Fact]
    public void AListTakenOutOfItsZipIsReadToo() =>
        Assert.Equal(2, Newest(new() { ["music library songs.csv"] = Encoding.UTF8.GetBytes(SongList) })!.Songs.Count);

    [Fact]
    public void WithNoExportThereIsNothing() => Assert.Null(Newest([]));

    [Fact]
    public void AZipThatCantBeReadIsNotTakenForAWholeExport() => Assert.Throws<InvalidDataException>(() => Newest(new()
    {
        ["takeout-20300506T070809Z-1-001.zip"] = Zip((Songs, SongList)),
        ["takeout-20300506T070809Z-1-002.zip"] = Encoding.UTF8.GetBytes(new string('x', 500)),
    }));

    [Fact]
    public void OnlyTheEndOfABigZipAndItsListsAreFetched()
    {
        var zip = Zip((Root + "music (library and uploads)/Salt.mp3", new string('x', 3_000_000)), (Songs, SongList));
        var source = new Counting(zip);

        var found = TakeoutArchives.Newest([new("a", "takeout-20300506T070809Z-001.zip", zip.Length)],
            _ => new BlockStream(source, blockSize: 64 * 1024), CancellationToken.None);

        Assert.Equal(2, found!.Songs.Count);
        Assert.InRange(source.Fetched, 1, 200_000);
    }

    private sealed class Counting(byte[] bytes) : MemoryStream(bytes)
    {
        public long Fetched { get; private set; }

        public override int Read(byte[] buffer, int offset, int count)
        {
            var read = base.Read(buffer, offset, count);
            Fetched += read;
            return read;
        }

        public override int Read(Span<byte> buffer)
        {
            var read = base.Read(buffer);
            Fetched += read;
            return read;
        }
    }
}
