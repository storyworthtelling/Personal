using Codex.Domain.Charts;
using Codex.Domain.Music;
using Xunit;

namespace Codex.Tests.Charts;

public class ScorePartsTests
{
    private static readonly SongChart Chart = ChartSamples.Sung() with
    {
        Melody = [new(32, 2, 67), new(34, 2, 71), new(36, 4, 74), new(40, 8, 79)],
        Bass = [new(0, 4, 31), new(4, 4, 31), new(8, 8, 26)],
        Notes = [new(0, 0.45, 31, 0.6), new(0, 0.45, 55, 0.5), new(0, 0.45, 59, 0.5), new(4, 4.2, 67, 0.7)],
    };

    private static int[] Places(WrittenScore score, int staff = 0, int voice = 0) =>
        [.. score.Bars.SelectMany(bar => voice < bar.Staves[staff].Count ? bar.Staves[staff][voice] : []).SelectMany(chord => chord.Heads).Select(head => head.At.Place)];

    [Fact]
    public void TheBassIsWrittenAnOctaveUp()
    {
        var bass = ScoreParts.Bass(Chart);
        Assert.Equal([Clef.Bass], bass.Staves);
        Assert.Equal(StaffPitch.Of(43, Chart.Key).Place, Places(bass)[0]);
        Assert.Equal(["G"], bass.Bars[0].Names.Select(name => name.Name));
        Assert.Equal(10, bass.Bars.Count);
    }

    [Fact]
    public void TheAltoReadsItsOwnKey()
    {
        var alto = ScoreParts.Alto(Chart);
        Assert.Equal("E", alto.Key.Name);
        Assert.Equal(StaffPitch.Of(76, alto.Key).Place, Places(alto)[0]);
        Assert.Equal("E", alto.Bars[0].Names[0].Name);
        Assert.Equal("E on the page, G in the room · 120 beats a minute", ChartPages.Line(Chart, ChartPart.AltoSax));
        Assert.Equal("F on the page, A♭ in the room · 120 beats a minute", ChartPages.Line(Chart with { Moved = 1 }, ChartPart.AltoSax));
    }

    [Fact]
    public void ATuneOffTheHornMovesWholeAndAStrayMovesAlone()
    {
        Assert.Equal([82, 84, 86], ScoreParts.OntoTheHorn([82, 84, 86]));
        Assert.Equal([80, 82, 84], ScoreParts.OntoTheHorn([92, 94, 96]));
        Assert.Equal([60, 62, 84, 64], ScoreParts.OntoTheHorn([60, 62, 96, 64]));
        Assert.All(ScoreParts.OntoTheHorn([40, 70, 110]), pitch => Assert.InRange(pitch, ScoreParts.LowestOnAlto, ScoreParts.HighestOnAlto));
    }

    [Fact]
    public void EveryPartFollowsTheMovedKey()
    {
        var up = Chart with { Moved = 1 };
        Assert.Equal("A♭", ScoreParts.Bass(up).Key.Name);
        Assert.Equal("A♭", ScoreParts.Bass(up).Bars[0].Names[0].Name);
        Assert.Equal("A♭", ScoreParts.Piano(up, Lyrics.None).Key.Name);
    }

    [Fact]
    public void APartIsOfferedOnlyWhenThereIsSomethingInIt()
    {
        Assert.Equal([ChartPart.Piano, ChartPart.Guitar, ChartPart.Singing, ChartPart.Bass, ChartPart.AltoSax], ChartPages.Parts(Chart));
        Assert.DoesNotContain(ChartPart.Bass, ChartPages.Parts(Chart with { Bass = [] }));
        Assert.DoesNotContain(ChartPart.AltoSax, ChartPages.Parts(Chart with { Melody = [] }));
        Assert.Equal("Alto sax", ChartPages.PartName(ChartPart.AltoSax));
        Assert.Equal("Bass", ChartPages.PartName(ChartPart.Bass));
    }

    [Fact]
    public void AChordHeldOverABarLineIsNamedAtTheTopOfTheNextOnlyWhenItChanges()
    {
        var held = ChartSamples.TwoVerses(); // C for three bars, then D for two
        Assert.Equal(["C"], ScoreParts.Bass(held).Bars[3].Names.Select(name => name.Name));
        Assert.Empty(ScoreParts.Bass(held).Bars[4].Names);
    }

    [Fact]
    public void ABlankBarStaysBlank()
    {
        var blank = Chart with { BlankBars = [3] };
        Assert.True(ScoreParts.Piano(blank, Lyrics.None).Bars[3].Blank);
        Assert.All(ScoreParts.Piano(blank, Lyrics.None).Bars[3].Staves, staff => Assert.All(staff, voice => Assert.All(voice, chord => Assert.True(chord.IsRest))));
    }

    [Fact]
    public void TheWordsAreSungOnTheNotes()
    {
        var piano = ScoreParts.Piano(Chart, ChartSamples.Words());
        var sung = piano.Bars.SelectMany((bar, at) => bar.Words.Select(word => (Bar: at, word.Step, word.Text, word.GoesOn))).ToList();
        Assert.Equal((2, 0, "one"), (sung[0].Bar, sung[0].Step, sung[0].Text));
        Assert.Contains(sung, word => word is { Text: "more", GoesOn: false });
        Assert.All(piano.Bars, bar => Assert.Equal(bar.Words.Count, bar.Words.Select(word => word.Step).Distinct().Count()));
    }

    [Theory]
    [InlineData("keeper", "keep er")]
    [InlineData("steady", "stead y")]
    [InlineData("turning", "turn ing")]
    [InlineData("harbour", "har bour")]
    [InlineData("music", "mu sic")]
    [InlineData("light,", "light,")]
    [InlineData("Running", "Run ning")]
    [InlineData("mother", "moth er")]
    [InlineData("surprise", "sur prise")]
    [InlineData("the", "the")]
    [InlineData("whole", "whole")]
    [InlineData("’tis", "’tis")]
    public void AWordIsCutWhereItIsSung(string word, string cut)
    {
        var parts = Syllable.Cut(word);
        Assert.Equal(cut.Split(' '), parts);
        Assert.Equal(SungLines.Syllables(word), parts.Count);
    }
}
