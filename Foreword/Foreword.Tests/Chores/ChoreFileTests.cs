using Foreword.Domain.Chores;
using Foreword.Domain.Tasks;
using Foreword.Infrastructure.Chores;
using Storyworthtelling.Household;
using Storyworthtelling.People;
using Storyworthtelling.Voice;
using Xunit;

namespace Foreword.Tests.Chores;

/// <summary>
/// The shared chores, kept in one encrypted merge-safe Drive file both phones write. All names are
/// invented. Each phone works from its own copy and meets the other only through a pass.
/// </summary>
public sealed class ChoreFileTests : IDisposable
{
    private const string Passphrase = "invented-passphrase";
    private static readonly DateOnly Monday = new(2026, 12, 14);

    private readonly string root = Path.Combine(Path.GetTempPath(), "chores-" + Guid.NewGuid().ToString("N"));
    private readonly FakeDrive drive = new();

    public void Dispose()
    {
        if (Directory.Exists(root))
        {
            Directory.Delete(root, recursive: true);
        }
    }

    private ChoreFile Phone(string name, bool owner, string passphrase = Passphrase)
    {
        var directory = Path.Combine(root, name);
        return new ChoreFile(
            new LocalHouseholdStore(directory, ChoreFile.FileName),
            new DriveHouseholdStore(drive, ChoreFile.FileName, () => passphrase, () => owner),
            new PeopleInstallStore(directory),
            new ChoreFileSeams(() => passphrase.Length > 0, () => true, () => DateTimeOffset.UnixEpoch.AddDays(20000)));
    }

    private static SharedChore Chore(string id, string title, int? minutes = null) => new()
    {
        Task = new ForewordTask { Id = id, Title = title, Kind = TaskKind.Once, Minutes = minutes, When = TaskBand.Evening },
    };

    [Fact]
    public async Task AChoreRoundTripsThroughThePhonesCopy()
    {
        var phone = Phone("a", owner: true);
        var chore = SharedChores.Assign(Chore("c1", "Wipe the counters", 15), "robin") with
        {
            ParentId = "big-job",
            DoneOn = Monday,
        };

        await phone.SaveAsync(chore, default);
        var read = (await phone.ReadAsync(default)).Chores;

        var kept = Assert.Single(read);
        Assert.Equal("Wipe the counters", kept.Task.Title);
        Assert.Equal(15, kept.Task.Minutes);
        Assert.Equal(TaskBand.Evening, kept.Task.When);
        Assert.Equal("robin", kept.AssigneeId);
        Assert.Equal("big-job", kept.ParentId);
        Assert.Equal(Monday, kept.DoneOn);
    }

    [Fact]
    public async Task ACapRoundTripsPerPersonAndDay()
    {
        var phone = Phone("a", owner: true);

        await phone.SetCapAsync("robin", DayOfWeek.Tuesday, 15, default);
        await phone.SetCapAsync("sam", DayOfWeek.Tuesday, 45, default);
        var caps = (await phone.ReadAsync(default)).Caps;

        Assert.Equal(15, caps.MinutesFor("robin", DayOfWeek.Tuesday));
        Assert.Equal(45, caps.MinutesFor("sam", DayOfWeek.Tuesday));
        Assert.Equal(30, caps.MinutesFor("robin", DayOfWeek.Monday));
    }

    [Fact]
    public async Task ADeletedChoreIsGone()
    {
        var phone = Phone("a", owner: true);
        await phone.SaveAsync(Chore("c1", "Wipe the counters"), default);

        await phone.DeleteAsync("c1", default);

        Assert.Empty((await phone.ReadAsync(default)).Chores);
    }

    /// <summary>Both phones are peers: what one writes the other reads, and each can change it back.</summary>
    [Fact]
    public async Task TwoPhonesMeetThroughDrive()
    {
        var owner = Phone("owner", owner: true);
        var partner = Phone("partner", owner: false);

        await owner.SaveAsync(Chore("c1", "Wipe the counters"), default);
        await owner.SyncAsync(default);
        await partner.SyncAsync(default);
        var onHers = (await partner.ReadAsync(default)).Chores;
        await partner.SaveAsync(SharedChores.Assign(onHers.Single(), "sam"), default);
        await partner.SyncAsync(default);
        await owner.SyncAsync(default);

        var back = Assert.Single((await owner.ReadAsync(default)).Chores);
        Assert.Equal("sam", back.AssigneeId);
    }

    [Fact]
    public async Task EditsToDifferentChoresOnBothPhonesAreBothKept()
    {
        var owner = Phone("owner", owner: true);
        var partner = Phone("partner", owner: false);
        await owner.SaveAsync(Chore("c1", "Wipe the counters"), default);
        await owner.SaveAsync(Chore("c2", "Empty the dishwasher"), default);
        await owner.SyncAsync(default);
        await partner.SyncAsync(default);

        await owner.SaveAsync(SharedChores.Complete((await owner.ReadAsync(default)).Chores.Single(c => c.Id == "c1"), Monday), default);
        await partner.SaveAsync(SharedChores.Assign((await partner.ReadAsync(default)).Chores.Single(c => c.Id == "c2"), "sam"), default);
        await owner.SyncAsync(default);
        await partner.SyncAsync(default);
        await owner.SyncAsync(default);

        var chores = (await owner.ReadAsync(default)).Chores.ToDictionary(c => c.Id);
        Assert.Equal(Monday, chores["c1"].DoneOn);
        Assert.Equal("sam", chores["c2"].AssigneeId);
    }

    [Fact]
    public async Task ThePartnerCannotCreateTheFileBeforeItIsShared()
    {
        var partner = Phone("partner", owner: false);
        await partner.SaveAsync(Chore("c1", "Wipe the counters"), default);

        var standing = await partner.SyncAsync(default);

        Assert.Equal(ChoreFileState.WaitingForShare, standing.State);
        Assert.Null(drive.Content);
        Assert.Single((await partner.ReadAsync(default)).Chores);
    }

    /// <summary>Never write over a file that will not open (G14): the wrong passphrase leaves Drive exactly as it was.</summary>
    [Fact]
    public async Task AFileThatWillNotOpenIsNeverWrittenOver()
    {
        var owner = Phone("owner", owner: true);
        await owner.SaveAsync(Chore("c1", "Wipe the counters"), default);
        await owner.SyncAsync(default);
        var before = drive.Content;
        var wrong = Phone("wrong", owner: true, passphrase: "another-passphrase");
        await wrong.SaveAsync(Chore("c2", "Take out the bins"), default);

        var standing = await wrong.SyncAsync(default);

        Assert.Equal(ChoreFileState.Unreadable, standing.State);
        Assert.Equal(before, drive.Content);
        await Assert.ThrowsAsync<HouseholdUnreadableException>(() => wrong.SaveAsync(Chore("c3", "More"), default));
    }

    [Fact]
    public async Task WithNoPassphraseThePhoneWorksAloneAndSaysSo()
    {
        var phone = Phone("a", owner: true, passphrase: string.Empty);
        await phone.SaveAsync(Chore("c1", "Wipe the counters"), default);

        var standing = await phone.SyncAsync(default);

        Assert.Equal(ChoreFileState.LocalOnly, standing.State);
        Assert.Single((await phone.ReadAsync(default)).Chores);
    }

    private sealed class FakeDrive : IDriveTextFile
    {
        public string? Content { get; private set; }

        public Task<string?> ReadAsync(CancellationToken cancellationToken) => Task.FromResult(Content);

        public Task WriteAsync(string content, CancellationToken cancellationToken)
        {
            Content = content;
            return Task.CompletedTask;
        }
    }
}
