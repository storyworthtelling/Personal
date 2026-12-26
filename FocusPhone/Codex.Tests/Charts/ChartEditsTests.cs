using Codex.Domain.Charts;
using Codex.Infrastructure.Music;
using Xunit;

namespace Codex.Tests.Charts;

public class ChartEditsTests
{
    private static readonly Chord Em = new(4, ChordKind.Minor), G = new(7, ChordKind.Major), Am = new(9, ChordKind.Minor), C = new(0, ChordKind.Major);

    private static string Bars(SongChart chart) => string.Join(' ', BarGrid.Of(chart).SelectMany(grid => grid.Rows).SelectMany(row => row)
        .Select(cell => cell.Blank ? "?" : string.Join('/', cell.Chords.Select(at => chart.Chords[at].Chord.Name(chart.Key)))));

    private static int In(SongChart chart, int bar) => BarGrid.Of(chart).SelectMany(grid => grid.Rows).SelectMany(row => row).Single(cell => cell.Bar == bar).Chords[0];

    [Fact]
    public void AFixedChordHoldsWhereverTheSameBarComesBack()
    {
        var chart = ChartSamples.TwoVerses();
        Assert.Equal("G D Em C C C D D G D Em C", Bars(chart));
        var set = ChartEdits.Fix(chart, 2, In(chart, 2), Am);
        Assert.Equal("G D Am C C C D D G D Am C", Bars(set));

        var put = set.Chords[In(set, 10)];
        Assert.True(put is { Yours: true, Sure: true });
        Assert.Equal(Em, put.Others[0]); // what was heard comes first among the others
        Assert.Equal("G D Em C C C D D G D Em C", Bars(chart)); // the old one is the undo
    }

    [Fact]
    public void ABarThatHeardSomethingElseThereIsLeftAlone()
    {
        var chart = ChartSamples.TwoVerses();
        chart = ChartEdits.Fix(chart, 10, In(chart, 10), Am) with { };
        var apart = chart with { Chords = [.. chart.Chords.Select(chord => chord.Beat == 8 ? chord with { Chord = Em } : chord)] };
        Assert.Equal("G D G C C C D D G D Am C", Bars(ChartEdits.Fix(apart, 2, In(apart, 2), G)));
    }

    [Fact]
    public void OnlyTheBarTappedChangesInAChordHeldThroughSeveral()
    {
        // C runs from bar 4 to bar 6; its middle bar is the chorus's first.
        var chart = ChartSamples.TwoVerses();
        var set = ChartEdits.Fix(chart, 4, In(chart, 4), Am);
        Assert.Equal("G D Em C Am C D D G D Em C", Bars(set));
        Assert.Equal(Enumerable.Range(0, 48), set.Chords.SelectMany(chord => Enumerable.Range(chord.Beat, chord.Beats)));
    }

    [Fact]
    public void AChordPutBesideItsLikeIsOneChord()
    {
        var chart = ChartSamples.TwoVerses();
        var set = ChartEdits.Fix(chart, 2, In(chart, 2), C);
        Assert.Contains(set.Chords, chord => chord.Beat == 8 && chord.Beats == 16 && chord.Chord == C);
    }

    [Fact]
    public void ChoosingWhatIsThereSaysItIsRight()
    {
        var chart = ChartSamples.TwoVerses();
        Assert.False(chart.Chords[In(chart, 2)].Sure);
        var set = ChartEdits.Fix(chart, 2, In(chart, 2), Em);
        Assert.All([2, 10], bar => Assert.True(set.Chords[In(set, bar)] is { Sure: true, Yours: false }));
    }

    [Fact]
    public void ABarScoreCouldNotHearIsFilledIn()
    {
        var chart = ChartSamples.TwoVerses();
        chart = chart with { BlankBars = [2, 5], Chords = [.. chart.Chords.Where(chord => chord.Beat != 8)] };
        Assert.Equal("G D ? C C ? D D G D Em C", Bars(chart));
        Assert.Equal("G D Am C C ? D D G D Em C", Bars(ChartEdits.Fill(chart, 2, Am)));
    }

    [Fact]
    public void ASectionTakesTheNameItIsGiven()
    {
        var chart = ChartSamples.TwoVerses();
        Assert.Equal(new ChartSection(4, 4, SectionKind.Bridge, "Bridge"), ChartEdits.Rename(chart, 1, " Bridge ").Sections[1]);
        Assert.Equal(new ChartSection(4, 4, SectionKind.Chorus, "Refrain"), ChartEdits.Rename(chart, 1, "Refrain").Sections[1]);
        Assert.Same(chart, ChartEdits.Rename(chart, 1, "  "));
    }

    [Fact]
    public void WhatTheOwnerDidIsKept()
    {
        var chart = ChartSamples.TwoVerses();
        chart = ChartEdits.MoveWords(ChartEdits.Fix(chart, 2, In(chart, 2), Am), 1, -1) with { Moved = -1, Capo = 3 };
        var read = SongChartCodec.Read(SongChartCodec.Write(chart))!;
        Assert.Equal((-1, 3), (read.Moved, read.Capo));
        Assert.Equal(chart.Chords.Select(chord => (chord.Beat, chord.Yours, chord.WordsLater)), read.Chords.Select(chord => (chord.Beat, chord.Yours, chord.WordsLater)));
        Assert.Contains(read.Chords, chord => chord.Yours);
        Assert.Contains(read.Chords, chord => chord.WordsLater == -1);
    }
}
