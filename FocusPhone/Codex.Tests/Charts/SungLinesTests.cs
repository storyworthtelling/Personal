using Codex.Domain.Charts;
using Codex.Domain.Music;
using Xunit;

namespace Codex.Tests.Charts;

public class SungLinesTests
{
    [Theory]
    [InlineData("keeper", 2)]
    [InlineData("climbs", 1)]
    [InlineData("name", 1)]
    [InlineData("little", 2)]
    [InlineData("along", 2)]
    [InlineData("the", 1)]
    [InlineData("steady", 2)]
    [InlineData("—", 1)]
    public void Syllables(string word, int count) => Assert.Equal(count, SungLines.Syllables(word));

    [Fact]
    public void AChordStandsOverTheWordSungWhenItIsPlayed()
    {
        var sections = SungLines.Find(ChartSamples.Sung(), ChartSamples.Words());
        Assert.Equal(["Intro", "Verse 1", "Chorus"], sections.Select(section => ChartSamples.Sung().Sections[section.Section].Name));
        Assert.Empty(sections[0].Lines); // nobody sings it, so it is shown as bars

        // Two bars to a line of eight even words: the second bar's chord is on the fifth.
        Assert.Equal("[G]one two three four [D]five six more eight", Text(sections[1].Lines[0]));
        Assert.Equal("[Em]nine ten one two [C]three four five six", Text(sections[1].Lines[1]));
    }

    [Fact]
    public void ALineIsCutAtItsChords()
    {
        var line = new SungLine([new("the", null), new("keeper", null), new("climbs", 2), new("at", null), new("", 3), new("half", null)]);
        Assert.Equal([new("the keeper", null), new("climbs at", 2), new("half", 3)], line.Pieces);
    }

    [Fact]
    public void AChordMovesAWordAndNoFurtherThanItsNeighbors()
    {
        var (chart, words) = (ChartSamples.Sung(), ChartSamples.Words());
        var five = Index(chart, bar: 3);
        Assert.Equal("[G]one two three [D]four five six more eight", Text(Line(ChartEdits.MoveWords(chart, five, -1))));
        Assert.Equal("[G]one two three four five [D]six more eight", Text(Line(ChartEdits.MoveWords(chart, five, 1))));
        Assert.Equal("[G]one [D]two three four five six more eight", Text(Line(ChartEdits.MoveWords(chart, five, -9))));
        Assert.Equal("[G]one two three four five six more eight [D]", Text(Line(ChartEdits.MoveWords(chart, five, 9))));

        Assert.True(SungLines.CanMove(chart, words, five, -1));
        Assert.False(SungLines.CanMove(ChartEdits.MoveWords(chart, five, -9), words, five, -1));

        SungLine Line(SongChart moved) => SungLines.Find(moved, words)[1].Lines[0];
    }

    [Fact]
    public void AChordHeldIntoASectionIsWrittenAgainAtItsHead()
    {
        var chart = ChartSamples.Sung();
        chart = chart with { Chords = [new PlacedChord(0, 12, new Chord(7, ChordKind.Major), true, []), .. chart.Chords.Skip(3)] };
        Assert.StartsWith("[G]one", Text(SungLines.Find(chart, ChartSamples.Words())[1].Lines[0]));
    }

    [Fact]
    public void WordsWithNoTimesPlaceNothing() =>
        Assert.All(SungLines.Find(ChartSamples.Sung(), new Lyrics([new LyricLine(TimeSpan.Zero, "one two")], false)), section => Assert.Empty(section.Lines));

    private static int Index(SongChart chart, int bar) => chart.Chords.ToList().FindIndex(chord => chord.Beat == bar * 4);

    private static string Text(SungLine line)
    {
        var chart = ChartSamples.Sung();
        return string.Join(' ', line.Words.Select(word => (word.Chord is { } chord ? $"[{chart.Chords[chord].Chord.Name(chart.Key)}]" : string.Empty) + word.Text));
    }
}

/// <summary>A song of invented words: two bars of intro, a verse of four and a chorus of four, a chord to a bar in G.</summary>
internal static class ChartSamples
{
    private static readonly Chord G = new(7, ChordKind.Major), D = new(2, ChordKind.Major), Em = new(4, ChordKind.Minor), C = new(0, ChordKind.Major);

    public static SongChart Sung()
    {
        Chord[] bars = [G, D, G, D, Em, C, C, G, D, G];
        return new SongChart(
            1,
            new MusicKey(7, false),
            new BeatGrid([.. Enumerable.Range(0, (bars.Length * 4) + 1).Select(beat => beat * 0.5)], 4),
            [.. bars.Select((chord, bar) => new PlacedChord(bar * 4, 4, chord, true, []))],
            [], [],
            [
                new ChartSection(0, 2, SectionKind.Intro, "Intro"),
                new ChartSection(2, 4, SectionKind.Verse, "Verse 1"),
                new ChartSection(6, 4, SectionKind.Chorus, "Chorus"),
            ],
            [], []);
    }

    public static Lyrics Words() => new(
    [
        new LyricLine(TimeSpan.FromSeconds(4), "one two three four five six more eight"),
        new LyricLine(TimeSpan.FromSeconds(8), "nine ten one two three four five six"),
        new LyricLine(TimeSpan.FromSeconds(12), "one two three four five six"),
        new LyricLine(TimeSpan.FromSeconds(16), "one two three four five six"),
    ], true);

    /// <summary>Two verses alike and a part of its own between them.</summary>
    public static SongChart TwoVerses()
    {
        Chord[] bars = [G, D, Em, C, C, C, D, D, G, D, Em, C];
        return Sung() with
        {
            Grid = new BeatGrid([.. Enumerable.Range(0, (bars.Length * 4) + 1).Select(beat => beat * 0.5)], 4),
            Chords = [.. bars.Select((chord, bar) => (chord, bar)).Aggregate(new List<PlacedChord>(), (all, next) =>
            {
                if (all.Count > 0 && all[^1].Chord == next.chord)
                {
                    all[^1] = all[^1] with { Beats = all[^1].Beats + 4 };
                }
                else
                {
                    all.Add(new PlacedChord(next.bar * 4, 4, next.chord, next.chord != Em, [new Chord(7, ChordKind.Major), new Chord(4, ChordKind.Minor7)]));
                }
                return all;
            })],
            Sections =
            [
                new ChartSection(0, 4, SectionKind.Verse, "Verse 1"),
                new ChartSection(4, 4, SectionKind.Chorus, "Chorus"),
                new ChartSection(8, 4, SectionKind.Verse, "Verse 2"),
            ],
        };
    }
}
