using Hardcover.Infrastructure.Lockdown;
using Storyworthtelling.Lockdown;

namespace Hardcover.Tests.Lockdown;

/// <summary>
/// H23, plan §5.3: which lockdown Hardcover enforces. A newer local copy, else Drive's merged with what is here,
/// else the strictest lockdown there is: never "nothing", which would be the loosest.
/// </summary>
public class LockdownChoiceTests
{
    private static readonly DateTimeOffset Monday = new(2026, 12, 21, 9, 0, 0, TimeSpan.Zero);

    private static LockdownSnapshot Copy(DateTimeOffset written, params string[] suspended) =>
        new() { WrittenAtUtc = written, ApprovedAppsSeeded = true, SuspendedApps = suspended };

    [Fact]
    public void ALocalCopyNewerThanDrivesIsKept()
    {
        var local = Copy(Monday.AddDays(1), "com.example.local");
        var drive = new LockdownLoad(LockdownLoadStatus.Loaded, Copy(Monday, "com.example.drive"));

        var choice = LockdownChoice.Choose(local, drive);

        Assert.Equal(LockdownSource.Local, choice.Source);
        Assert.Same(local, choice.Snapshot);
    }

    [Fact]
    public void DrivesCopyIsMergedWithAnOlderLocalOne()
    {
        var local = Copy(Monday, "com.example.local");
        var drive = new LockdownLoad(LockdownLoadStatus.Loaded, Copy(Monday.AddDays(1), "com.example.drive"));

        var choice = LockdownChoice.Choose(local, drive);

        Assert.Equal(LockdownSource.Drive, choice.Source);
        Assert.Equal(["com.example.drive", "com.example.local"], choice.Snapshot.SuspendedApps);
    }

    [Fact]
    public void DrivesCopyIsTakenWhenThereIsNoLocalOne()
    {
        var drive = new LockdownLoad(LockdownLoadStatus.Loaded, Copy(Monday, "com.example.drive"));

        var choice = LockdownChoice.Choose(null, drive);

        Assert.Equal(LockdownSource.Drive, choice.Source);
        Assert.Equal(["com.example.drive"], choice.Snapshot.SuspendedApps);
    }

    [Theory]
    [InlineData(LockdownLoadStatus.Absent)]
    [InlineData(LockdownLoadStatus.WrongPassphrase)]
    [InlineData(LockdownLoadStatus.Corrupt)]
    [InlineData(LockdownLoadStatus.NewerFormat)]
    [InlineData(LockdownLoadStatus.Unreachable)]
    public void ALocalCopyStandsWhenDriveWillNotOpen(LockdownLoadStatus status)
    {
        var local = Copy(Monday, "com.example.local");

        var choice = LockdownChoice.Choose(local, new LockdownLoad(status, null));

        Assert.Equal(LockdownSource.Local, choice.Source);
        Assert.Same(local, choice.Snapshot);
    }

    [Theory]
    [InlineData(LockdownLoadStatus.Absent)]
    [InlineData(LockdownLoadStatus.WrongPassphrase)]
    [InlineData(LockdownLoadStatus.Corrupt)]
    [InlineData(LockdownLoadStatus.NewerFormat)]
    [InlineData(LockdownLoadStatus.Unreachable)]
    public void NothingReadableIsTheStrictest(LockdownLoadStatus status)
    {
        var choice = LockdownChoice.Choose(null, new LockdownLoad(status, null));

        Assert.Equal(LockdownSource.Strictest, choice.Source);
        Assert.Same(LockdownSnapshots.Strictest, choice.Snapshot);
    }

    [Fact]
    public void NoPassphraseIsTheStrictest()
    {
        Assert.Equal(LockdownSource.Strictest, LockdownChoice.Choose(null, null).Source);
    }

    [Fact]
    public void TheChoiceSaysItselfInWords()
    {
        Assert.Equal("LOCKDOWN from Drive", LockdownChoice.Choose(null,
            new LockdownLoad(LockdownLoadStatus.Loaded, Copy(Monday))).LogLine);
        Assert.Equal("LOCKDOWN strictest (Unreachable)", LockdownChoice.Choose(null,
            new LockdownLoad(LockdownLoadStatus.Unreachable, null)).LogLine);
        Assert.Equal("LOCKDOWN strictest (no passphrase)", LockdownChoice.Choose(null, null).LogLine);
    }
}
