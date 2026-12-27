using Codex.Domain.Charts;
using Codex.Infrastructure.Music;
using Codex.Infrastructure.Storage;
using Microsoft.Data.Sqlite;
using Xunit;

namespace Codex.Tests.Charts;

/// <summary>Which copy of a chart moves, between the phone and Drive.</summary>
public class ChartBackupPlanTests
{
    private static readonly DateTimeOffset Then = new(2026, 12, 1, 9, 0, 0, TimeSpan.Zero);

    private static ChartCopy Copy(string md5, int day = 0, bool corrected = false) => new("song", Then.AddDays(day), md5, corrected);

    private static ChartBackupPlan Plan(ChartCopy? phone, string? backed, ChartCopy? drive) => ChartBackup.Plan(
        phone is null ? [] : [new KeptChart(phone, backed)],
        drive is null ? [] : [new DriveChart("d1", drive)]);

    [Fact]
    public void AChartDriveLacksGoesUp() => Assert.Single(Plan(Copy("a"), null, null).Create);

    [Fact]
    public void AChartThePhoneLacksComesBack() => Assert.Single(Plan(null, null, Copy("a")).Restore);

    [Fact]
    public void TheSameChartMovesNothing()
    {
        Assert.Equal(new ChartBackupPlan([], [], [], []), Plan(Copy("a"), "a", Copy("A")), Same);
        Assert.Single(Plan(Copy("a"), null, Copy("a")).Settled);
    }

    [Fact]
    public void AChangeOnThePhoneGoesUpWhateverTheDates()
    {
        var plan = Plan(Copy("b", 0), "a", Copy("a", 5, corrected: true));
        Assert.Equal("b", Assert.Single(plan.Replace).Copy.Md5);
        Assert.Empty(plan.Restore);
    }

    [Fact]
    public void AChangeInDriveComesDownWhateverTheDates() => Assert.Single(Plan(Copy("a", 5), "a", Copy("b")).Restore);

    // After a reset, a song may be charted again before its old chart has come back.
    [Theory]
    [InlineData(false, 9, true, 0, false)]
    [InlineData(true, 0, false, 9, true)]
    [InlineData(false, 9, false, 0, true)]
    [InlineData(true, 0, true, 9, false)]
    public void WithNothingAgreedBeforeTheOneTheOwnerPutRightWinsThenTheNewer(bool phoneRight, int phoneDay, bool driveRight, int driveDay, bool phoneWins)
    {
        var plan = Plan(Copy("a", phoneDay, phoneRight), null, Copy("b", driveDay, driveRight));
        Assert.Equal(phoneWins ? (1, 0) : (0, 1), (plan.Replace.Count, plan.Restore.Count));
    }

    [Fact]
    public void OfTwoFilesForOneSongTheNewerIsRead()
    {
        var plan = ChartBackup.Plan([], [new DriveChart("d1", Copy("a", 1)), new DriveChart("d2", Copy("b", 2))]);
        Assert.Equal("d2", Assert.Single(plan.Restore).Id);
    }

    [Fact]
    public void TheMarksReadBack()
    {
        var copy = Copy("a", 3, corrected: true);
        Assert.Equal(new DriveChart("d1", copy), ChartBackup.FromMarks("d1", ChartBackup.Marks(copy), "a"));
        Assert.Null(ChartBackup.FromMarks("d1", null, "a"));
        Assert.Null(ChartBackup.FromMarks("d1", new Dictionary<string, string> { ["other"] = "x" }, "a"));
    }

    [Theory]
    [InlineData("Harbour Light · Mara Lind", "Harbour Light · Mara Lind.json")]
    [InlineData("AC/DC\\Live", "AC-DC-Live.json")]
    [InlineData(null, "song.json")]
    [InlineData(" ", "song.json")]
    public void TheFileIsNamedForTheSong(string? name, string file) => Assert.Equal(file, ChartBackup.DriveName(name, "song"));

    [Fact]
    public void TheSongsNameReadsBackOffTheFile()
    {
        Assert.Equal("Harbour Light · Mara Lind", ChartBackup.NameFrom("Harbour Light · Mara Lind.json", "song"));
        Assert.Null(ChartBackup.NameFrom("song.json", "song"));
        Assert.Null(ChartBackup.NameFrom(null, "song"));
    }

    private static bool Same(ChartBackupPlan expected, ChartBackupPlan got) =>
        (expected.Create.Count, expected.Replace.Count, expected.Restore.Count, expected.Settled.Count)
        == (got.Create.Count, got.Replace.Count, got.Restore.Count, got.Settled.Count);
}

