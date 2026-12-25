using Codex.Domain.Plate;
using Xunit;

namespace Codex.Tests.Plate;

/// <summary>
/// A burst (the Plate card's approved boards 5 to 8): held Capture takes up to 30, the burst waits as one thing, and
/// opening it rings the frame where everyone the Rolodex knows is at their best, or the best frame for each when no one
/// frame has everyone. Whole frames only.
/// </summary>
public class BurstTests
{
    private static readonly DateTime Shot = new(2026, 12, 19, 16, 12, 0);

    private static readonly string[] Twelve = [.. Enumerable.Range(1, 12).Select(n => $"burst_1_{n:00}.jpg")];

    private static DarkroomItem TwelveFrames() => DarkroomItem.Burst("burst_1", Shot, Twelve);

    private static BurstFace Good(string contact, string name) =>
        new(contact, name, EyesOpen: 0.95, Smiling: 0.9, TurnedDegrees: 3, Sharpness: 400, new FaceBox(0.3f, 0.2f, 0.2f, 0.2f));

    private static BurstFace Blink(string contact, string name) => Good(contact, name) with { EyesOpen = 0.05 };

    private static BurstFace Fair(string contact, string name) => Good(contact, name) with { Smiling = 0.1, TurnedDegrees = 25 };

    private static BurstFrame Frame(int index, params BurstFace[] faces) => new(index, faces, Sharpness: 300);

    [Fact]
    public void HoldingTakesUpToThirtyAndATapStillTakesOne()
    {
        var run = BurstRun.Start;
        Assert.True(run.MayTakeAnother);
        for (var i = 0; i < BurstRun.Most; i++)
        {
            run = run.Taken();
        }
        Assert.Equal(30, run.Count);
        Assert.False(run.MayTakeAnother);
        Assert.Equal(30, run.Taken().Count);
    }

    [Fact]
    public void ABurstWaitsAsOneThingAndHoldsEveryFrame()
    {
        var room = Darkroom.Empty.Add(TwelveFrames()).Add(DarkroomItem.Photo("a.jpg", Shot.AddMinutes(-1)));
        Assert.Equal(2, room.Grid.Count);
        Assert.Equal(12, room.Items[0].Frames.Count);
        Assert.Equal(Twelve, room.Items[0].Files);
        Assert.Equal(["a.jpg"], room.Items[1].Files);
    }

    [Fact]
    public void KeepingTurnsTheChosenFramesIntoPicturesAndLetsTheRestGo()
    {
        var burst = TwelveFrames();
        var room = Darkroom.Empty.Add(burst);
        var kept = room.KeepFrames(burst.Id, [2, 1]);

        Assert.Equal([Twelve[1], Twelve[2]], kept.Kept.Select(item => item.Id));
        Assert.All(kept.Kept, item => Assert.Equal(DarkroomKind.Photo, item.Kind));
        Assert.Equal(10, kept.Dropped.Count);
        Assert.DoesNotContain(Twelve[1], kept.Dropped);
        Assert.DoesNotContain(kept.Room.Items, item => item.Id == burst.Id);
        Assert.Equal(2, kept.Room.Grid.Count);
        Assert.True(kept.Kept[0].CapturedAt < kept.Kept[1].CapturedAt);
    }

    [Fact]
    public void KeepingAllLetsNothingGoAndTheUndoPutsTheBurstBack()
    {
        var burst = TwelveFrames();
        var room = Darkroom.Empty.Add(burst);
        var all = room.KeepFrames(burst.Id, [.. Enumerable.Range(0, 12)]);
        Assert.Empty(all.Dropped);
        Assert.Equal(12, all.Room.Grid.Count);

        var some = room.KeepFrames(burst.Id, [4]);
        var back = some.Room.PutBackBurst(burst, some.Kept);
        Assert.Single(back.Items);
        Assert.Equal(burst.Id, back.Items[0].Id);
        Assert.Equal(12, back.Items[0].Frames.Count);
    }

    [Fact]
    public void KeepingFromABurstThatHasGoneChangesNothing()
    {
        var kept = Darkroom.Empty.KeepFrames("burst_gone", [0]);
        Assert.Empty(kept.Kept);
        Assert.Empty(kept.Dropped);
        Assert.False(kept.Room.HasAnything);
    }

