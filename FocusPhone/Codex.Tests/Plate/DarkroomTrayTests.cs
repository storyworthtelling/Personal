using Codex.Domain.Plate;
using Xunit;

namespace Codex.Tests.Plate;

/// <summary>
/// The Darkroom as a developing tray (owner's approval, Dec 2026): one print in the tray, big enough to see before it
/// is opened, and everything else hanging on the line, oldest at the left, the tray's own peg left empty.
/// </summary>
public class DarkroomTrayTests
{
    private static readonly DateTime Noon = new(2026, 12, 19, 12, 0, 0);

    private static Darkroom Room(params DarkroomItem[] items) =>
        items.Aggregate(Darkroom.Empty, (room, item) => room.Add(item));

    private static readonly Darkroom Three = Room(
        DarkroomItem.Photo("old", Noon.AddHours(-2)),
        DarkroomItem.Video("mid", Noon.AddHours(-1), TimeSpan.FromSeconds(42)),
        DarkroomItem.Photo("new", Noon));

    [Fact]
    public void TheNewestLiesInTheTrayUntilAnotherIsLaidThere()
    {
        Assert.Equal("new", DarkroomTray.Lay(Three, focus: null).InTray!.Id);
        Assert.Equal("old", DarkroomTray.Lay(Three, focus: "old").InTray!.Id);
    }

    [Fact]
    public void AFocusThatHasGoneFallsBackToTheNewest() =>
        Assert.Equal("new", DarkroomTray.Lay(Three, focus: "sent").InTray!.Id);

    [Fact]
    public void TheLineHangsEveryPrintOldestFirstWithTheTraysPegEmpty()
    {
        var lay = DarkroomTray.Lay(Three, focus: "mid");

        Assert.Equal(["old", "mid", "new"], lay.Line.Select(item => item.Id));
        Assert.Equal(1, lay.EmptyPeg);
    }

    [Fact]
    public void AScanNeverHangsOrLiesInTheTray()
    {
        var room = Three.Add(DarkroomItem.Scan("scan", Noon.AddMinutes(5), "Recipe", 2, ScanDestination.Drive));

        var lay = DarkroomTray.Lay(room, focus: "scan");

        Assert.Equal("new", lay.InTray!.Id);
        Assert.DoesNotContain(lay.Line, item => item.Id == "scan");
    }

    [Fact]
    public void AnEmptyRoomHasNothingInTheTray()
    {
        var lay = DarkroomTray.Lay(Darkroom.Empty, focus: null);

        Assert.Null(lay.InTray);
        Assert.Empty(lay.Line);
        Assert.Equal(-1, lay.EmptyPeg);
    }

    [Fact]
    public void ANewPictureComesUpOnceAndOnlyAsTheNewest()
    {
        var lay = DarkroomTray.Lay(Three, focus: null);

        Assert.True(DarkroomTray.ComesUp(lay, lastCameUp: "old"));
        Assert.False(DarkroomTray.ComesUp(lay, lastCameUp: "new"));
        Assert.False(DarkroomTray.ComesUp(DarkroomTray.Lay(Three, focus: "old"), lastCameUp: "mid"));
    }

    [Fact]
    public void EachPrintHangsAtItsOwnTurnAndDropTheSameEveryTime()
    {
        var places = Enumerable.Range(0, 12).Select(DarkroomTray.Hang).ToList();

        Assert.Equal(places, Enumerable.Range(0, 12).Select(DarkroomTray.Hang));
        Assert.All(places, place => Assert.InRange(Math.Abs(place.TiltDegrees), 1f, 3f));
        Assert.All(places, place => Assert.InRange(place.DropDp, 8f, 16f));
        Assert.True(places.Take(6).Select(place => place.TiltDegrees).Distinct().Count() == 6, "neighbours hang alike");
        Assert.Contains(places, place => place.TiltDegrees < 0);
        Assert.Contains(places, place => place.TiltDegrees > 0);
    }
}
