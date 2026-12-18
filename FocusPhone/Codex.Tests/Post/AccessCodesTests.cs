using Codex.Domain.Post;
using Codex.Domain.Timeline;
using Xunit;

namespace Codex.Tests.Post;

/// <summary>
/// One-time access codes are deleted ten minutes after they arrive, never filed (owner's ruling, Dec 2026): a code is
/// spent once it is typed, and keeping it only leaves a key lying about.
/// </summary>
public class AccessCodesTests
{
    private static readonly DateTimeOffset T0 = new(2026, 12, 18, 9, 0, 0, TimeSpan.Zero);

    private static TimelineItem Text(string from, string words, int minute = 0, bool incoming = true) =>
        new(TimelineItemKind.Message, from, T0.AddMinutes(minute), words, incoming, $"sms:{from}:{minute}");

    [Theory]
    [InlineData("22000", "Your verification code is 482913")]
    [InlineData("2125550101", "482913 is your Example sign-in code. Don’t share it with anyone.")]
    [InlineData("2125550101", "Example: your one-time passcode is 4829. It expires in 5 minutes.")]
    [InlineData("72975", "G-482913 is your Google verification code.")]
    [InlineData("examplebank", "Use 482-913 to log in. We will never call to ask for this code.")]
    [InlineData("2125550101", "Your security code: 482913")]
    [InlineData("33665", "Your login code is 48291302")]
    [InlineData("2125550101", "Do not share this code. 482913")]
    public void AnAccessCodeIsKnown(string from, string words) =>
        Assert.True(AccessCodes.IsCode(Text(from, words)));

    [Theory]
    [InlineData("2125550101", "The door code is 4521, see you at six")]
    [InlineData("2125550101", "Meet at 1800 Example Street")]
    [InlineData("22000", "Your order 48291302 has shipped")]
    [InlineData("2125550101", "What’s the wifi code?")]
    [InlineData("22000", "Your verification is complete")]
    public void AnOrdinaryTextIsNot(string from, string words) =>
        Assert.False(AccessCodes.IsCode(Text(from, words)));

    [Fact]
    public void OnlyAnIncomingTextCanBeACode()
    {
        Assert.False(AccessCodes.IsCode(Text("22000", "Your verification code is 482913", incoming: false)));
        Assert.False(AccessCodes.IsCode(Text("22000", "Your verification code is 482913") with { GroupId = "g1" }));
        var mail = new TimelineItem(TimelineItemKind.Email, "a@example.com", T0, "Your verification code is 482913", true, "mail:1")
        {
            Subject = "Your verification code is 482913",
        };
        Assert.False(AccessCodes.IsCode(mail));
    }

    [Fact]
    public void ACodeIsDueTenMinutesAfterItArrived()
    {
        var code = Text("22000", "Your verification code is 482913");

        Assert.Empty(AccessCodes.Due([code], T0.AddMinutes(9)));
        Assert.Equal([code], AccessCodes.Due([code], T0.AddMinutes(10)));
    }

    [Fact]
    public void TheNextOneIsWhenTheEarliestWaitingCodeComesDue()
    {
        var later = Text("22000", "Your verification code is 111111", minute: 4);
        var sooner = Text("22000", "Your verification code is 222222", minute: 2);
        var spent = Text("22000", "Your verification code is 333333", minute: -30);
        var chat = Text("2125550101", "lunch?", minute: 1);

        Assert.Equal(T0.AddMinutes(12), AccessCodes.NextDue([later, sooner, spent, chat], T0.AddMinutes(3)));
        Assert.Null(AccessCodes.NextDue([chat, spent], T0.AddMinutes(3)));
    }

    [Fact]
    public void ASpentCodeIsOneTenMinutesOld()
    {
        var code = Text("22000", "Your verification code is 482913");

        Assert.False(AccessCodes.IsSpent(code, T0.AddMinutes(9)));
        Assert.True(AccessCodes.IsSpent(code, T0.AddMinutes(10)));
        Assert.False(AccessCodes.IsSpent(Text("2125550101", "lunch at 1230?"), T0.AddDays(1)));
    }
}
