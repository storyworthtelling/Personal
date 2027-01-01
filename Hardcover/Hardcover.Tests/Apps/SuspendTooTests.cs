using Hardcover.Domain.Apps;

namespace Hardcover.Tests.Apps;

/// <summary>
/// H12 and H13: Flyleaf's Unshelf card can ask Hardcover to suspend the book too, and its undo can take that back,
/// but only within the undo window and only for a suspend that card asked for. Anything else stays Admin mode's.
/// </summary>
public class SuspendTooTests
{
    private static readonly DateTimeOffset Now = new(2027, 1, 8, 9, 0, 0, TimeSpan.Zero);
    private static readonly TimeSpan Window = TimeSpan.FromSeconds(6);

    private static SuspendAnswer Ask(string package, bool undo = false, bool owner = true, DateTimeOffset? askedAt = null) =>
        SuspendToo.Decide(new SuspendAsk(package, undo), owner, askedAt, Now, Window);

    [Fact]
    public void AnOutsideAppIsSuspended()
    {
        Assert.Equal(SuspendAnswer.Kept, Ask("com.example.video"));
    }

    [Fact]
    public void ASuiteOrGoogleAppIsRefused()
    {
        Assert.Equal(SuspendAnswer.Refused, Ask("com.storyworthtelling.pulp"));
        Assert.Equal(SuspendAnswer.Refused, Ask("com.google.android.youtube"));
        Assert.Equal(SuspendAnswer.Refused, Ask("not a package"));
    }

    [Fact]
    public void NothingIsDoneUntilHardcoverIsTheOwner()
    {
        Assert.Equal(SuspendAnswer.NotOwner, Ask("com.example.video", owner: false));
    }

    [Fact]
    public void AnUndoInsideTheWindowLetsGo()
    {
        Assert.Equal(SuspendAnswer.Kept, Ask("com.example.video", undo: true, askedAt: Now.AddSeconds(-4)));
    }

    [Fact]
    public void AnUndoLateOrForASuspendTheCardNeverAskedIsRefused()
    {
        Assert.Equal(SuspendAnswer.Refused, Ask("com.example.video", undo: true, askedAt: Now.AddSeconds(-7)));
        Assert.Equal(SuspendAnswer.Refused, Ask("com.example.video", undo: true, askedAt: null));
    }
}
