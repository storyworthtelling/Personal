using Codex.Domain.Post;
using Codex.Domain.Timeline;
using Xunit;

namespace Codex.Tests.Post;

// One buzz per text, whichever route brought it in. A text reaches Post through the
// Messages-for-Web bridge and through Messages' own notification, and until now only the
// notification route alerted — so with the bridge delivering on time and the listener not
// bound (its access is granted by hand, and a factory reset takes it away), texts arrived
// with no buzz on the phone or the wrist. Both routes now ask the same question, and the
// second copy of one text stays quiet.
public class ArrivalAlertsTests
{
    private static readonly DateTimeOffset Now = DateTimeOffset.FromUnixTimeMilliseconds(1_780_000_000_000);

    private static TimelineItem Text(string sender, string words, TimeSpan before, string source, bool incoming = true) =>
        new(TimelineItemKind.Message, sender, Now - before, words, incoming, source);

    private static ArrivalHeard Heard(string sender, string words, TimeSpan before) =>
        new(sender, ArrivalAlerts.Fingerprint(words), Now - before);

    [Fact]
    public void ATextNobodyAlertedFor_Alerts()
    {
        var bridge = Text("5550100001", "Running late", TimeSpan.FromSeconds(4), "gm:m1");

        Assert.True(ArrivalAlerts.ShouldAlert(bridge, [], Now));
    }

    [Fact]
    public void TheSameTextFromTheOtherRoute_StaysQuiet()
    {
        var listener = Text("5550100001", "Running late", TimeSpan.FromSeconds(3), "5550100001:1");
        var heard = new[] { Heard("5550100001", "Running late", TimeSpan.FromSeconds(4)) };

        Assert.False(ArrivalAlerts.ShouldAlert(listener, heard, Now));
    }

    [Fact]
    public void TheSameWordsFromSomeoneElse_StillAlert()
    {
        var other = Text("5550100002", "ok", TimeSpan.FromSeconds(2), "gm:m2");
        var heard = new[] { Heard("5550100001", "ok", TimeSpan.FromSeconds(3)) };

        Assert.True(ArrivalAlerts.ShouldAlert(other, heard, Now));
    }

    // A notification may name the sender rather than give a number, when the name is not in
    // the address book's reverse lookup; the words and the moment are then what match.
    [Fact]
    public void ANamedSenderMatchesTheNumberedCopy_ByWordsAndTime()
    {
        var listener = Text("avery example", "Running late", TimeSpan.FromSeconds(3), "avery example:1");
        var heard = new[] { Heard("5550100001", "Running late", TimeSpan.FromSeconds(5)) };

        Assert.False(ArrivalAlerts.ShouldAlert(listener, heard, Now));
    }

    [Fact]
    public void TheSameWordsAgainLater_AlertAgain()
    {
        var second = Text("5550100001", "ok", TimeSpan.Zero, "gm:m3");
        var heard = new[] { Heard("5550100001", "ok", ArrivalAlerts.Window + TimeSpan.FromMinutes(1)) };

        Assert.True(ArrivalAlerts.ShouldAlert(second, heard, Now));
    }

    [Fact]
    public void TheOwnersOwnText_NeverAlerts()
    {
        var mine = Text("5550100001", "On my way", TimeSpan.FromSeconds(2), "gm:m4", incoming: false);

        Assert.False(ArrivalAlerts.ShouldAlert(mine, [], Now));
    }

    // The bridge brings history in after a reconnect; an old message is news to Post, not to anyone.
    [Fact]
    public void AStaleText_DoesNotAlert()
    {
        var old = Text("5550100001", "From this morning", TextAlerts.Fresh + TimeSpan.FromMinutes(1), "gm:m5");

        Assert.False(ArrivalAlerts.ShouldAlert(old, [], Now));
    }

    [Fact]
    public void AMailOrCall_NeverAlertsHere()
    {
        var mail = new TimelineItem(TimelineItemKind.Email, "someone@example.com", Now, "Hello", true, "mail:1");

        Assert.False(ArrivalAlerts.ShouldAlert(mail, [], Now));
    }

    [Fact]
    public void Remember_KeepsWhatWasAlerted_AndLetsTheOldGo()
    {
        var kept = ArrivalAlerts.Remember(
            [Heard("5550100002", "Old", TimeSpan.FromMinutes(30)), Heard("5550100003", "Recent", TimeSpan.FromMinutes(1))],
            Text("5550100001", "Running late", TimeSpan.Zero, "gm:m1"),
            Now);

        Assert.Equal([ArrivalAlerts.Fingerprint("Recent"), ArrivalAlerts.Fingerprint("Running late")], kept.Select(heard => heard.Fingerprint));
    }

    [Fact]
    public void Remember_HoldsAtMostItsCap()
    {
        var many = Enumerable.Range(0, ArrivalAlerts.Cap + 10)
            .Select(i => Heard("5550100001", $"m{i}", TimeSpan.FromSeconds(ArrivalAlerts.Cap + 10 - i)))
            .ToList();

        var kept = ArrivalAlerts.Remember(many, Text("5550100001", "last", TimeSpan.Zero, "gm:x"), Now);

        Assert.Equal(ArrivalAlerts.Cap, kept.Count);
        Assert.Equal(ArrivalAlerts.Fingerprint("last"), kept[^1].Fingerprint);
    }

    [Fact]
    public void TheMemory_RoundTrips_AndAnUnreadableOneIsEmpty()
    {
        var heard = new[] { Heard("5550100001", "Line one\nwith a | bar", TimeSpan.FromSeconds(4)) };

        var read = ArrivalAlerts.Read(ArrivalAlerts.Write(heard));

        Assert.Equal(heard, read);
        Assert.Empty(ArrivalAlerts.Read("not the memory"));
        Assert.Empty(ArrivalAlerts.Read(null));
    }

    // The memory holds a fingerprint of the words, never the words themselves, so the
    // preferences file never keeps a copy of anyone's text.
    [Fact]
    public void TheStoredMemory_HoldsNoWords()
    {
        var stored = ArrivalAlerts.Write([Heard("5550100001", "Meet at the clinic", TimeSpan.Zero)]);

        Assert.DoesNotContain("clinic", stored, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void ABridgeTextFromOnePerson_AlertsOnTheirThread_InTheirName()
    {
        var item = Text("5550100001", "Running late", TimeSpan.Zero, "gm:m1");

        var alert = ArrivalAlerts.AlertFor(item, "Avery Example", groupTitle: null);

        Assert.Equal(new TextAlert("5550100001", "Avery Example", "Running late", 1, item.TimestampUtc, "Avery Example"), alert);
    }

    [Fact]
    public void ABridgeGroupText_AlertsOnTheGroup_NamingWhoSpoke()
    {
        var item = Text("5550100002", "", TimeSpan.Zero, "gm:m2") with { GroupId = "gm:c9" };

        var alert = ArrivalAlerts.AlertFor(item, "Blake Example", groupTitle: null);

        Assert.Equal(TimelineMerger.GroupThreadKey("gm:c9"), alert.ThreadKey);
        Assert.Equal("Group", alert.Title);
        Assert.Equal("Blake Example: New message", alert.Line);
    }
}
