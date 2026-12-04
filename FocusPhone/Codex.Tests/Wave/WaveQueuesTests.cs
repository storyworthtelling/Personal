using Codex.Domain.Audio;
using Codex.Domain.Music;
using Codex.Infrastructure.Wave;
using Watch.Domain.Wave;
using Xunit;
using static Codex.Tests.Wave.ScoreFixtures;

namespace Codex.Tests.Wave;

/// <summary>
/// Score's half of the one queue (A18, P14 C2, W-6.1.4): Score's stored queues on the wire with the progress book's resume
/// points; an order Score no longer holds as its last edit is a phone edit, one revision on; a wrist edit is merged by
/// the rule both ends keep and written back; and the answer is the queue both then hold.
/// </summary>
public class WaveQueuesTests
{
    private static readonly string FieldNotesId = Watch.Domain.Wave.WaveIds.Track(FieldNotesFile);
    private static readonly string LowTideId = Watch.Domain.Wave.WaveIds.Track(LowTideFile);
    private static readonly string HarborId = Watch.Domain.Wave.WaveIds.Track(HarborLightsId);

    private static readonly PlaybackProgress[] Progress =
    [
        new(FieldNotesFile, TimeSpan.FromSeconds(90), TimeSpan.FromSeconds(222), T0.AddMinutes(-30)),
        new("lf-42", TimeSpan.FromMinutes(14), TimeSpan.FromMinutes(52), T0.AddHours(-20)),
    ];

    private static readonly QueueEdit Held = new(4, WaveSide.Phone, T0.AddHours(-1), [FieldNotesFile, LowTideFile, HarborLightsId]);

    private static QueueNow Music(IReadOnlyList<string>? order = null, QueueEdit? held = null) =>
        WaveQueues.Current(WaveMedium.Music, order ?? [FieldNotesFile, LowTideFile, HarborLightsId], held ?? Held, Progress, Library(), T0);

    [Fact]
    public void AQueueCarriesItsItemsByDigestInOrder()
    {
        var now = Music();

        Assert.Equal(WaveMedium.Music, now.Queue.Medium);
        Assert.Equal([FieldNotesId, LowTideId, HarborId], now.Queue.Items.Select(item => item.Id));
    }

    [Fact]
    public void AResumePointIsTheProgressBooks()
    {
        var item = Music().Queue.Items[0];

        Assert.Equal(new QueueEntry(FieldNotesId, TimeSpan.FromSeconds(90), T0.AddMinutes(-30)), item);
    }

    [Fact]
    public void AnItemNeverPlayedStartsFromNothing()
    {
        Assert.Equal(new QueueEntry(LowTideId, TimeSpan.Zero, DateTimeOffset.UnixEpoch), Music().Queue.Items[1]);
    }

    [Fact]
    public void AnItemTheLibraryCannotNameIsLeftOut()
    {
        var now = Music([FieldNotesFile, "1MissingFile", PulledId, "lf-42"], held: null);

        Assert.Equal([FieldNotesId], now.Queue.Items.Select(item => item.Id));
    }

    [Fact]
    public void TheHeldEditStandsWhileTheOrderIsTheSame()
    {
        var now = Music();

        Assert.False(now.Minted);
        Assert.Equal((4L, WaveSide.Phone, T0.AddHours(-1)), (now.Queue.Revision, now.Queue.By, now.Queue.At));
        Assert.Equal((Held.Revision, Held.By, Held.At), (now.Held.Revision, now.Held.By, now.Held.At));
        Assert.Equal(Held.Order, now.Held.Order);
    }

    [Fact]
    public void AChangedOrderIsAPhoneEditOnePastTheHeld()
    {
        var now = Music([LowTideFile, FieldNotesFile]);

        Assert.True(now.Minted);
        Assert.Equal((5L, WaveSide.Phone, T0), (now.Queue.Revision, now.Queue.By, now.Queue.At));
        Assert.Equal((5L, WaveSide.Phone, T0), (now.Held.Revision, now.Held.By, now.Held.At));
        Assert.Equal([LowTideFile, FieldNotesFile], now.Held.Order);
    }

