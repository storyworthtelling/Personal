using Codex.Domain.Charts;
using Xunit;

namespace Codex.Tests.Charts;

public class ScoreEngraverTests
{
    private const double Wide = 60;
    private static readonly MusicKey AFlat = new(8, false);

    private static double Measure(string text, ScoreLettering kind) => text.Length * ScoreEngraver.Size(kind) * 0.5;

    private static WrittenBar Bar(params StruckNotes[] notes) => Lettered([], [], notes);

    private static WrittenBar Lettered((int, string)[] names, WrittenSyllable[] words, params StruckNotes[] notes) =>
        new([ScoreScribe.Marked([ScoreScribe.Voice(notes, AFlat, 4, 1)[0]], AFlat)], names, words);

    private static WrittenScore Score(params WrittenBar[] bars) => new([Clef.Treble], AFlat, 4, bars);

    private static IReadOnlyList<ScoreSystem> Engrave(WrittenScore score, double width = Wide) => ScoreEngraver.Engrave(score, width, Measure);

    private static WrittenBar Quarters => Bar(new(0, 4, [68]), new(4, 4, [70]), new(8, 4, [72]), new(12, 4, [73]));

    private static double HeadY(int pitch) => (38 - StaffPitch.Of(pitch, AFlat).Place) / 2.0;

    [Fact]
    public void EveryBarIsSetOnceInOrderAndNoLineIsTooWide()
    {
        var systems = Engrave(Score([.. Enumerable.Repeat(Quarters, 23)]));
        Assert.Equal(Enumerable.Range(0, 23), systems.SelectMany(system => system.Bars).Select(bar => bar.Bar));
        Assert.All(systems, system => Assert.True(system.Width * system.Scale <= Wide + 0.01));
        Assert.All(systems.SkipLast(1), system => Assert.InRange(system.Width, Wide - 0.2, Wide + 0.01));
        Assert.True(systems.Count > 1);
    }

    [Fact]
    public void AShortLastLineIsNotPulledOut() =>
        Assert.True(Engrave(Score(Quarters))[0].Width < Wide - 5);

    [Fact]
    public void ABarTooFullForTheWidthIsDrawnSmaller()
    {
        var full = Bar([.. Enumerable.Range(0, 16).Select(step => new StruckNotes(step, 1, [68, 69, 71]))]);
        var system = Assert.Single(Engrave(Score(full), 20));
        Assert.True(system.Scale < 1);
        Assert.InRange(system.Width * system.Scale, 19.9, 20.01);
    }

    [Fact]
    public void TheClefTheKeyAndTheTimeComeFirst()
    {
        var systems = Engrave(Score([.. Enumerable.Repeat(Quarters, 12)]));
        Assert.All(systems, system => Assert.Equal(MusicSign.TrebleClef, system.Signs[0].Sign));
        Assert.All(systems, system => Assert.Equal(4, system.Signs.Count(sign => sign.Sign == MusicSign.Flat)));
        Assert.Equal(2, systems[0].Signs.Count(sign => sign.Sign == MusicSign.Digit4));
        Assert.DoesNotContain(systems[1].Signs, sign => sign.Sign == MusicSign.Digit4);
        Assert.Equal($"{systems[1].From + 1}", systems[1].Words.Single(word => word.Kind == ScoreLettering.BarNumber).Text);
        Assert.Empty(systems[0].Words);
    }

    [Fact]
    public void HeadsSitOnTheirLinesAndLongOnesAreOpen()
    {
        var system = Engrave(Score(Bar(new(0, 4, [77]), new(4, 4, [64]), new(8, 8, [70]))))[0];
        var staff = system.Lines.Where(line => line.Y1 == line.Y2 && line.X1 == 0).Min(line => line.Y1);
        var black = system.Signs.Where(sign => sign.Sign == MusicSign.BlackHead).ToList();
        Assert.Equal(staff + HeadY(77), black[0].Y, 3); // F on the top line
        Assert.Equal(staff + HeadY(64), black[1].Y, 3);
        Assert.Single(system.Signs, sign => sign.Sign == MusicSign.HalfHead);
    }

    [Fact]
    public void ANoteOffTheStaffHasLedgerLines()
    {
        // The A above the staff has one line, the C two; middle C has one below.
        int Ledgers(int pitch) => Engrave(Score(Bar(new StruckNotes(0, 16, [pitch]))))[0].Lines.Count(line => line.Y1 == line.Y2 && line.X1 > 0);
        Assert.Equal(0, Ledgers(79));
        Assert.Equal(1, Ledgers(80));
        Assert.Equal(2, Ledgers(84));
        Assert.Equal(1, Ledgers(60));
    }

    [Fact]
    public void EighthsInABeatShareABeamAndOneAloneHasAFlag()
    {
        var system = Engrave(Score(Bar(new(0, 2, [68]), new(2, 2, [70]), new(6, 2, [72]), new(8, 1, [68]), new(9, 1, [68]), new(10, 1, [68]), new(11, 1, [68]))))[0];
        Assert.Equal(3, system.Beams.Count); // one for the eighths, two for the sixteenths
        Assert.Single(system.Signs, sign => sign.Sign is MusicSign.FlagUp8 or MusicSign.FlagDown8);
    }

