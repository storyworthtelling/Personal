using Constitution.Domain.Health;
using Constitution.Infrastructure.Beat;

namespace Constitution.Tests.Beat;

/// <summary>
/// P14 release D fix round: Beat's four Health Connect writes (<see cref="HealthPermissions.BeatWrites"/>) were declared and never
/// asked for, so every write was refused. They are asked for in the app, when a session from the wrist is waiting for them and not
/// before, once a run, and never on top of another permission's dialog.
/// </summary>
public class BeatWriteAskTests
{
    [Fact]
    public void WhatIsMissingIsTheFourWritesNotGranted()
    {
        Assert.Equal(HealthPermissions.BeatWrites, BeatWriteAsk.Missing(_ => false));
        Assert.Empty(BeatWriteAsk.Missing(_ => true));
        Assert.Equal([HealthPermissions.WriteDistance], BeatWriteAsk.Missing(permission => permission != HealthPermissions.WriteDistance));
    }

    [Fact]
    public void AskedWhenASessionWaitsForThem()
    {
        Assert.True(BeatWriteAsk.ShouldAsk(waiting: 1, missing: HealthPermissions.BeatWrites, askedThisRun: false, anotherAskOpen: false));
    }

    [Fact]
    public void NotAskedUpFront()
    {
        // Nothing waiting: nothing would be written, so nothing is asked (the app asks for nothing up front).
        Assert.False(BeatWriteAsk.ShouldAsk(waiting: 0, missing: HealthPermissions.BeatWrites, askedThisRun: false, anotherAskOpen: false));
    }

    [Fact]
    public void NotAskedWhenGranted()
    {
        Assert.False(BeatWriteAsk.ShouldAsk(waiting: 3, missing: [], askedThisRun: false, anotherAskOpen: false));
    }

    [Fact]
    public void AskedOnceARunAndNotOverAnotherDialog()
    {
        Assert.False(BeatWriteAsk.ShouldAsk(waiting: 1, missing: HealthPermissions.BeatWrites, askedThisRun: true, anotherAskOpen: false));
        Assert.False(BeatWriteAsk.ShouldAsk(waiting: 1, missing: HealthPermissions.BeatWrites, askedThisRun: false, anotherAskOpen: true));
    }

    [Fact]
    public void ItsRequestCodeIsItsOwn()
    {
        Assert.Equal(7312, BeatWriteAsk.RequestCode);
    }
}
