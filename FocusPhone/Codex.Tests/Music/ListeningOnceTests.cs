using Codex.Domain.Music;
using Xunit;

namespace Codex.Tests.Music;

/// <summary>
/// One play is counted once (P14 C2, W-6.1.8): every event reaches Score's history through one rule, from the phone's
/// recorder or from the wrist, so a batch heard twice is held once, a play the other device already counted is not counted
/// again whichever arrives first, and plays far apart, or on the same device, are each their own.
/// </summary>
public class ListeningOnceTests
{
    private static readonly DateTimeOffset T0 = new(2026, 11, 28, 16, 20, 0, TimeSpan.Zero);

    private const string PhoneSitting = "phone-sitting";

    private static ListeningEvent Phone(string track, ListeningSignal signal, DateTimeOffset at) =>
        new(track, "Folk", "The Juniper Trio", "The Juniper Trio", signal, 16, PhoneSitting, at);

    private static ListeningEvent Wrist(string track, ListeningSignal signal, DateTimeOffset at, string sitting = "sitting-1") =>
        new(track, "Folk", "The Juniper Trio", "The Juniper Trio", signal, 16, ListeningOnce.WristSessionId(sitting), at);

    [Fact]
    public void AWristSittingIsToldApartByItsSession()
    {
        Assert.Equal("wave:sitting-1", ListeningOnce.WristSessionId("sitting-1"));
        Assert.True(ListeningOnce.FromWrist(Wrist("a", ListeningSignal.Completed, T0)));
        Assert.False(ListeningOnce.FromWrist(Phone("a", ListeningSignal.Completed, T0)));
        Assert.Equal(TimeSpan.FromMinutes(15), ListeningOnce.SamePlay);
    }

    [Fact]
    public void NewPlaysAreAllAdmitted()
    {
        var incoming = new[] { Wrist("a", ListeningSignal.PlayedFromAlbum, T0), Wrist("a", ListeningSignal.Completed, T0) };

        var admission = ListeningOnce.Admit([], incoming);

        Assert.Equal(incoming, admission.Admitted);
        Assert.Equal((0, 0), (admission.AlreadyHeld, admission.CountedElsewhere));
    }

    [Fact]
    public void ABatchHeardTwiceIsHeldOnce()
    {
        var batch = new[] { Wrist("a", ListeningSignal.PlayedFromAlbum, T0), Wrist("a", ListeningSignal.Completed, T0) };

        var again = ListeningOnce.Admit(batch, batch);

        Assert.Empty(again.Admitted);
        Assert.Equal(2, again.AlreadyHeld);
    }

    [Fact]
    public void ADuplicateWithinOneBatchIsHeldOnce()
    {
        var one = Wrist("a", ListeningSignal.Skipped, T0);

        var admission = ListeningOnce.Admit([], [one, one]);

        Assert.Equal([one], admission.Admitted);
        Assert.Equal(1, admission.AlreadyHeld);
    }

    [Fact]
    public void APlayThePhoneRecordedIsNotCountedAgainFromTheWrist()
    {
        var phone = new[] { Phone("a", ListeningSignal.PlayedFromAlbum, T0), Phone("a", ListeningSignal.Completed, T0) };
        var wrist = new[] { Wrist("a", ListeningSignal.PlayedFromAlbum, T0.AddMinutes(3)), Wrist("a", ListeningSignal.Completed, T0.AddMinutes(3)) };

        var admission = ListeningOnce.Admit(phone, wrist);

        Assert.Empty(admission.Admitted);
        Assert.Equal(2, admission.CountedElsewhere);
    }

    [Fact]
    public void APlayTheWristCountedIsNotCountedAgainByThePhone()
    {
        var wrist = new[] { Wrist("a", ListeningSignal.PlayedFromShuffle, T0), Wrist("a", ListeningSignal.Completed, T0) };
        var phone = new[] { Phone("a", ListeningSignal.PlayedFromAlbum, T0.AddMinutes(-4)) };

        var admission = ListeningOnce.Admit(wrist, phone);

        Assert.Empty(admission.Admitted);
        Assert.Equal(1, admission.CountedElsewhere);
    }

    [Fact]
    public void PlaysFarApartAreEachCounted()
    {
        var phone = new[] { Phone("a", ListeningSignal.Completed, T0) };

        var admission = ListeningOnce.Admit(phone, [Wrist("a", ListeningSignal.Completed, T0.AddMinutes(16))]);

        Assert.Single(admission.Admitted);
    }

    [Fact]
    public void AnotherTrackIsAnotherPlay()
    {
        var phone = new[] { Phone("a", ListeningSignal.Completed, T0) };

        Assert.Single(ListeningOnce.Admit(phone, [Wrist("b", ListeningSignal.Completed, T0.AddMinutes(1))]).Admitted);
    }

    [Fact]
    public void TheSameDeviceIsNeverTakenForTheOther()
    {
        // A replay on the phone a minute later is the phone's own second play, which its recorder already judged.
        var first = new[] { Phone("a", ListeningSignal.Completed, T0) };
        var replay = new[] { Phone("a", ListeningSignal.Replayed, T0.AddMinutes(1)), Phone("a", ListeningSignal.Completed, T0.AddMinutes(1)) };

        Assert.Equal(replay, ListeningOnce.Admit(first, replay).Admitted);
        Assert.Single(ListeningOnce.Admit([Wrist("a", ListeningSignal.Completed, T0)], [Wrist("a", ListeningSignal.Completed, T0.AddMinutes(1), "sitting-2")]).Admitted);
    }

    [Fact]
    public void TheWindowIsEitherSide()
    {
        var wrist = new[] { Wrist("a", ListeningSignal.Completed, T0) };

        Assert.Empty(ListeningOnce.Admit(wrist, [Phone("a", ListeningSignal.Completed, T0 + ListeningOnce.SamePlay)]).Admitted);
        Assert.Empty(ListeningOnce.Admit(wrist, [Phone("a", ListeningSignal.Completed, T0 - ListeningOnce.SamePlay)]).Admitted);
        Assert.Single(ListeningOnce.Admit(wrist, [Phone("a", ListeningSignal.Completed, T0 + ListeningOnce.SamePlay + TimeSpan.FromSeconds(1))]).Admitted);
    }
}
