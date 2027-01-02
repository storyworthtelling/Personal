using Codex.Infrastructure.Casting;
using Storyworthtelling.Cast;
using Xunit;

namespace Codex.Tests.Casting;

public class SpeakerWordsTests
{
    private static Speaker Named(string name, SpeakerKind kind = SpeakerKind.Speaker) => new(name, name, kind, "192.0.2.5", 8009);

    private static GroupMember In(string name) => new(name, name, 0.4);

    [Fact]
    public void GroupsComeFirstThenTheRestByName() => Assert.Equal(
        ["Downstairs", "Whole house", "bedroom", "Kitchen"],
        SpeakerWords.InOrder([Named("Kitchen"), Named("Whole house", SpeakerKind.Group), Named("bedroom", SpeakerKind.Display), Named("Downstairs", SpeakerKind.Group)])
            .Select(speaker => speaker.Name));

    [Fact]
    public void AGroupSaysWhoIsInItOnceItAnswers()
    {
        var group = Named("Downstairs", SpeakerKind.Group);

        Assert.Equal("Group", SpeakerWords.Detail(group, null));
        Assert.Equal("Kitchen and Living room", SpeakerWords.Detail(group, [In("Kitchen"), In("Living room")]));
        Assert.Equal("3 speakers", SpeakerWords.Detail(group, [In("Kitchen"), In("Living room"), In("Bedroom")]));
    }

    [Fact]
    public void ASpeakerThatDropsOffSaysWhereTheSongIs()
    {
        var at = new TimeSpan(0, 1, 55);

        Assert.Equal(("Kitchen stopped answering.", "“Harbor Light” is paused on this phone at 1:55."), SpeakerWords.Trouble(SpeakerTrouble.Lost, Named("Kitchen"), "Harbor Light", at));
        Assert.Equal("The sound stayed on this phone.", SpeakerWords.Trouble(SpeakerTrouble.NoAnswer, Named("Kitchen"), "Harbor Light", at).Detail);
        Assert.Equal("Nothing is playing on this phone.", SpeakerWords.Trouble(SpeakerTrouble.Taken, Named("Kitchen"), null, at).Detail);
    }

    [Fact]
    public void SongsPassedOverAreCountedOnce()
    {
        Assert.Equal(("3 songs wouldn’t play on Kitchen.", "They come from Brook Radio and were passed over."), SpeakerWords.PassedOver(3, "Kitchen", "Brook Radio"));
        Assert.Equal(("1 song wouldn’t play on Kitchen.", "It comes from Brook Radio and was passed over."), SpeakerWords.PassedOver(1, "Kitchen", "Brook Radio"));
    }

    [Fact]
    public void TheLogNeverNamesARoom() =>
        Assert.Equal("SPEAKER joined: a television", SpeakerWords.Log("joined", Named("Nursery", SpeakerKind.Television)));
}
