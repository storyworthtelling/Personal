using Hardcover.Domain.Apps;

namespace Hardcover.Tests.Apps;

/// <summary>
/// Flyleaf's shelf hides an app opened and closed within ten seconds; the suspend that goes with it is Hardcover's
/// once it is the owner. Flyleaf sends the whole list with each app's end time, and Hardcover holds what hasn't ended.
/// </summary>
public class HiddenForNowListTests
{
    private static readonly DateTimeOffset Now = new(2027, 1, 8, 9, 0, 0, TimeSpan.Zero);

    [Fact]
    public void WhatHasNotEndedIsHeld()
    {
        var list = HiddenForNowList.Read(
            ["com.example.a", "com.example.b"],
            [Now.AddMinutes(30).ToUnixTimeMilliseconds(), Now.AddMinutes(-1).ToUnixTimeMilliseconds()]);

        Assert.Equal(["com.example.a"], list!.ActiveAt(Now));
    }

    [Fact]
    public void AListThatDoesNotLineUpIsRefusedWhole()
    {
        Assert.Null(HiddenForNowList.Read(["com.example.a"], []));
        Assert.Null(HiddenForNowList.Read(null, null));
        Assert.Null(HiddenForNowList.Read(["not a package"], [1]));
    }

    [Fact]
    public void AnEmptyListIsAListWithNothingInIt()
    {
        Assert.Empty(HiddenForNowList.Read([], [])!.ActiveAt(Now));
    }

    [Fact]
    public void ItGoesRoundItsOwnCodec()
    {
        var list = HiddenForNowList.Read(["com.example.a"], [Now.AddHours(1).ToUnixTimeMilliseconds()])!;
        Assert.Equal(["com.example.a"], HiddenForNowList.Decode(HiddenForNowList.Encode(list))!.ActiveAt(Now));
        Assert.Null(HiddenForNowList.Decode("nonsense"));
    }
}