/// <summary>A whole pass, over the real store and a made-up folder.</summary>
public sealed class ChartBackupRunTests : IDisposable
{
    private static readonly DateTimeOffset Then = new(2026, 12, 1, 9, 0, 0, TimeSpan.Zero);

    private static readonly SongChart Chart = new(
        ChartMaker.Version, new MusicKey(0, false), new BeatGrid([0, 0.5, 1, 1.5, 2], 4, true),
        [new PlacedChord(0, 4, new Chord(0, ChordKind.Major), true, [], false, 0)],
        [], [], [], [], []);

    private static readonly SongChart PutRight = Chart with { Chords = [Chart.Chords[0] with { Yours = true }] };

    private readonly SqliteConnection connection = new("Data Source=:memory:");
    private readonly ChartStore store;
    private readonly FakeFolder drive = new();

    public ChartBackupRunTests()
    {
        connection.Open();
        store = new ChartStore(connection);
    }

    public void Dispose() => connection.Dispose();

    private Task<ChartBackupOutcome> Run(ChartStore? on = null) => new ChartBackupRun(on ?? store, drive).RunAsync(CancellationToken.None);

    [Fact]
    public async Task AChartGoesUpUnderItsSongsNameAndANewPhoneGetsItBack()
    {
        store.Save("song", PutRight, "Harbour Light · Mara Lind", Then);
        Assert.Equal(new ChartBackupOutcome(1, 0, 0), await Run());
        Assert.Equal("Harbour Light · Mara Lind.json", Assert.Single(drive.Files.Values).Name);

        using var other = new SqliteConnection("Data Source=:memory:");
        other.Open();
        var fresh = new ChartStore(other);
        Assert.Equal(new ChartBackupOutcome(0, 1, 0), await Run(fresh));
        Assert.Equal(SongChartCodec.Write(PutRight), SongChartCodec.Write(fresh.Load("song")!));

        drive.Writes = 0;
        Assert.Equal(new ChartBackupOutcome(0, 0, 0), await Run(fresh));
        Assert.Equal(new ChartBackupOutcome(0, 0, 0), await Run());
        Assert.Equal(0, drive.Writes);
    }

    [Fact]
    public async Task AChangeWritesOverItsOwnFile()
    {
        store.Save("song", Chart, "Harbour Light", Then);
        await Run();
        store.Save("song", PutRight, "Harbour Light", Then.AddDays(1));

        Assert.Equal(new ChartBackupOutcome(1, 0, 0), await Run());
        Assert.Equal(SongChartCodec.Write(PutRight), Assert.Single(drive.Files.Values).Text);
    }

    [Fact]
    public async Task OneFailureDoesNotStopTheRest()
    {
        store.Save("one", Chart, "One", Then);
        store.Save("two", Chart, "Two", Then);
        drive.Refuses = "One.json";

        Assert.Equal(new ChartBackupOutcome(1, 0, 1), await Run());
        drive.Refuses = null;
        Assert.Equal(new ChartBackupOutcome(1, 0, 0), await Run());
    }

    [Fact]
    public async Task ABackupThatWontReadIsLeftAloneAndNotKept()
    {
        drive.Put("d1", "Song.json", ChartBackup.Marks(new ChartCopy("song", Then, "", false)), "not a chart");

        Assert.Equal(new ChartBackupOutcome(0, 0, 1), await Run());
        Assert.Empty(store.Ids());
        Assert.Equal("not a chart", drive.Files["d1"].Text);
    }

    [Fact]
    public async Task AChangeMadeWhileABackupComesDownIsKept()
    {
        store.Save("song", Chart, "Song", Then);
        await Run();
        drive.Put("d9", "Song.json", ChartBackup.Marks(new ChartCopy("song", Then.AddDays(2), "", true)), SongChartCodec.Write(PutRight));
        var mine = Chart with { Moved = 2 };
        drive.WhileReading = () => store.Save("song", mine, "Song", Then.AddDays(3));

        await Run();

        Assert.Equal(2, store.Load("song")!.Moved);
    }

    [Fact]
    public async Task AChangeMadeWhileAChartGoesUpGoesUpNext()
    {
        store.Save("song", Chart, "Song", Then);
        drive.WhileWriting = () => store.Save("song", PutRight, "Song", Then);
        await Run();
        drive.WhileWriting = null;

        Assert.Equal(new ChartBackupOutcome(1, 0, 0), await Run());
        Assert.Equal(SongChartCodec.Write(PutRight), Assert.Single(drive.Files.Values).Text);
    }

