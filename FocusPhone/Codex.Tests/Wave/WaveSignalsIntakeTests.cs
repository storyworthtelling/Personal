using Codex.Domain.Music;
using Codex.Infrastructure.Wave;
using Watch.Domain.Wave;
using Xunit;
using static Codex.Tests.Wave.ScoreFixtures;

namespace Codex.Tests.Wave;

/// <summary>
/// Plays on the watch count toward the taste profile (A18, P14 C2, W-6.1.8), as plays on the phone do, and once: each signal
/// becomes the event the phone's own recorder makes, from Score's own track, in a sitting of the wrist's; a batch heard
/// twice, or a play the phone also recorded, adds nothing more.
/// </summary>
public class WaveSignalsIntakeTests
{
    private static readonly WaveSignals Batch = new("heard-1",
    [
        new WaveHeard(WaveIds.Track(FieldNotesFile), WaveSignal.FromAlbum, 7, "sitting-1", T0.AddMinutes(-9)),
        new WaveHeard(WaveIds.Track(FieldNotesFile), WaveSignal.Completed, 7, "sitting-1", T0.AddMinutes(-9)),
        new WaveHeard(WaveIds.Track(HarborLightsId), WaveSignal.Skipped, 7, "sitting-1", T0.AddMinutes(-5)),
        new WaveHeard(WaveIds.Track("1NotScoresFile"), WaveSignal.Replayed, 7, "sitting-1", T0),
        new WaveHeard(WaveIds.Track(LowTideFile), WaveSignal.FromShuffle, 8, "sitting-2", T0),
    ]);

    [Fact]
    public void EachSignalBecomesTheRecordersEvent()
    {
        var events = WaveSignalsIntake.Events(Batch, Library());

        Assert.Equal(
            new ListeningEvent(FieldNotesFile, "Folk", "The Juniper Trio", "The Juniper Trio", ListeningSignal.PlayedFromAlbum, 7, "wave:sitting-1", T0.AddMinutes(-9)),
            events[0]);
        Assert.Equal(
            [ListeningSignal.PlayedFromAlbum, ListeningSignal.Completed, ListeningSignal.Skipped, ListeningSignal.PlayedFromShuffle],
            events.Select(listening => listening.Signal));
        Assert.Equal("wave:sitting-2", events[^1].SessionId);
    }

    [Fact]
    public void AStreamedTrackCountsAsAnOwnedOne()
    {
        var harbor = Assert.Single(WaveSignalsIntake.Events(Batch, Library()), listening => listening.TrackId == HarborLightsId);

        Assert.Equal(("Indie", "Robin Hale"), (harbor.Genre, harbor.ArtistName));
    }

    [Fact]
    public void ATrackTheLibraryDoesNotHoldIsLetGo()
    {
        Assert.Equal(4, WaveSignalsIntake.Events(Batch, Library()).Count);
    }

    [Fact]
    public void TheWristIsToldHowManyTheHistoryHolds()
    {
        var events = WaveSignalsIntake.Events(Batch, Library());

        var first = ListeningOnce.Admit([], events);
        var again = ListeningOnce.Admit(first.Admitted, events);

        Assert.Equal(new SignalsKept("heard-1", 4), WaveSignalsIntake.Kept(Batch, first));
        Assert.Empty(again.Admitted);
        Assert.Equal(new SignalsKept("heard-1", 4), WaveSignalsIntake.Kept(Batch, again));
    }

    [Fact]
    public void APlayThePhoneAlsoRecordedIsNotCountedTwice()
    {
        // The phone's recorder counted Field Notes as it played; the wrist's report of the same play adds nothing.
        var phone = new ListeningEvent(FieldNotesFile, "Folk", "The Juniper Trio", "The Juniper Trio", ListeningSignal.Completed, 7,
            "phone-sitting", T0.AddMinutes(-10));
        var events = WaveSignalsIntake.Events(Batch, Library());

        var admission = ListeningOnce.Admit([phone], events);

        Assert.DoesNotContain(admission.Admitted, listening => listening.TrackId == FieldNotesFile);
        Assert.Equal(2, admission.CountedElsewhere);
        Assert.Equal(new SignalsKept("heard-1", 2), WaveSignalsIntake.Kept(Batch, admission));
    }
}
