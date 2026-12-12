using Watch.Domain.Wave;
using static Watch.Tests.Wave.NowPlayingScreenTests;
using static Watch.Tests.Wave.WaveFixtures;

namespace Watch.Tests.Wave;

/// <summary>
/// The watch's own player (W-6.1.1, W-6.1.2, A17, A62, A83): it holds the item playing and the next one when it can fetch it,
/// so the next one's start comes before the first ends, and nothing further; at the end of the queue's held items it goes on
/// to the next, hands a phone-only one to the near phone, or stops and says it needs the phone. Where to fetch the next few is
/// asked ahead of time while the phone is in reach.
/// </summary>
public class WristPlanTests
{
    private static readonly HashSet<string> None = [];

    [Fact]
    public void TheWindowIsTheItemAndTheNext()
    {
        Assert.Equal([FieldNotes, LowTide], WristPlan.Window(MusicQueue, FieldNotes, _ => true));
    }

    [Fact]
    public void ANextItemTheWatchCantFetchIsLeftOut()
    {
        Assert.Equal([FieldNotes], WristPlan.Window(MusicQueue, FieldNotes, id => id == FieldNotes));
    }

    [Fact]
    public void TheLastItemIsAloneInItsWindow()
    {
        Assert.Equal([HarborLights], WristPlan.Window(MusicQueue, HarborLights, _ => true));
    }

    [Fact]
    public void AnItemNotQueuedIsAloneInItsWindow()
    {
        // Moved from the phone, playing something its queue never held.
        Assert.Equal([Episode42], WristPlan.Window(MusicQueue, Episode42, _ => true));
    }

    [Fact]
    public void NoMoreThanTwoAreHeld()
    {
        Assert.Equal(2, WristPlan.Window(MusicQueue, FieldNotes, _ => true).Count);
    }

    // ---- at the end ----

    [Fact]
    public void AtTheEndTheNextPlaysHere()
    {
        Assert.Equal(new AfterEnd(AfterKind.PlayHere, LowTide), WristPlan.AtEnd(MusicQueue, FieldNotes, Library(), phoneNear: false));
    }

    [Fact]
    public void AStreamedNextGoesToTheNearPhone()
    {
        Assert.Equal(new AfterEnd(AfterKind.PlayOnPhone, HarborLights), WristPlan.AtEnd(MusicQueue, LowTide, Library(), phoneNear: true));
    }

    [Fact]
    public void AStreamedNextWithThePhoneAwayStops()
    {
        Assert.Equal(new AfterEnd(AfterKind.NeedsPhone, HarborLights), WristPlan.AtEnd(MusicQueue, LowTide, Library(), phoneNear: false));
    }

    // ---- a run with the phone left at home (Phase 2, release 1) ----

    private static readonly WaveQueue MixedQueue =
        QueueMerge.Edit(QueueMerge.Empty(WaveMedium.Music), [FieldNotes, HarborLights, LowTide], WaveSide.Phone, T0);

    [Fact]
    public void WithThePhoneAwayAStreamedTrackIsSteppedOver()
    {
        var after = WristPlan.AtEnd(MixedQueue, FieldNotes, Library(), phoneNear: false, held: _ => true);

        Assert.Equal(new AfterEnd(AfterKind.PlayHere, LowTide, Skipped: 1), after);
    }

    [Fact]
    public void WithThePhoneAwayATrackNotHeldIsSteppedOver()
    {
        // The watch can't ask where it lives without the phone.
        const string Third = "t3333333333333333";
        var queue = QueueMerge.Edit(QueueMerge.Empty(WaveMedium.Music), [FieldNotes, LowTide, Third], WaveSide.Phone, T0);

        var after = WristPlan.AtEnd(queue, FieldNotes, new HeldLibrary(), phoneNear: false, held: id => id != LowTide);

        Assert.Equal(new AfterEnd(AfterKind.PlayHere, Third, Skipped: 1), after);
    }

