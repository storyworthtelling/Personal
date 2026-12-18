using Storyworthtelling.Lockdown;
using Storyworthtelling.Voice;
using Storyworthtelling.Voice.Secrets;

namespace Storyworthtelling.Lockdown.Tests;

public class LockdownFileTests
{
    private const string Key = "an example passphrase";

    [Fact]
    public async Task ThePhoneThatMayCreateItWritesTheFirstCopy()
    {
        var drive = new FakeDrive();

        var result = await new LockdownFile(drive).PublishAsync(LockdownSnapshotCodecTests.Sample(), Key, mayCreate: true, CancellationToken.None);

        Assert.Equal(LockdownPublishOutcome.Written, result.Outcome);
        var read = await new LockdownFile(drive).ReadAsync(Key, CancellationToken.None);
        Assert.Equal(LockdownLoadStatus.Loaded, read.Status);
        Assert.Equal(["com.example.game"], read.Snapshot!.SuspendedApps);
    }

    [Fact]
    public async Task APhoneThatMayNotCreateItLeavesDriveEmpty()
    {
        var drive = new FakeDrive();

        var result = await new LockdownFile(drive).PublishAsync(LockdownSnapshotCodecTests.Sample(), Key, mayCreate: false, CancellationToken.None);

        Assert.Equal(LockdownPublishOutcome.Refused, result.Outcome);
        Assert.Null(drive.Content);
    }

    [Fact]
    public async Task TheSameLockdownIsNotWrittenTwice()
    {
        var drive = new FakeDrive();
        var file = new LockdownFile(drive);
        await file.PublishAsync(LockdownSnapshotCodecTests.Sample(), Key, mayCreate: true, CancellationToken.None);

        var again = await file.PublishAsync(
            LockdownSnapshotCodecTests.Sample() with { WrittenAtUtc = DateTimeOffset.UnixEpoch }, Key, mayCreate: true, CancellationToken.None);

        Assert.Equal(LockdownPublishOutcome.Unchanged, again.Outcome);
        Assert.Equal(1, drive.Writes);
    }

    [Fact]
    public async Task AChangedLockdownReplacesTheLastCopy()
    {
        var drive = new FakeDrive();
        var file = new LockdownFile(drive);
        await file.PublishAsync(LockdownSnapshotCodecTests.Sample(), Key, mayCreate: true, CancellationToken.None);

        var changed = LockdownSnapshotCodecTests.Sample() with { SignInSites = ["signin.example.com", "login.example.org"] };
        var result = await file.PublishAsync(changed, Key, mayCreate: true, CancellationToken.None);

        Assert.Equal(LockdownPublishOutcome.Written, result.Outcome);
        Assert.Equal(2, (await file.ReadAsync(Key, CancellationToken.None)).Snapshot!.SignInSites.Count);
    }

    [Fact]
    public async Task AFileThePassphraseDoesNotOpenIsNeverWrittenOver()
    {
        var drive = new FakeDrive { Content = VaultEnvelope.Write(LockdownSnapshotCodec.Write(LockdownSnapshotCodecTests.Sample()), "another passphrase") };
        var before = drive.Content;

        var result = await new LockdownFile(drive).PublishAsync(LockdownSnapshotCodecTests.Sample(), Key, mayCreate: true, CancellationToken.None);

        Assert.Equal(LockdownPublishOutcome.Refused, result.Outcome);
        Assert.Equal(before, drive.Content);
    }

    [Fact]
    public async Task AFileANewerBuildWroteIsNeverWrittenOver()
    {
        var newer = LockdownSnapshotCodecTests.Sample() with { Schema = LockdownSnapshot.CurrentSchema + 1 };
        var drive = new FakeDrive { Content = VaultEnvelope.Write(LockdownSnapshotCodec.Write(newer), Key) };
        var before = drive.Content;

        var result = await new LockdownFile(drive).PublishAsync(LockdownSnapshotCodecTests.Sample(), Key, mayCreate: true, CancellationToken.None);

        Assert.Equal(LockdownPublishOutcome.Refused, result.Outcome);
        Assert.Equal(before, drive.Content);
        Assert.Equal(LockdownLoadStatus.NewerFormat, (await new LockdownFile(drive).ReadAsync(Key, CancellationToken.None)).Status);
    }

