using Codex.Domain.Plate;
using Xunit;

namespace Codex.Tests.Plate;

/// <summary>The words of the approved burst boards, as drawn.</summary>
public class BurstWordsTests
{
    private static readonly DateTime Shot = new(2026, 12, 19, 16, 12, 0);

    private static DarkroomItem Burst(int frames) =>
        DarkroomItem.Burst("burst_1", Shot, [.. Enumerable.Range(1, frames).Select(n => $"f{n}.jpg")]);

    [Fact]
    public void TheCameraCountsWhileCaptureIsHeld()
    {
        Assert.Equal("Hold Capture for a burst. Let go to stop · 12 taken", BurstWords.Holding(12));
        Assert.Equal("A burst of 12 in the Darkroom · 4:12 pm", BurstWords.Kept(12, Shot));
    }

    [Fact]
    public void TheBurstInTheTraySaysWhoPlatePicked()
    {
        var picked = Darkroom.Empty.Add(Burst(12)).WithBurstPick("burst_1", [4], ["Ivy", "Rowan"]).Items[0];
        Assert.Equal("Burst · 12", BurstWords.Slip(picked));
        Assert.Equal("A burst of 12, 4:12 pm. Plate has picked the best of Ivy and Rowan. Tap it to see.", BurstWords.Tray(picked));
        Assert.Equal("A burst of 12, 4:12 pm. Tap it to pick the best.", BurstWords.Tray(Burst(12)));
        Assert.Equal("Burst of 12, just now", BurstWords.Cell(Burst(12), Shot));
    }

    [Fact]
    public void OneFrameWithEveryoneSaysSo()
    {
        var choice = new BurstChoice([4], [0, 1, 2], [new("Ivy", 4), new("Rowan", 4)], OneFrame: true);
        Assert.Equal("Burst · 12 pictures", BurstWords.Title(12));
        Assert.Equal("4:12 pm · the best one is ringed", BurstWords.Line(Shot, choice));
        Assert.Equal("Ivy and Rowan, both at their best.", BurstWords.Why(choice));
        Assert.Equal("Eyes open, smiling, looking at you, sharp. Three are blurred or blinking and are crossed out. 8 more are on the strip.",
            BurstWords.Detail(choice, 12));
        Assert.Equal("Keep this one", BurstWords.Keep(1));
        Assert.Equal("Keep all 12", BurstWords.KeepAll(12));
    }

    [Fact]
    public void ThreePeopleAndOneOrNoneKnown()
    {
        Assert.Equal("Ivy, Rowan and Sam, all at their best.",
            BurstWords.Why(new BurstChoice([2], [], [new("Ivy", 2), new("Rowan", 2), new("Sam", 2)], true)));
        Assert.Equal("The best of Ivy.", BurstWords.Why(new BurstChoice([2], [], [new("Ivy", 2)], true)));
        Assert.Equal("The best of the 5.", BurstWords.Why(new BurstChoice([2], [], [], true), 5));
        Assert.Equal("Eyes open, smiling, looking at you, sharp. One is blurred or blinking and is crossed out. 1 more is on the strip.",
            BurstWords.Detail(new BurstChoice([2], [0], [], true), 3));
        Assert.Equal("Eyes open, smiling, looking at you, sharp.", BurstWords.Detail(new BurstChoice([0], [], [], true), 1));
    }

    [Fact]
    public void WhenNoOneFrameHasEveryoneEachIsNamedWithItsFrame()
    {
        var split = new BurstChoice([1, 2], [0, 4], [new("Ivy", 2), new("Rowan", 1)], OneFrame: false);
        Assert.Equal("4:12 pm · no one picture has both at their best", BurstWords.Line(Shot, split));
        Assert.Equal("Ivy is best in the third, Rowan in the second.", BurstWords.Why(split));
        Assert.Equal("Keep both, and the other 10 go. A tap on any frame rings it or takes its ring off.", BurstWords.Detail(split, 12));
        Assert.Equal("Keep these 2", BurstWords.Keep(2));

        var three = new BurstChoice([0, 2, 13], [], [new("Ivy", 0), new("Rowan", 2), new("Sam", 13)], false);
        Assert.Equal("4:12 pm · no one picture has everyone at their best", BurstWords.Line(Shot, three));
        Assert.Equal("Ivy is best in the first, Rowan in the third, Sam in the 14th.", BurstWords.Why(three));
        Assert.Equal("Keep all three, and the other 17 go. A tap on any frame rings it or takes its ring off.", BurstWords.Detail(three, 20));
    }

    [Fact]
    public void AFrameSaysWhereItIsAndWhetherItIsRingedOrCrossedOut()
    {
        Assert.Equal("Picture 3 of 12, ringed", BurstWords.Frame(2, 12, ringed: true, crossedOut: false));
        Assert.Equal("Picture 1 of 12, crossed out", BurstWords.Frame(0, 12, ringed: false, crossedOut: true));
        Assert.Equal("Picture 2 of 12", BurstWords.Frame(1, 12, ringed: false, crossedOut: false));
        Assert.Equal("Looking for the best of 12 pictures", BurstWords.Looking(12));
    }
}

/// <summary>The burst's log lines carry counts only.</summary>
public class BurstLogLineTests
{
    [Fact]
    public void TheLinesAreCountsOnly()
    {
        Assert.Equal("BURST 12 taken", Codex.Domain.Diagnostics.PlateLogLines.Burst(12));
        Assert.Equal("BURST PICK 12 frames, 2 known · a frame each · 2 ringed, 3 crossed out",
            Codex.Domain.Diagnostics.PlateLogLines.BurstPicked(12, 2, new BurstChoice([1, 2], [0, 3, 4], [new("Ivy", 2), new("Rowan", 1)], false)));
        Assert.Equal("BURST KEPT 2, 10 to go", Codex.Domain.Diagnostics.PlateLogLines.BurstKept(2, 10));
    }

    [Fact]
    public void TheDarkroomSpeaksOfABurstAsOne()
    {
        var shot = new DateTime(2026, 12, 19, 16, 12, 0);
        var burst = DarkroomItem.Burst("b", shot, ["1.jpg", "2.jpg"]);
        Assert.Equal("Burst of 2, just now, chosen", DarkroomWords.Cell(burst, chosen: true, shot));
        Assert.Equal("A burst of 2, 4:12 pm. Tap it to pick the best.", DarkroomWords.Tray(burst, newest: true, choosing: false));
    }
}