    [Fact]
    public void WithThePhoneAwayAndNothingPlayableLeftItSaysItNeedsThePhone()
    {
        var queue = QueueMerge.Edit(QueueMerge.Empty(WaveMedium.Music), [FieldNotes, HarborLights], WaveSide.Phone, T0);

        Assert.Equal(new AfterEnd(AfterKind.NeedsPhone, HarborLights), WristPlan.AtEnd(queue, FieldNotes, Library(), phoneNear: false, held: _ => true));
    }

    [Fact]
    public void WithThePhoneNearNothingIsSteppedOver()
    {
        Assert.Equal(new AfterEnd(AfterKind.PlayOnPhone, HarborLights), WristPlan.AtEnd(MixedQueue, FieldNotes, Library(), phoneNear: true, held: _ => true));
    }

    [Fact]
    public void ALongRunsWorthIsAskedAhead()
    {
        // About two and a half hours of songs, so a run with the phone at home doesn't run out of places to fetch from.
        Assert.True(WristPlan.Ahead * 4 >= 150);
    }

    [Fact]
    public void TheQueuesEndIsTheEnd()
    {
        Assert.Equal(new AfterEnd(AfterKind.End, null), WristPlan.AtEnd(MusicQueue, HarborLights, Library(), phoneNear: true));
        Assert.Equal(new AfterEnd(AfterKind.End, null), WristPlan.AtEnd(MusicQueue, Episode42, Library(), phoneNear: true));
    }

    [Fact]
    public void ANextNotGatheredPlaysHere()
    {
        // The wrist doesn't know it plays only through the phone; asking where it lives settles it (Score answers phone).
        Assert.Equal(AfterKind.PlayHere, WristPlan.AtEnd(MusicQueue, FieldNotes, new HeldLibrary(), phoneNear: false).Kind);
    }

    // ---- asked ahead ----

    [Fact]
    public void TheItemAndWhatFollowsAreAskedFor()
    {
        Assert.Equal([FieldNotes, LowTide], WristPlan.Wanted(MusicQueue, FieldNotes, None.Contains, Library()));
    }

    [Fact]
    public void WhatIsHeldIsNotAskedForAgain()
    {
        Assert.Equal([LowTide], WristPlan.Wanted(MusicQueue, FieldNotes, id => id == FieldNotes, Library()));
    }

    [Fact]
    public void AStreamedTrackIsNeverAskedFor()
    {
        // Its whereabouts never cross (A62): Score would only answer phone.
        Assert.DoesNotContain(HarborLights, WristPlan.Wanted(MusicQueue, FieldNotes, None.Contains, Library()));
    }

    [Fact]
    public void WithNothingPlayingTheQueuesHeadIsAskedFor()
    {
        Assert.Equal([Episode42, Bread], WristPlan.Wanted(PodcastQueue, null, None.Contains, Library()));
    }

    [Fact]
    public void AtMostAheadAreAskedFor()
    {
        var ids = Enumerable.Range(0, 60).Select(index => $"t{index:x16}").ToList();
        var queue = QueueMerge.Edit(QueueMerge.Empty(WaveMedium.Music), ids, WaveSide.Phone, T0);

        var wanted = WristPlan.Wanted(queue, ids[3], None.Contains, new HeldLibrary());

        Assert.Equal(ids.Skip(3).Take(WristPlan.Ahead), wanted);
        Assert.Equal(40, WristPlan.Ahead);
    }

    [Fact]
    public void AnItemNotQueuedIsAskedForAlone()
    {
        Assert.Equal([Episode42], WristPlan.Wanted(MusicQueue, Episode42, None.Contains, Library()));
    }

    [Theory]
    [InlineData(FieldNotes, WaveMedium.Music)]
    [InlineData(Episode42, WaveMedium.Podcast)]
    public void AnItemsQueueIsItsKind(string id, WaveMedium medium) => Assert.Equal(medium, WristPlan.MediumOf(id));

    [Fact]
    public void TheHoldIsOneQueuesWorth()
    {
        // HeldSources keeps 500; asking ten ahead never outgrows it.
        Assert.True(WristPlan.Ahead < Watch.Domain.Wave.Sources.HeldSources.Most);
    }
}