    [Fact]
    public void NothingHeldAndNothingQueuedIsTheEmptyQueue()
    {
        var now = WaveQueues.Current(WaveMedium.Podcast, [], null, Progress, Library(), T0);

        Assert.False(now.Minted);
        Assert.True(QueueMerge.Same(QueueMerge.Empty(WaveMedium.Podcast), now.Queue));
    }

    [Fact]
    public void TheFirstQueueIsRevisionOne()
    {
        var now = WaveQueues.Current(WaveMedium.Podcast, ["lf-42", "ks-bread"], null, Progress, Library(), T0);

        Assert.True(now.Minted);
        Assert.Equal(1, now.Queue.Revision);
        Assert.Equal(
            [new QueueEntry(Watch.Domain.Wave.WaveIds.Episode("lf-42"), TimeSpan.FromMinutes(14), T0.AddHours(-20)),
             new QueueEntry(Watch.Domain.Wave.WaveIds.Episode("ks-bread"), TimeSpan.Zero, DateTimeOffset.UnixEpoch)],
            now.Queue.Items);
    }

    [Fact]
    public void AWristEditMadeAfterHearingWinsAndIsWritten()
    {
        var current = Music();
        var wrist = QueueMerge.Edit(current.Queue, [HarborId, FieldNotesId], WaveSide.Watch, T0.AddMinutes(1));

        var heard = WaveQueues.Heard(wrist, current, Library(), Progress, T0.AddMinutes(2));

        Assert.Equal([HarborLightsId, FieldNotesFile], heard.Order);
        Assert.Equal([HarborId, FieldNotesId], heard.Answer.Items.Select(item => item.Id));
        Assert.Equal((5L, WaveSide.Watch), (heard.Answer.Revision, heard.Answer.By));
        Assert.Equal((5L, WaveSide.Watch, T0.AddMinutes(1)), (heard.Held.Revision, heard.Held.By, heard.Held.At));
        Assert.Equal([HarborLightsId, FieldNotesFile], heard.Held.Order);
    }

    [Fact]
    public void AnOlderWristEditKeepsThePhonesOrder()
    {
        var current = Music();
        var stale = new WaveQueue(WaveMedium.Music, [new QueueEntry(LowTideId, TimeSpan.Zero, DateTimeOffset.UnixEpoch)], 2, WaveSide.Watch, T0);

        var heard = WaveQueues.Heard(stale, current, Library(), Progress, T0);

        Assert.Null(heard.Order);
        Assert.True(QueueMerge.Same(current.Queue, heard.Answer));
    }

    [Fact]
    public void TheWristsLaterResumePointIsWrittenAndAnEarlierOneIsNot()
    {
        var current = Music();
        var wrist = current.Queue with
        {
            Items =
            [
                new QueueEntry(FieldNotesId, TimeSpan.FromSeconds(30), T0.AddHours(-2)),
                new QueueEntry(LowTideId, TimeSpan.FromSeconds(140), T0.AddMinutes(-1)),
                new QueueEntry(HarborId, TimeSpan.Zero, DateTimeOffset.UnixEpoch),
            ],
        };

        var heard = WaveQueues.Heard(wrist, current, Library(), Progress, T0);

        Assert.Equal([new ResumePoint(LowTideFile, TimeSpan.FromSeconds(140), T0.AddMinutes(-1))], heard.Resumes);
        Assert.Equal(TimeSpan.FromSeconds(90), heard.Answer.Items[0].Resume);
        Assert.Null(heard.Order);
    }

    [Fact]
    public void AnItemScoreCannotNameMakesANewPhoneEdit()
    {
        var current = Music();
        var unknown = Watch.Domain.Wave.WaveIds.Track("1SomeoneElsesFile");
        var wrist = QueueMerge.Edit(current.Queue, [unknown, LowTideId], WaveSide.Watch, T0.AddMinutes(1));

        var heard = WaveQueues.Heard(wrist, current, Library(), Progress, T0.AddMinutes(2));

        Assert.Equal([LowTideFile], heard.Order);
        Assert.Equal([LowTideId], heard.Answer.Items.Select(item => item.Id));
        Assert.Equal((6L, WaveSide.Phone, T0.AddMinutes(2)), (heard.Answer.Revision, heard.Answer.By, heard.Answer.At));
    }

