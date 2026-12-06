using Watch.Domain.Beat;

namespace Watch.Tests.Beat;

/// <summary>
/// Texts held during a set (P14 D3, W-7.1.6, A26). Beat cannot reach into another app's buzz, so it holds texts the one way
/// Wear OS allows an app to: the watch's own Do Not Disturb at "priority", and only when the owner gave Beat that access and
/// everything was coming through, so it never changes a choice the owner made. A call comes through as the owner's priority
/// settings say. It lets go when the set ends, and on the next open after a crash, only if the watch is still as it left it.
/// </summary>
public class QuietSetsTests
{
    [Fact]
    public void ASetHoldsTextsWhenBeatMay()
    {
        Assert.Equal(QuietMove.Hold, QuietSets.Decide(inSet: true, access: true, QuietFilter.All, held: false));
    }

    [Fact]
    public void WithoutAccessNothingIsHeld()
    {
        Assert.Equal(QuietMove.NoAccess, QuietSets.Decide(inSet: true, access: false, QuietFilter.All, held: false));
    }

    [Theory]
    [InlineData(QuietFilter.Priority)]
    [InlineData(QuietFilter.Other)]
    public void TheOwnersOwnQuietIsLeftAlone(QuietFilter filter)
    {
        Assert.Equal(QuietMove.None, QuietSets.Decide(inSet: true, access: true, filter, held: false));
    }

    [Fact]
    public void AHeldSetStaysHeld()
    {
        Assert.Equal(QuietMove.None, QuietSets.Decide(inSet: true, access: true, QuietFilter.Priority, held: true));
    }

    [Fact]
    public void TheRestLetsGo()
    {
        Assert.Equal(QuietMove.Release, QuietSets.Decide(inSet: false, access: true, QuietFilter.Priority, held: true));
    }

    [Theory]
    [InlineData(QuietFilter.All)]
    [InlineData(QuietFilter.Other)]
    public void AQuietTheOwnerChangedMeanwhileIsForgottenNotUndone(QuietFilter filter)
    {
        Assert.Equal(QuietMove.Forget, QuietSets.Decide(inSet: false, access: true, filter, held: true));
    }

    [Fact]
    public void AccessTakenAwayMeanwhileIsForgotten()
    {
        Assert.Equal(QuietMove.Forget, QuietSets.Decide(inSet: false, access: false, QuietFilter.Priority, held: true));
    }

    [Fact]
    public void OutsideASetNothingHappens()
    {
        Assert.Equal(QuietMove.None, QuietSets.Decide(inSet: false, access: true, QuietFilter.All, held: false));
    }
}