    [Fact]
    public void TheBurstAndWhatPlatePickedSurviveBeingWrittenDown()
    {
        var room = Darkroom.Empty.Add(TwelveFrames()).WithBurstPick("burst_1", [2, 1], ["Ivy", "Rowan"]);
        var read = DarkroomCodec.Read(DarkroomCodec.Write(room));
        var burst = Assert.Single(read.Items);
        Assert.Equal(DarkroomKind.Burst, burst.Kind);
        Assert.Equal(Twelve, burst.Frames);
        Assert.Equal([1, 2], burst.Picked);
        Assert.Equal(["Ivy", "Rowan"], burst.PickedNames);
    }

    [Fact]
    public void TheSweepKnowsABurstsFramesAreListed()
    {
        var room = Darkroom.Empty.Add(TwelveFrames());
        var swept = DarkroomSweep.Recover(room, Twelve.Select(name => new SweptFile(name, Shot)));
        Assert.Same(room, swept);
    }

    [Fact]
    public void OneFrameWithEveryoneAtTheirBestIsRingedAndTheBlinkingAreCrossedOut()
    {
        var frames = new[]
        {
            Frame(0, Blink("c1", "Ivy"), Good("c2", "Rowan")),
            Frame(1, Fair("c1", "Ivy"), Fair("c2", "Rowan")),
            Frame(2, Good("c1", "Ivy"), Good("c2", "Rowan")),
            Frame(3, Good("c1", "Ivy"), Blink("c2", "Rowan")),
        };
        var choice = BurstPick.Choose(frames);
        Assert.True(choice.OneFrame);
        Assert.Equal([2], choice.Picked);
        Assert.Equal([0, 3], choice.CrossedOut);
        Assert.Equal(["Ivy", "Rowan"], choice.Best.Select(best => best.Name));
    }

    [Fact]
    public void WhenNoOneFrameHasEveryoneEachPersonsBestIsRinged()
    {
        var frames = new[]
        {
            Frame(0, Blink("c1", "Ivy"), Blink("c2", "Rowan")),
            Frame(1, Blink("c1", "Ivy"), Good("c2", "Rowan")),
            Frame(2, Good("c1", "Ivy"), Blink("c2", "Rowan")),
            Frame(3, Fair("c1", "Ivy"), Fair("c2", "Rowan")),
        };
        var choice = BurstPick.Choose(frames);
        Assert.False(choice.OneFrame);
        Assert.Equal([1, 2], choice.Picked);
        Assert.Equal(new BurstBest("Ivy", 2), choice.Best.Single(best => best.Name == "Ivy"));
        Assert.Equal(new BurstBest("Rowan", 1), choice.Best.Single(best => best.Name == "Rowan"));
    }

    [Fact]
    public void WithNobodyKnownTheBestFacesAndSharpestFrameIsRinged()
    {
        var stranger = Good(string.Empty, string.Empty);
        var frames = new[]
        {
            Frame(0, stranger with { EyesOpen = 0.05 }),
            Frame(1, stranger),
            new BurstFrame(2, [stranger], Sharpness: 5),
        };
        var choice = BurstPick.Choose(frames);
        Assert.True(choice.OneFrame);
        Assert.Equal([1], choice.Picked);
        Assert.Empty(choice.Best);
        Assert.Equal([0, 2], choice.CrossedOut);
    }

    [Fact]
    public void AFrameWithNoFacesStillHasASharpestFrame()
    {
        var choice = BurstPick.Choose([new BurstFrame(0, [], 10), new BurstFrame(1, [], 500), new BurstFrame(2, [], 200)]);
        Assert.Equal([1], choice.Picked);
        Assert.Equal([0], choice.CrossedOut);
    }

    [Fact]
    public void NoFramesPicksNothing() => Assert.Empty(BurstPick.Choose([]).Picked);

    [Fact]
    public void SharpnessIsHigherOnAnEdgeThanOnAFlatPatch()
    {
        const int side = 16;
        var flat = Enumerable.Repeat((byte)128, side * side).ToArray();
        var edges = Enumerable.Range(0, side * side).Select(i => (byte)((i % side + i / side) % 2 == 0 ? 0 : 255)).ToArray();
        Assert.Equal(0, Sharpness.Of(flat, side, side));
        Assert.True(Sharpness.Of(edges, side, side) > BurstPick.Blurred);
        Assert.Equal(0, Sharpness.Of([1, 2], 1, 2));
    }
}
