using Codex.Domain.Plate;
using Xunit;

namespace Codex.Tests.Plate;

/// <summary>
/// The crayon drawing of the developing tray, the line and the safelight (owner's approval, Dec 2026): hand-drawn, so
/// every stroke wanders a little, but the same wander every time and never far from where it belongs.
/// </summary>
public class DarkroomDrawingTests
{
    [Fact]
    public void TheTrayIsARimAnEchoOfItAndAnInnerWell()
    {
        var strokes = DarkroomDrawing.Tray(236, 290);

        Assert.Equal(3, strokes.Count);
        Assert.All(strokes, stroke =>
        {
            Assert.Equal(stroke.Points[0], stroke.Points[^1]);
            Assert.All(stroke.Points, point =>
            {
                Assert.InRange(point.X, -DarkroomDrawing.WanderDp, 236 + DarkroomDrawing.WanderDp);
                Assert.InRange(point.Y, -DarkroomDrawing.WanderDp, 290 + DarkroomDrawing.WanderDp);
            });
        });
        Assert.True(strokes[2].Points.Min(point => point.X) > strokes[0].Points.Min(point => point.X) + 6, "the well sits inside the rim");
        Assert.True(strokes[1].Strength < strokes[0].Strength, "the echo is the lighter pass");
    }

    [Fact]
    public void TheDrawingIsTheSameEveryTime() =>
        Assert.Equal(
            DarkroomDrawing.Tray(236, 290).SelectMany(stroke => stroke.Points),
            DarkroomDrawing.Tray(236, 290).SelectMany(stroke => stroke.Points));

    [Fact]
    public void AStrokeWandersButNotFar()
    {
        var rim = DarkroomDrawing.Tray(236, 290)[0].Points;
        var straight = rim.Where(point => point.Y < 3 && point.X > 30 && point.X < 200).ToList();

        Assert.NotEmpty(straight);
        Assert.True(straight.Select(point => point.Y).Distinct().Count() > 1, "a ruled edge is not drawn by hand");
    }

    [Fact]
    public void TheLineSagsInTheMiddle()
    {
        var cord = DarkroomDrawing.Cord(300)[0].Points;
        var middle = cord.OrderBy(point => Math.Abs(point.X - 150)).First();

        Assert.True(middle.Y > cord[0].Y + 4 && middle.Y > cord[^1].Y + 4);
        Assert.Equal(0f, cord[0].X, 0.01);
        Assert.Equal(300f, cord[^1].X, 0.01);
    }

    [Fact]
    public void TheSafelightIsALampOnACordWithItsGlassLit()
    {
        var safelight = DarkroomDrawing.Safelight();

        Assert.Equal(2, safelight.Strokes.Count);
        Assert.True(safelight.Glass.Count >= 4);
        Assert.All(safelight.Strokes.SelectMany(stroke => stroke.Points).Concat(safelight.Glass),
            point => Assert.InRange(point.X, 0, DarkroomDrawing.SafelightDp));
    }
}