    [Fact]
    public async Task AFileThatOpensButIsNotALockdownIsNeverWrittenOver()
    {
        var drive = new FakeDrive { Content = VaultEnvelope.Write("not a lockdown", Key) };
        var before = drive.Content;

        var result = await new LockdownFile(drive).PublishAsync(LockdownSnapshotCodecTests.Sample(), Key, mayCreate: true, CancellationToken.None);

        Assert.Equal(LockdownPublishOutcome.Refused, result.Outcome);
        Assert.Equal(before, drive.Content);
    }

    [Fact]
    public async Task NoPassphraseWritesNothing()
    {
        var drive = new FakeDrive();

        var result = await new LockdownFile(drive).PublishAsync(LockdownSnapshotCodecTests.Sample(), "", mayCreate: true, CancellationToken.None);

        Assert.Equal(LockdownPublishOutcome.NoPassphrase, result.Outcome);
        Assert.Null(drive.Content);
    }

    [Fact]
    public async Task DriveThatCannotBeReachedIsAFailureNotAnEmptyFile()
    {
        var drive = new FakeDrive { Unreachable = new HttpRequestException("offline") };

        var result = await new LockdownFile(drive).PublishAsync(LockdownSnapshotCodecTests.Sample(), Key, mayCreate: true, CancellationToken.None);

        Assert.Equal(LockdownPublishOutcome.Failed, result.Outcome);
        Assert.Equal(LockdownLoadStatus.Unreachable, (await new LockdownFile(drive).ReadAsync(Key, CancellationToken.None)).Status);
    }

    [Fact]
    public async Task AFileThatChangedMeanwhileIsReadAgainBeforeWriting()
    {
        var drive = new FakeDrive();
        var file = new LockdownFile(drive);
        await file.PublishAsync(LockdownSnapshotCodecTests.Sample(), Key, mayCreate: true, CancellationToken.None);
        drive.ChangeOnNextWriteCheck = true;

        var changed = LockdownSnapshotCodecTests.Sample() with { SuspendedApps = [] };
        var result = await file.PublishAsync(changed, Key, mayCreate: true, CancellationToken.None);

        Assert.Equal(LockdownPublishOutcome.Written, result.Outcome);
        Assert.Empty((await file.ReadAsync(Key, CancellationToken.None)).Snapshot!.SuspendedApps);
    }

    [Theory]
    [InlineData(LockdownPublishOutcome.Written, "LOCKDOWN backup written")]
    [InlineData(LockdownPublishOutcome.Unchanged, "LOCKDOWN backup unchanged")]
    [InlineData(LockdownPublishOutcome.NoPassphrase, "LOCKDOWN backup not written: no passphrase")]
    public void TheLogLineIsWordsOnly(LockdownPublishOutcome outcome, string expected)
    {
        Assert.Equal(expected, new LockdownPublish(outcome, "a detail that is not logged").LogLine);
    }

    private sealed class FakeDrive : IDriveTextFile, IDriveFileRevision
    {
        private string? content;
        private int revision;

        public string? Content
        {
            get => content;
            set
            {
                content = value;
                revision++;
            }
        }

        public int Writes { get; private set; }

        public Exception? Unreachable { get; set; }

        /// <summary>Another writer changes the file between the next read and its write check.</summary>
        public bool ChangeOnNextWriteCheck { get; set; }

        private int revisionChecks;

        public Task<string?> ReadAsync(CancellationToken cancellationToken) =>
            Unreachable is { } failure ? Task.FromException<string?>(failure) : Task.FromResult(content);

        public Task WriteAsync(string value, CancellationToken cancellationToken)
        {
            Writes++;
            Content = value;
            return Task.CompletedTask;
        }

        public Task<string?> RevisionAsync(CancellationToken cancellationToken)
        {
            if (Unreachable is { } failure)
            {
                return Task.FromException<string?>(failure);
            }
            if (ChangeOnNextWriteCheck && ++revisionChecks == 2)
            {
                ChangeOnNextWriteCheck = false;
                revision++;
            }
            return Task.FromResult<string?>(revision.ToString());
        }
    }
}
