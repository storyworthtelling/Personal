using Codex.Domain.Charts;
using Xunit;

namespace Codex.Tests.Charts;

public class TabletPagesTests
{
    private static readonly SongChart Chart = ChartSamples.Sung();

    [Fact]
    public void AChartOffersOnlyTheLinesItHeard()
    {
        Assert.Equal([TabletPart.Piano, TabletPart.Chords, TabletPart.Fingerings], TabletPages.Parts(Chart));
        var lines = Chart with { Bass = [new LineNote(0, 4, 43)], Melody = [new LineNote(0, 4, 67)] };
        Assert.Equal(Enum.GetValues<TabletPart>(), TabletPages.Parts(lines));
    }

    [Fact]
    public void EachPartSaysItsKeyAndBeat()
    {
        var moved = Chart with { Moved = 1 };
        Assert.Equal("Wren Abbott · A♭, moved from G · 120 beats a minute", TabletPages.Line(moved, "Wren Abbott", TabletPart.Piano));
        Assert.Equal("Wren Abbott · 120 beats a minute · 4/4", TabletPages.Line(moved, "Wren Abbott", TabletPart.Chords));
        Assert.Equal("Wren Abbott · F on the page, A♭ in the room · 120 beats a minute", TabletPages.Line(moved, "Wren Abbott", TabletPart.Sax));
        Assert.Equal("Guitar with the capo on fret 1. Piano as the song sounds, in A♭.", TabletPages.Line(moved, "Wren Abbott", TabletPart.Fingerings));
        Assert.Equal("Key: G, capo 1", TabletPages.KeyAndCapo(moved));
    }

    [Fact]
    public void WithoutACapoABeatOrAnArtist()
    {
        Assert.Equal("Key: G", TabletPages.KeyAndCapo(Chart));
        Assert.Equal("Guitar with no capo. Piano as the song sounds, in G.", TabletPages.Line(Chart, "", TabletPart.Fingerings));
        Assert.Equal("No steady beat, so the bars are a guide", TabletPages.Line(Chart with { Grid = Chart.Grid with { Steady = false } }, " ", TabletPart.Chords));
    }

    [Fact]
    public void TheFootCountsAPartsPages()
    {
        Assert.Equal("Words and chords, 1 of 2", TabletPages.Foot(TabletPages.Name(TabletPart.Chords, sung: true), 1, 2));
        Assert.Equal("Fingerings", TabletPages.Foot(TabletPages.Name(TabletPart.Fingerings, sung: true), 1, 1));
        Assert.Equal("On the reMarkable: chords, alto sax", TabletPages.Sent([TabletPart.Chords, TabletPart.Sax], sung: false));
    }

    [Fact]
    public void TheLogHoldsCountsOnly() => Assert.Equal("CHART sent to the reMarkable: 3 parts, 9 pages, 180 KB", TabletPages.Log(3, 9, 184_500));
}