    [Fact]
    public void ADottedEighthAndASixteenthHaveAStubBetweenThem()
    {
        var beams = Engrave(Score(Bar(new(0, 3, [68]), new(3, 1, [70]))))[0].Beams;
        Assert.Equal(2, beams.Count);
        Assert.True(beams[1].X2 - beams[1].X1 < beams[0].X2 - beams[0].X1);
        Assert.Equal(beams[0].X2, beams[1].X2, 3);
    }

    [Fact]
    public void ATieReachesFromHeadToHeadAndOffTheEndOfALine()
    {
        var bars = ScoreScribe.Voice([new(12, 8, [68])], AFlat, 4, 2).Select(voice => new WrittenBar([[voice]], [], [])).ToArray();
        var one = Assert.Single(Assert.Single(Engrave(Score(bars))).Ties);
        Assert.True(one.X2 > one.X1);
        var split = Engrave(Score(bars), 18);
        Assert.Equal(2, split.Count);
        Assert.Single(split[0].Ties);
        Assert.InRange(split[0].Ties[0].X2, split[0].Width - 0.5, split[0].Width);
        Assert.Single(split[1].Ties);
    }

    [Fact]
    public void WordsAndNamesNeverTouch()
    {
        var crowded = Lettered([(0, "E♭maj7"), (4, "Fm7/E♭"), (8, "D♭maj7")],
            [new(0, "strengthened", false), new(2, "throughout", true), new(4, "everything", false), new(6, "a", false)],
            new(0, 2, [68]), new(2, 2, [70]), new(4, 2, [72]), new(6, 2, [68]), new(8, 8, [70]));
        foreach (var system in Engrave(Score(crowded, crowded, crowded)))
        {
            foreach (var row in system.Words.Where(word => word.Text != "-").GroupBy(word => (word.Kind, word.Y)))
            {
                var inOrder = row.OrderBy(word => word.X).ToList();
                Assert.All(inOrder.Zip(inOrder.Skip(1)), pair => Assert.True(pair.First.X + Measure(pair.First.Text, pair.First.Kind) < pair.Second.X));
                Assert.True(inOrder[^1].X + Measure(inOrder[^1].Text, inOrder[^1].Kind) <= system.Width + 0.01);
            }
        }
    }

    [Fact]
    public void NoWordRunsIntoABarLine()
    {
        var bar = Lettered([], [new(0, "strength", false), new(12, "through", false)], new(0, 12, [68]), new(12, 4, [70]));
        foreach (var system in Engrave(Score([.. Enumerable.Repeat(bar, 9)])))
        {
            var words = system.Words.Where(word => word.Kind == ScoreLettering.Word).ToList();
            Assert.All(system.Bars.SkipLast(1), drawn => Assert.DoesNotContain(words, word => word.X < drawn.Right && word.X + Measure(word.Text, word.Kind) > drawn.Right));
        }
    }

    [Fact]
    public void NotesAStepApartSitEitherSideOfTheStem()
    {
        var heads = Engrave(Score(Bar(new StruckNotes(0, 4, [68, 70]))))[0].Signs.Where(sign => sign.Sign == MusicSign.BlackHead).ToList();
        Assert.True(Math.Abs(heads[0].X - heads[1].X) > 0.9);
    }

    [Fact]
    public void ABlankBarSaysSo()
    {
        var system = Engrave(Score(Quarters, new WrittenBar([[ScoreScribe.Voice([], AFlat, 4, 1)[0]]], [], [], Blank: true)))[0];
        Assert.Equal(ChartPages.BarNotHeard, system.Words.Single(word => word.Kind == ScoreLettering.NotHeard).Text);
        Assert.DoesNotContain(system.Signs, sign => sign.Sign == MusicSign.WholeRest);
    }

    [Fact]
    public void EverythingIsInsideTheLineItIsOn()
    {
        var high = Lettered([(0, "A♭")], [new(0, "la", false)], new(0, 2, [96]), new(2, 2, [55]), new(4, 1, [94]), new(5, 3, [57]), new(8, 8, [55, 60, 65]));
        var system = Engrave(Score(high, high, high))[0];
        Assert.All(system.Signs, sign => Assert.InRange(sign.Y + MusicGlyphs.Of(sign.Sign).Top, 0, system.Height));
        Assert.All(system.Signs, sign => Assert.InRange(sign.Y + MusicGlyphs.Of(sign.Sign).Bottom, 0, system.Height));
        Assert.All(system.Lines, line => Assert.InRange(Math.Min(line.Y1, line.Y2), 0, system.Height));
        Assert.All(system.Words, word => Assert.InRange(word.Y - (ScoreEngraver.Size(word.Kind) * 0.7), 0, system.Height));
        Assert.All(system.Lines, line => Assert.InRange(line.X2, 0, system.Width + 0.01));
    }

    [Fact]
    public void ThePianoScoreHasBothHandsUnderOneAnother()
    {
        var left = ScoreScribe.Voice([new(0, 16, [44])], AFlat, 4, 1);
        var score = new WrittenScore([Clef.Treble, Clef.Bass], AFlat, 4, [new WrittenBar([Quarters.Staves[0], [left[0]]], [], [])]);
        var system = Engrave(score)[0];
        var clefs = system.Signs.Where(sign => sign.Sign is MusicSign.TrebleClef or MusicSign.BassClef).ToList();
        Assert.Equal(2, clefs.Count);
        Assert.True(clefs[1].Y > clefs[0].Y + 5);
        Assert.Equal(10, system.Lines.Count(line => line.X1 == 0 && line.Y1 == line.Y2)); // two staves
    }
}
