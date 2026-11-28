using Watch.Domain.Dash;

namespace Watch.Tests.Dash;

/// <summary>
/// The one cut both ends make (the fix round, finding 7): Post cuts a name, a line or a message's words to the wire's
/// limit with an ellipsis, and the wrist knows its own long reply in Post's copy by cutting it the same way.
/// </summary>
public class DashTextTests
{
    [Fact]
    public void ShortWordsStand() => Assert.Equal("On my way.", DashText.Cut("On my way.", DashLimits.MessageText));

    [Fact]
    public void ACutIsTheLimitWithAnEllipsis()
    {
        var cut = DashText.Cut(new string('a', 700), DashLimits.MessageText);

        Assert.Equal(DashLimits.MessageText, cut.Length);
        Assert.EndsWith("…", cut, StringComparison.Ordinal);
    }

    [Fact]
    public void ACutTakesNoSpaceBeforeItsEllipsis() =>
        Assert.Equal("On my…", DashText.Cut("On my way.", 7));

    [Fact]
    public void ACutNeverHalvesAnEmoji()
    {
        var cut = DashText.Cut(new string('a', 637) + "\U0001F600" + "bbb", DashLimits.MessageText);

        Assert.False(char.IsHighSurrogate(cut[^2]));
        Assert.EndsWith("…", cut, StringComparison.Ordinal);
    }
}
