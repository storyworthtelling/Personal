using Hardcover.Domain.Unlock;
using Storyworthtelling.Lockdown;

namespace Hardcover.Infrastructure.Lockdown;

public enum LockdownSource
{
    Local,
    Drive,
    Strictest,
}

/// <summary>
/// Which lockdown Hardcover enforces (H23, plan §5.3): a local copy newer than Drive's; else Drive's, merged with
/// an older local copy toward the stricter (<see cref="LockdownSnapshots.Merge"/>); else, with nothing readable,
/// <see cref="LockdownSnapshots.Strictest"/>. Never "no lockdown", which would be the loosest.
/// </summary>
public sealed record LockdownChoice(LockdownSource Source, LockdownSnapshot Snapshot, string LogLine)
{
    /// <param name="local">The copy kept on this phone, if any.</param>
    /// <param name="drive">What Drive gave back, or null when there was no passphrase to open it with.</param>
    public static LockdownChoice Choose(LockdownSnapshot? local, LockdownLoad? drive)
    {
        if (drive is { Status: LockdownLoadStatus.Loaded, Snapshot: { } fromDrive })
        {
            if (local is not null && local.WrittenAtUtc > fromDrive.WrittenAtUtc)
            {
                return new LockdownChoice(LockdownSource.Local, local, "LOCKDOWN from this phone (newer than Drive)");
            }
            var merged = local is null
                ? fromDrive
                : LockdownSnapshots.Merge(fromDrive, local, UnlockStateMachine.DefaultUnlockDelay);
            return new LockdownChoice(LockdownSource.Drive, merged, "LOCKDOWN from Drive");
        }

        if (local is not null)
        {
            return new LockdownChoice(LockdownSource.Local, local,
                $"LOCKDOWN from this phone (Drive: {(drive is null ? "no passphrase" : drive.Status.ToString())})");
        }

        var why = drive is null ? "no passphrase" : drive.Status.ToString();
        return new LockdownChoice(LockdownSource.Strictest, LockdownSnapshots.Strictest, $"LOCKDOWN strictest ({why})");
    }
}
