using Codex.Domain.Charts;
using Xunit;

namespace Codex.Tests.Charts;

public class ListeningTests
{
    private const int Rate = 2_000;
    private const double Start = 3;

    // A quiet room for three seconds, then the song, a little louder in its second half.
    private static RoomWatch Room(double songSeconds, double song = 0.1, double room = 0.005, params (double From, double To, double Level)[] noises)
    {
        var watch = new RoomWatch(Rate);
        var random = new Random(4);
        var sound = new float[(int)((Start + songSeconds) * Rate)];
        for (var i = 0; i < sound.Length; i++)
        {
            var at = ((double)i / Rate) - Start;
            var level = at < 0 ? room : at < songSeconds / 2 ? song : song * 1.5;
            foreach (var noise in noises)
            {
                level = at >= noise.From && at < noise.To ? noise.Level : level;
            }
            sound[i] = (float)(level * ((random.NextDouble() * 2) - 1));
        }

        // As the microphone hands it over, in pieces of no particular size.
        for (var at = 0; at < sound.Length; at += 777)
        {
            watch.Take(sound.AsSpan(at, Math.Min(777, sound.Length - at)));
        }
        return watch;
    }

    [Fact]
    public void AQuietRoomIsHeardWell()
    {
        var watch = Room(60);
        Assert.Equal(RoomState.Well, watch.Now(Start));
        Assert.Empty(watch.Loud(Start, Start + 60));
        Assert.False(watch.IsFaint(Start, Start + 60));
    }

    [Fact]
    public void TheFirstSecondsAreTooSoonToSay()
    {
        Assert.Equal(RoomState.Settling, Room(3).Now(Start));
        Assert.Equal(RoomState.Settling, Room(60).Now(null));
    }

    [Fact]
    public void SomethingLoudIsPlacedInTheSong()
    {
        var stretch = Assert.Single(Room(120, noises: (48, 55, 0.9)).Loud(Start, Start + 120));
        Assert.InRange(stretch.From, 47, 48);
        Assert.InRange(stretch.To, 55, 56);
    }

    [Fact]
    public void TwoKnocksCloseTogetherAreOneStretch()
    {
        var found = Room(120, noises: [(40, 41, 0.9), (42, 43, 0.9), (80, 81, 0.9)]).Loud(Start, Start + 120);
        Assert.Equal(2, found.Count);
        Assert.InRange(found[0].To, 43, 44);
    }

    [Fact]
    public void TheSongGettingLouderIsNotTheRoom() => Assert.Empty(Room(120, noises: (90, 110, 0.3)).Loud(Start, Start + 120));

    [Fact]
    public void ItSaysSoWhileItIsStillLoud()
    {
        Assert.Equal(RoomState.Loud, Room(60, noises: (56, 59, 0.9)).Now(Start));
        Assert.Equal(RoomState.Well, Room(60, noises: (30, 33, 0.9)).Now(Start));
    }

    [Fact]
    public void ASongNearlyLostInTheRoomIsFaint()
    {
        var watch = Room(60, song: 0.008, room: 0.005);
        Assert.Equal(RoomState.Faint, watch.Now(Start));
        Assert.True(watch.IsFaint(Start, Start + 60));
    }

    [Fact]
    public void AMicrophoneGivenNothingIsNoticed()
    {
        var watch = new RoomWatch(Rate);
        watch.Take(new float[Rate]);
        Assert.False(watch.IsDead);
        watch.Take(new float[Rate * 3]);
        Assert.True(watch.IsDead);
        Assert.False(Room(5).IsDead);
    }

    [Fact]
    public void TheStrokesReachAsFarAsItHasHeard()
    {
        var strokes = Room(60, noises: (30, 34, 0.9)).Strokes(Start, 120, 40);
        Assert.Equal(20, strokes.Count);
        Assert.Contains(strokes, stroke => stroke.Loud);
        Assert.DoesNotContain(strokes.Take(8), stroke => stroke.Loud);
        Assert.Equal(1, strokes.Max(stroke => stroke.Height));
        Assert.Empty(Room(60).Strokes(Start, 0, 40));
    }

    [Fact]
    public void WhereTheSongBeganIsFoundFromWhereItIs()
    {
        var take = new OneTake();
        take.Observe(2.0, 0);
        Assert.Null(take.Start);
        for (var tick = 0; tick < 100; tick++)
        {
            take.Observe(3.1 + (tick * 0.25), 0.1 + (tick * 0.25) + (tick % 2 * 0.05));
        }
        Assert.InRange(take.Start!.Value, 2.9, 3.05);
        Assert.False(take.Broken);
    }

    [Fact]
    public void AStartThatStuttersIsPlacedWhereItSettled()
    {
        var take = new OneTake();
        for (var tick = 0; tick < 4; tick++)
        {
            take.Observe(2 + (tick * 0.25), 0.1); // it says it plays, and doesn't yet
        }
        for (var tick = 0; tick < 60; tick++)
        {
            take.Observe(5 + (tick * 0.25), 0.1 + (tick * 0.25));
        }
        Assert.InRange(take.Start!.Value, 4.85, 4.95);
        Assert.False(take.Broken);
    }

    [Fact]
    public void ASongThatStallsOrJumpsIsNotOneTake()
    {
        Assert.True(After(second => second < 20 ? second : 20).Broken); // waiting for the network
        Assert.True(After(second => second < 20 ? second : second + 30).Broken); // moved on by hand
        Assert.False(After(second => second is > 20 and < 20.3 ? second - 4 : second).Broken); // one odd answer

        static OneTake After(Func<double, double> position)
        {
            var take = new OneTake();
            for (var tick = 1; tick < 120; tick++)
            {
                take.Observe(3 + (tick * 0.25), position(tick * 0.25));
            }
            return take;
        }
    }

    [Fact]
    public void TheWordsSayWhereItWasLoud()
    {
        Assert.Equal("Something loud from 1:48 to 2:01.", ListeningWords.WhereLoud([new LoudStretch(108.4, 120.6)]));
        Assert.Equal("Something loud in 2 places, first from 0:05 to 0:07.",
            ListeningWords.WhereLoud([new LoudStretch(5, 6.5), new LoudStretch(90, 95)]));
        Assert.Equal("1:58 of 4:05", ListeningWords.At(TimeSpan.FromSeconds(118), TimeSpan.FromSeconds(245)));
    }

    [Fact]
    public void AClipIsNotTheSong()
    {
        var song = TimeSpan.FromSeconds(245);
        Assert.True(ListeningWords.IsOnlyAClip(TimeSpan.FromSeconds(30), song));
        Assert.False(ListeningWords.IsOnlyAClip(TimeSpan.FromSeconds(241), song));
        Assert.False(ListeningWords.IsOnlyAClip(TimeSpan.Zero, song)); // not said yet
        Assert.False(ListeningWords.IsOnlyAClip(TimeSpan.FromSeconds(30), TimeSpan.Zero));
    }

    [Fact]
    public void EveryReasonToStopHasItsWords() =>
        Assert.All(Enum.GetValues<WhyStopped>(), why => Assert.EndsWith(".", ListeningWords.Why(why), StringComparison.Ordinal));

    [Fact]
    public void TheLogHoldsLevelsAndNeverTheSong()
    {
        Assert.Matches(@"^LISTENED 60 s: \d+ dB over the room, loudest \d+ dB over the song, 1 loud stretch \(\d+ s\)$",
            ListeningWords.Log(Room(60, noises: (30, 34, 0.9)), Start, Start + 60));
        Assert.Equal("LISTENED stopped after 12 s: Stalled", ListeningWords.Log(WhyStopped.Stalled, 12.2));
    }
}
