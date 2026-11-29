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
        var ids = Enumerable.Range(0, 30).Select(index => $"t{index:x16}").ToList();
        var queue = QueueMerge.Edit(QueueMerge.Empty(WaveMedium.Music), ids, WaveSide.Phone, T0);

        var wanted = WristPlan.Wanted(queue, ids[3], None.Contains, new HeldLibrary());

        Assert.Equal(ids.Skip(3).Take(WristPlan.Ahead), wanted);
        Assert.Equal(10, WristPlan.Ahead);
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