    [Fact]
    public void TheAnswerIsTheQueueBothHold()
    {
        var current = Music();
        var wrist = QueueMerge.Edit(current.Queue, [LowTideId, HarborId], WaveSide.Watch, T0.AddMinutes(1));

        var heard = WaveQueues.Heard(wrist, current, Library(), Progress, T0.AddMinutes(2));

        // The wrist merges the answer into what it holds and comes to the same queue.
        Assert.True(QueueMerge.Same(heard.Answer, QueueMerge.Merge(wrist, heard.Answer)));
        // And Score, reading its store back with the edit it kept, holds it too.
        var again = WaveQueues.Current(WaveMedium.Music, heard.Order!, heard.Held, Progress, Library(), T0.AddMinutes(3));
        Assert.False(again.Minted);
        Assert.True(QueueMerge.Same(heard.Answer, again.Queue));
    }

    [Fact]
    public void AnotherMediumsQueueIsRefused()
    {
        var current = Music();

        Assert.Throws<ArgumentException>(() => WaveQueues.Heard(QueueMerge.Empty(WaveMedium.Podcast), current, Library(), Progress, T0));
    }

    // ---- the release C fix round, finding 3: a phone edit is dated when Score's queue changed ----

    [Fact]
    public void APhoneEditIsDatedWhenTheQueueChanged()
    {
        var now = WaveQueues.Current(WaveMedium.Music, [LowTideFile, FieldNotesFile], Held, Progress, Library(), T0, changedAt: T0.AddMinutes(-5));

        Assert.True(now.Minted);
        Assert.Equal((5L, WaveSide.Phone, T0.AddMinutes(-5)), (now.Queue.Revision, now.Queue.By, now.Queue.At));
        Assert.Equal(T0.AddMinutes(-5), now.Held.At);
    }

    [Fact]
    public void AWristEditAfterThePhonesChangeWins()
    {
        // The phone reordered at T0-5; the wrist, not yet having heard it, reordered at T0-1 from the same revision; Score
        // hears the wrist at T0. The later edit is the wrist's, whenever the phone's was noticed.
        var current = WaveQueues.Current(WaveMedium.Music, [LowTideFile, FieldNotesFile, HarborLightsId], Held, Progress, Library(), T0, changedAt: T0.AddMinutes(-5));
        var shown = WaveQueues.Current(WaveMedium.Music, Held.Order, Held, Progress, Library(), T0.AddMinutes(-10));
        var wrist = QueueMerge.Edit(shown.Queue, [HarborId, FieldNotesId, LowTideId], WaveSide.Watch, T0.AddMinutes(-1));

        var heard = WaveQueues.Heard(wrist, current, Library(), Progress, T0);

        Assert.Equal(WaveSide.Watch, heard.Answer.By);
        Assert.Equal([HarborLightsId, FieldNotesFile, LowTideFile], heard.Order);
    }

    [Fact]
    public void AChangeNeverDatesAfterTheAsk()
    {
        var now = WaveQueues.Current(WaveMedium.Music, [LowTideFile], Held, Progress, Library(), T0, changedAt: T0.AddMinutes(4));

        Assert.Equal(T0, now.Queue.At);
    }

    [Fact]
    public void ASaveOfTheSameOrderKeepsItsDate()
    {
        IReadOnlyList<string> order = [FieldNotesFile, LowTideFile];

        Assert.Equal(T0.AddHours(-2), WaveQueues.ChangedAt(order, [FieldNotesFile, LowTideFile], T0.AddHours(-2), T0));
        Assert.Equal(T0, WaveQueues.ChangedAt(order, [LowTideFile, FieldNotesFile], T0.AddHours(-2), T0));
        Assert.Equal(T0, WaveQueues.ChangedAt(order, order, null, T0));
    }