    /// <summary>The charts made before there was a backup are kept, and go up.</summary>
    [Fact]
    public async Task AnOlderDatabaseKeepsItsCharts()
    {
        using var old = new SqliteConnection("Data Source=:memory:");
        old.Open();
        using (var make = old.CreateCommand())
        {
            make.CommandText = "CREATE TABLE charts (id TEXT NOT NULL PRIMARY KEY, chart TEXT NOT NULL); INSERT INTO charts VALUES ('song', $chart)";
            make.Parameters.AddWithValue("$chart", SongChartCodec.Write(Chart));
            make.ExecuteNonQuery();
        }

        var upgraded = new ChartStore(old);
        Assert.NotNull(upgraded.Load("song"));
        Assert.Equal(new ChartBackupOutcome(1, 0, 0), await Run(upgraded));
        Assert.Equal("song.json", Assert.Single(drive.Files.Values).Name);
        _ = new ChartStore(old);
    }

    [Fact]
    public async Task SeveralOpeningAnOlderDatabaseAtOnceAllOpenIt()
    {
        var path = Path.Combine(Path.GetTempPath(), Guid.NewGuid() + ".db");
        try
        {
            using (var old = Open())
            using (var make = old.CreateCommand())
            {
                make.CommandText = "CREATE TABLE charts (id TEXT NOT NULL PRIMARY KEY, chart TEXT NOT NULL)";
                make.ExecuteNonQuery();
            }

            await Task.WhenAll(Enumerable.Range(0, 8).Select(_ => Task.Run(() =>
            {
                using var mine = Open();
                Assert.Empty(new ChartStore(mine).Kept());
            })));
        }
        finally
        {
            SqliteConnection.ClearAllPools();
            File.Delete(path);
        }

        SqliteConnection Open()
        {
            var opened = new SqliteConnection($"Data Source={path}");
            opened.Open();
            return opened;
        }
    }

    [Fact]
    public void TheLogLineIsCountsOnly() => Assert.Equal("CHARTS backup: 2 up, 1 back, 0 failed", new ChartBackupOutcome(2, 1, 0).Line());

    private sealed class FakeFolder : IMarkedFolder
    {
        public Dictionary<string, (string Name, IDictionary<string, string> Marks, string Text)> Files { get; } = [];

        public int Writes { get; set; }

        public string? Refuses { get; set; }

        public Action? WhileReading { get; set; }

        public Action? WhileWriting { get; set; }

        public void Put(string id, string name, IDictionary<string, string> marks, string text) => Files[id] = (name, marks, text);

        public Task<IReadOnlyList<MarkedFile>> ListAsync(CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<MarkedFile>>([.. Files.Select(file =>
                new MarkedFile(file.Key, file.Value.Name, file.Value.Marks, ChartBackup.Md5(System.Text.Encoding.UTF8.GetBytes(file.Value.Text))))]);

        public Task<byte[]> DownloadAsync(string id, CancellationToken cancellationToken)
        {
            WhileReading?.Invoke();
            return Task.FromResult(System.Text.Encoding.UTF8.GetBytes(Files[id].Text));
        }

        public Task CreateAsync(string name, IDictionary<string, string> marks, Stream content, CancellationToken cancellationToken) =>
            Write("d" + (Files.Count + 1), name, marks, content);

        public Task ReplaceAsync(string id, string? name, IDictionary<string, string> marks, Stream content, CancellationToken cancellationToken) =>
            Write(id, name ?? Files[id].Name, marks, content);

        private Task Write(string id, string name, IDictionary<string, string> marks, Stream content)
        {
            if (name == Refuses)
            {
                throw new IOException("refused");
            }

            Writes++;
            Files[id] = (name, marks, new StreamReader(content).ReadToEnd());
            WhileWriting?.Invoke();
            return Task.CompletedTask;
        }
    }
}

/// <summary>One pass at a time, and changes close together make one.</summary>
public class PassQueueTests
{
    [Fact]
    public async Task RequestsWhileOneRunsMakeOneMore()
    {
        var gate = new TaskCompletionSource();
        var passes = 0;
        var queue = new PassQueue(async () =>
        {
            passes++;
            await gate.Task;
        }, TimeSpan.Zero);

        var running = queue.Request();
        while (Volatile.Read(ref passes) == 0)
        {
            await Task.Yield();
        }

        Assert.Same(running, queue.Request());
        Assert.Same(running, queue.Request());
        gate.SetResult();
        await running;
        Assert.Equal(2, passes);
        await queue.Request();
        Assert.Equal(3, passes);
    }

    [Fact]
    public async Task ChangesCloseTogetherMakeOnePass()
    {
        var passes = 0;
        var queue = new PassQueue(() =>
        {
            passes++;
            return Task.CompletedTask;
        }, TimeSpan.FromMilliseconds(200));

        var running = queue.Request();
        _ = queue.Request();
        await running;
        Assert.Equal(1, passes);
    }
}
