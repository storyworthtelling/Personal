using Codex.Domain.Apps;
using Codex.Domain.Policy;
using Xunit;

namespace Codex.Tests.Apps;

public class HiddenForNowTests
{
    private const string Bargain = "com.example.bargain";
    private const string Reader = "com.example.reader";
    private static readonly TimeZoneInfo Zone = TimeZoneInfo.CreateCustomTimeZone("test", TimeSpan.FromHours(-6), "test", "test");
    private static readonly IReadOnlySet<string> Nothing = new HashSet<string>();

    private static DateTimeOffset At(int day, int hour, int minute = 0) => new(2026, 12, day, hour, minute, 0, TimeSpan.FromHours(-6));

    [Fact]
    public void TheFirstQuickCloseHidesForAnHour()
    {
        var hidden = HiddenForNow.Empty.After(Bargain, At(26, 15, 15), Zone);

        Assert.Equal(At(26, 16, 15), Assert.Single(hidden.At(At(26, 15, 16))).BackAt);
        Assert.Empty(hidden.At(At(26, 16, 15)));
    }

    [Fact]
    public void TheSecondThatDayHidesUntilFiveTheNextMorning()
    {
        var hidden = HiddenForNow.Empty.After(Bargain, At(26, 15), Zone).After(Bargain, At(26, 18), Zone);

        Assert.Equal(At(27, 5), Assert.Single(hidden.At(At(26, 18))).BackAt);
    }

    [Fact]
    public void AfterMidnightIsStillTheSameDay()
    {
        var hidden = HiddenForNow.Empty.After(Bargain, At(26, 22), Zone).After(Bargain, At(27, 1), Zone);

        Assert.Equal(At(27, 5), Assert.Single(hidden.At(At(27, 1))).BackAt);
    }

    [Fact]
    public void TheCountStartsOverAtFive()
    {
        var hidden = HiddenForNow.Empty.After(Bargain, At(26, 22), Zone).After(Bargain, At(27, 5, 30), Zone);

        Assert.Equal(At(27, 6, 30), Assert.Single(hidden.At(At(27, 5, 31))).BackAt);
    }

    [Fact]
    public void EachAppIsCountedByItself()
    {
        var hidden = HiddenForNow.Empty.After(Bargain, At(26, 15), Zone).After(Reader, At(26, 15, 5), Zone);

        Assert.Equal([At(26, 16), At(26, 16, 5)], hidden.At(At(26, 15, 6)).Select(app => app.BackAt));
        Assert.Equal(At(26, 16), hidden.NextBack(At(26, 15, 6)));
    }

    [Fact]
    public void BringingOneBackTakesFiveMinutesAndCanBeCalledOff()
    {
        var asked = HiddenForNow.Empty.After(Bargain, At(26, 15), Zone).BringBack(Bargain, At(26, 15, 10));

        Assert.Single(asked.At(At(26, 15, 14)));
        Assert.Empty(asked.At(At(26, 15, 15)));
        Assert.Equal(At(26, 15, 15), Assert.Single(asked.BringBack(Bargain, At(26, 15, 12)).Apps).BackAt);
        Assert.Equal(At(26, 16), Assert.Single(asked.KeepHidden(Bargain).Apps).BackAt);
    }

    [Fact]
    public void TheWaitNeverOutlastsTheHiding()
    {
        var asked = HiddenForNow.Empty.After(Bargain, At(26, 15), Zone).BringBack(Bargain, At(26, 15, 58));

        Assert.Equal(At(26, 16), Assert.Single(asked.Apps).BackAt);
    }

    [Fact]
    public void ABookBroughtBackAndQuicklyClosedAgainIsGoneUntilMorning()
    {
        var hidden = HiddenForNow.Empty.After(Bargain, At(26, 15), Zone).BringBack(Bargain, At(26, 15, 1))
            .Pruned(At(26, 15, 6)).After(Bargain, At(26, 15, 7), Zone);

        Assert.Equal(At(27, 5), Assert.Single(hidden.At(At(26, 15, 8))).BackAt);
    }

    [Fact]
    public void PhoneTextsPostAndMapsAreNeverHidden()
    {
        var phoneAndText = new HashSet<string> { "com.example.dialer", "com.example.texts" };

        Assert.False(HiddenForNow.MayHide("com.example.dialer", phoneAndText));
        Assert.False(HiddenForNow.MayHide("com.example.texts", phoneAndText));
        Assert.False(HiddenForNow.MayHide(PolicyContext.CommunicationPackage, phoneAndText));
        Assert.False(HiddenForNow.MayHide(PolicyContext.MapsPackage, phoneAndText));
        Assert.True(HiddenForNow.MayHide(PolicyContext.AudioPackage, phoneAndText));
        Assert.True(HiddenForNow.MayHide(PolicyContext.GeminiPackage, phoneAndText));
    }

    [Fact]
    public void TheSuiteAndTheClockLeaveTheShelfButKeepRunning()
    {
        const string clock = "com.example.clock";
        var hidden = new[] { Bargain, clock, PolicyContext.AudioPackage, PolicyContext.PlayStorePackage, PolicyContext.SettingsPackage }
            .Aggregate(HiddenForNow.Empty, (book, package) => book.After(package, At(26, 15), Zone));

        Assert.Equal([Bargain], hidden.Blocked(At(26, 15, 1), new HashSet<string> { clock }));
        Assert.Empty(hidden.Blocked(At(26, 16), Nothing));
    }

    [Fact]
    public void TheLineSaysWhenItIsBack()
    {
        var now = At(26, 15, 20);

        Assert.Equal("Back at 4:15 pm", HiddenForNow.Line(new(Bargain, At(26, 16, 15)), now, Zone));
        Assert.Equal("Back tomorrow at 5:00 am", HiddenForNow.Line(new(Bargain, At(27, 5)), now, Zone));
        Assert.Equal("Back at 5:00 am", HiddenForNow.Line(new(Bargain, At(27, 5)), At(27, 1), Zone));
        Assert.Equal("Back in 4 min 32 sec", HiddenForNow.Line(new(Bargain, At(27, 5), now.AddSeconds(272)), now, Zone));
        Assert.Equal("None", HiddenForNow.Meta(0));
        Assert.Equal("1 app", HiddenForNow.Meta(1));
    }

    [Fact]
    public void ItIsKeptWholeAndGarbageReadsAsNothing()
    {
        var hidden = HiddenForNow.Empty.After(Bargain, At(26, 15), Zone).BringBack(Bargain, At(26, 15, 1));
        var read = HiddenForNowCodec.Read(HiddenForNowCodec.Write(hidden));

        Assert.Equal(hidden.Day, read.Day);
        Assert.Equal(hidden.Counts, read.Counts);
        Assert.Equal(hidden.Apps, read.Apps);
        Assert.Empty(HiddenForNowCodec.Read("not json").Apps);
        Assert.Empty(HiddenForNowCodec.Read("{}").Apps);
        Assert.Empty(HiddenForNowCodec.Read(null).Apps);
    }
}
