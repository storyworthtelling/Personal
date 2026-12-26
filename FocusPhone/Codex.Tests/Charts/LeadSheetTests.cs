using Codex.Domain.Charts;
using Codex.Domain.Music;
using Xunit;

namespace Codex.Tests.Charts;

public class LeadSheetTests
{
    private static readonly SongChart Chart = ChartSamples.Sung();
    private static readonly Lyrics Words = ChartSamples.Words();

    [Fact]
    public void WordsCarryTheirChordsAndBarsStandWhereNobodySings()
    {
        var sheet = LeadSheet.Of(Chart, Words);
        Assert.Equal(["Intro", "Verse 1", "Chorus 1"], sheet.Select(section => section.Name));
        Assert.Equal([["G", "D"]], sheet[0].Bars);
        Assert.Empty(sheet[0].Lines);
        Assert.Empty(sheet[1].Bars);
        Assert.Equal("one two three four five six more eight", string.Join(' ', sheet[1].Lines[0].Pieces.Select(piece => piece.Text)));
        Assert.Equal(["G", "D"], sheet[1].Lines[0].Pieces.Select(piece => piece.Chord));
        Assert.Equal([false, false, true], sheet.Select(section => section.Inset));
    }

    [Fact]
    public void WithoutTimedWordsEverySectionIsBars()
    {
        var sheet = LeadSheet.Of(Chart, Lyrics.None);
        Assert.All(sheet, section => Assert.Empty(section.Lines));
        Assert.Equal([["Em", "C", "C", "G"]], LeadSheet.Of(Chart with { Sections = [new ChartSection(4, 4, SectionKind.Part, "A")] }, Lyrics.None)[0].Bars);
    }

    [Fact]
    public void ShapesFollowTheKeyAndTheCapo() =>
        Assert.Equal([["A", "E"]], LeadSheet.Of(Chart with { Moved = 4, Capo = 2 }, Words)[0].Bars);

    [Fact]
    public void ABarNobodyCouldHearSaysSo() =>
        Assert.Equal([["Not heard", "D"]], LeadSheet.Of(Chart with { BlankBars = [0] }, Words)[0].Bars);

    [Fact]
    public void AChorusThatComesBackIsNamedInItsPlace() => Assert.Equal(
        ["Chorus 1", "Verse 1", "Chorus 1 again, twice", "Bridge", "Chorus 1 again, 3 times", "Verse 2", "Chorus 1 again"],
        Names([true, false, true, true, false, true, true, true, false, true]));

    [Fact]
    public void OneThatComesBackChangedIsPrintedInFull()
    {
        var sheet = LeadSheet.Of(Choruses([true, true, true], changed: 1), Lyrics.None);
        Assert.Equal(["Chorus 1", "Chorus 2", "Chorus 1 again"], sheet.Select(section => section.Name));
        Assert.Equal([true, true, false], sheet.Select(section => section.Bars.Count > 0));
    }

    [Fact]
    public void ANameTheOwnerGaveIsKept()
    {
        var chart = Choruses([true, true]);
        var named = chart with { Sections = [.. chart.Sections.Select(section => section with { Name = "Refrain" })] };
        Assert.Equal(["Refrain", "Refrain again"], LeadSheet.Of(named, Lyrics.None).Select(section => section.Name));
    }

    [Fact]
    public void ASignThatIsNotAWordIsLeftOut()
    {
        var words = Words with { Lines = [.. Words.Lines.Select((line, at) => at == 0 ? line with { Text = "♪ one two three ♪" } : line)] };
        Assert.Equal("one two three", string.Join(' ', LeadSheet.Of(Chart, words)[1].Lines[0].Pieces.Select(piece => piece.Text)).Trim());
    }

    private static IEnumerable<string> Names(bool[] choruses) => LeadSheet.Of(Choruses(choruses), Lyrics.None).Select(section => section.Name);

    // One bar to a section: a chorus on G, anything else on C.
    private static SongChart Choruses(bool[] choruses, int? changed = null)
    {
        var verses = 0;
        return Chart with
        {
            Grid = new BeatGrid([.. Enumerable.Range(0, (choruses.Length * 4) + 1).Select(beat => beat * 0.5)], 4),
            Chords = [.. choruses.Select((chorus, bar) => new PlacedChord(bar * 4, 4, new Chord(bar == changed ? 2 : chorus ? 7 : 0, ChordKind.Major), true, []))],
            Sections = [.. choruses.Select((chorus, bar) => chorus ? new ChartSection(bar, 1, SectionKind.Chorus, "Chorus")
                : bar == 4 ? new ChartSection(bar, 1, SectionKind.Bridge, "Bridge") : new ChartSection(bar, 1, SectionKind.Verse, $"Verse {++verses}"))],
        };
    }
}
