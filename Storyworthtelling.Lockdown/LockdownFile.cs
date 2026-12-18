using Storyworthtelling.Voice;
using Storyworthtelling.Voice.Secrets;

namespace Storyworthtelling.Lockdown;

public enum LockdownPublishOutcome
{
    /// <summary>Written and read back.</summary>
    Written,

    /// <summary>Drive already holds this lockdown; nothing was sent.</summary>
    Unchanged,

    /// <summary>This phone has no vault passphrase, so nothing was read or written.</summary>
    NoPassphrase,

    /// <summary>What is in Drive must not be written over, or this phone may not create the file.</summary>
    Refused,

    /// <summary>Drive could not be read or written; try again on the next pass.</summary>
    Failed,
}

/// <summary>What one publish came to. <see cref="Detail"/> is for the screen and never reaches the log.</summary>
public sealed record LockdownPublish(LockdownPublishOutcome Outcome, string? Detail = null)
{
    /// <summary>Whether the file in Drive now holds what was published.</summary>
    public bool Settled => Outcome is LockdownPublishOutcome.Written or LockdownPublishOutcome.Unchanged;

    /// <summary>One log line, words only: never a package, a site, an account or the detail.</summary>
    public string LogLine => Outcome switch
    {
        LockdownPublishOutcome.Written => "LOCKDOWN backup written",
        LockdownPublishOutcome.Unchanged => "LOCKDOWN backup unchanged",
        LockdownPublishOutcome.NoPassphrase => "LOCKDOWN backup not written: no passphrase",
        LockdownPublishOutcome.Refused => "LOCKDOWN backup not written: refused",
        _ => "LOCKDOWN backup not written: Drive failed",
    };
}

public enum LockdownLoadStatus
{
    Absent,
    Loaded,
    WrongPassphrase,
    Corrupt,
    NewerFormat,
    Unreachable,
}

public sealed record LockdownLoad(LockdownLoadStatus Status, LockdownSnapshot? Snapshot);

/// <summary>
/// <see cref="FileName"/> in the owner's Drive, sealed under the vault passphrase by the suite's sealed-file rule
/// (G14): never written over when it will not open, was written by a newer build or is not a lockdown; a write is
/// checked against the revision it read at and read back. There is one writer at a time (Flyleaf while it is
/// the device owner, Hardcover after), so a newer lockdown replaces the older whole rather than merging into it.
/// </summary>
public sealed class LockdownFile
{
    /// <summary>The file's name in Drive. Frozen: a renamed file is a lockdown nobody finds.</summary>
    public const string FileName = "storyworthtelling-hardcover-sealed.json";

    /// <summary>How many times one publish reads again after finding the file changed under it.</summary>
    public const int MaxConflicts = 3;

    private readonly SealedDriveFile sealedFile;

    public LockdownFile(IDriveTextFile file)
    {
        ArgumentNullException.ThrowIfNull(file);
        sealedFile = new SealedDriveFile(file, LockdownSnapshotCodec.IsNewerSchema);
    }

    public async Task<LockdownLoad> ReadAsync(string passphrase, CancellationToken cancellationToken)
    {
        if (string.IsNullOrEmpty(passphrase))
        {
            return new LockdownLoad(LockdownLoadStatus.WrongPassphrase, null);
        }

        var read = await sealedFile.ReadAsync(passphrase, cancellationToken);
        return Interpret(read);
    }

    public async Task<LockdownPublish> PublishAsync(
        LockdownSnapshot snapshot, string passphrase, bool mayCreate, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        if (string.IsNullOrEmpty(passphrase))
        {
            return new LockdownPublish(LockdownPublishOutcome.NoPassphrase, "There is no vault passphrase on this phone.");
        }

        for (var attempt = 1; ; attempt++)
        {
            var read = await sealedFile.ReadAsync(passphrase, cancellationToken);
            var load = Interpret(read);
            switch (load.Status)
            {
                case LockdownLoadStatus.Unreachable:
                    return new LockdownPublish(LockdownPublishOutcome.Failed, read.Detail);
                case LockdownLoadStatus.Loaded
                    when LockdownSnapshotCodec.Fingerprint(load.Snapshot!) == LockdownSnapshotCodec.Fingerprint(snapshot):
                    return new LockdownPublish(LockdownPublishOutcome.Unchanged);
                case LockdownLoadStatus.Loaded:
                case LockdownLoadStatus.Absent:
                    break;
                default:
                    return new LockdownPublish(LockdownPublishOutcome.Refused,
                        $"The lockdown file in Drive is left as it is ({load.Status}).");
            }

            var written = await sealedFile.WriteAsync(
                LockdownSnapshotCodec.Write(snapshot), passphrase, read, new SealedWriteOptions(MayCreate: mayCreate), cancellationToken);
            switch (written.Outcome)
            {
                case SealedWriteOutcome.Written:
                    return new LockdownPublish(LockdownPublishOutcome.Written);
                case SealedWriteOutcome.Conflict when attempt <= MaxConflicts:
                    continue;
                case SealedWriteOutcome.Refused:
                    return new LockdownPublish(LockdownPublishOutcome.Refused, written.Detail);
                default:
                    return new LockdownPublish(LockdownPublishOutcome.Failed, written.Detail);
            }
        }
    }

    private static LockdownLoad Interpret(SealedRead read) => read.Status switch
    {
        SealedReadStatus.Absent => new LockdownLoad(LockdownLoadStatus.Absent, null),
        SealedReadStatus.WrongPassphrase => new LockdownLoad(LockdownLoadStatus.WrongPassphrase, null),
        SealedReadStatus.Corrupt => new LockdownLoad(LockdownLoadStatus.Corrupt, null),
        SealedReadStatus.NewerFormat => new LockdownLoad(LockdownLoadStatus.NewerFormat, null),
        SealedReadStatus.Unreachable => new LockdownLoad(LockdownLoadStatus.Unreachable, null),
        _ => LockdownSnapshotCodec.Read(read.Plaintext) switch
        {
            { Status: LockdownReadStatus.Read } parsed => new LockdownLoad(LockdownLoadStatus.Loaded, parsed.Snapshot),
            { Status: LockdownReadStatus.NewerSchema } => new LockdownLoad(LockdownLoadStatus.NewerFormat, null),
            _ => new LockdownLoad(LockdownLoadStatus.Corrupt, null),
        },
    };
}