    // ---- the release C fix round, finding 5: a wrist edit is spliced over the window it was shown ----

    private static readonly Track[] Many = [.. Enumerable.Range(0, 2000).Select(Numbered)];

    private static WaveLibrary ManyLibrary() => new(Shelf(owned: Many));

    [Fact]
    public void AWristEditKeepsWhatItNeverSaw()
    {
        // 2,000 tracks queued, the wrist shown the first 500: it moves the third to the front. The 1,500 past the window stay,
        // in their places.
        IReadOnlyList<string> stored = [.. Many.Select(track => track.Id)];
        var current = WaveQueues.Current(WaveMedium.Music, stored, null, [], ManyLibrary(), T0.AddMinutes(-1));
        Assert.Equal(WaveLimits.QueueItems, current.Queue.Items.Count);
        var shown = current.Queue.Items.Select(item => item.Id).ToList();
        var moved = new List<string> { shown[2] };
        moved.AddRange(shown.Where((id, index) => index != 2));
        var wrist = QueueMerge.Edit(current.Queue, moved, WaveSide.Watch, T0);

        var heard = WaveQueues.Heard(wrist, current, ManyLibrary(), [], T0);

        Assert.NotNull(heard.Order);
        Assert.Equal(2000, heard.Order!.Count);
        Assert.Equal(Many[2].Id, heard.Order[0]);
        Assert.Equal([Many[0].Id, Many[1].Id, Many[3].Id], heard.Order.Skip(1).Take(3));
        Assert.Equal(stored.Skip(WaveLimits.QueueItems), heard.Order.Skip(WaveLimits.QueueItems));
        Assert.Equal(heard.Order, heard.Held.Order);
    }

    [Fact]
    public void ARemovalOnTheWristRemovesOnlyThatOne()
    {
        IReadOnlyList<string> stored = [.. Many.Select(track => track.Id)];
        var current = WaveQueues.Current(WaveMedium.Music, stored, null, [], ManyLibrary(), T0.AddMinutes(-1));
        var shown = current.Queue.Items.Select(item => item.Id).ToList();
        var wrist = QueueMerge.Edit(current.Queue, shown.Skip(1).ToList(), WaveSide.Watch, T0);

        var heard = WaveQueues.Heard(wrist, current, ManyLibrary(), [], T0);

        Assert.Equal(stored.Skip(1), heard.Order);
    }

    [Fact]
    public void WhatTheLibraryCannotNameStaysInItsPlace()
    {
        IReadOnlyList<string> stored = [FieldNotesFile, "1MissingFile", LowTideFile, HarborLightsId];
        var current = WaveQueues.Current(WaveMedium.Music, stored, null, Progress, Library(), T0.AddMinutes(-1));
        var wrist = QueueMerge.Edit(current.Queue, [HarborId, LowTideId, FieldNotesId], WaveSide.Watch, T0);

        var heard = WaveQueues.Heard(wrist, current, Library(), Progress, T0);

        Assert.Equal([HarborLightsId, "1MissingFile", LowTideFile, FieldNotesFile], heard.Order);
    }

    [Fact]
    public void ATrackAddedOnTheWristIsNotKeptTwice()
    {
        // A track past the window, put next on the wrist: it moves, it isn't copied.
        IReadOnlyList<string> stored = [.. Many.Select(track => track.Id)];
        var current = WaveQueues.Current(WaveMedium.Music, stored, null, [], ManyLibrary(), T0.AddMinutes(-1));
        var shown = current.Queue.Items.Select(item => item.Id).ToList();
        var far = Watch.Domain.Wave.WaveIds.Track(Many[1999].Id);
        var wrist = QueueMerge.Edit(current.Queue, [far, .. shown], WaveSide.Watch, T0);

        var heard = WaveQueues.Heard(wrist, current, ManyLibrary(), [], T0);

        Assert.Equal(2000, heard.Order!.Count);
        Assert.Equal(Many[1999].Id, heard.Order[0]);
        Assert.Single(heard.Order, id => id == Many[1999].Id);
    }
}

