using Codex.Domain.Audio;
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
}
