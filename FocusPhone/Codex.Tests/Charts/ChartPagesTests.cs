using Codex.Domain.Charts;
using Codex.Domain.Music;
using Xunit;

namespace Codex.Tests.Charts;

public class ChartPagesTests
{
    private static readonly SongChart Chart = ChartSamples.Sung();

    [Fact]
    public void BarsRunFourToALine()
    {
        var grids = BarGrid.Of(Chart);
        Assert.Equal([2, 4, 4], grids.Select(grid => grid.Rows.Sum(row => row.Count)));
        var tenBars = Chart with { Sections = [new ChartSection(0, 10, SectionKind.Part, "A")] };
        Assert.Equal([4, 4, 2], BarGrid.Of(tenBars)[0].Rows.Select(row => row.Count));
    }

    [Fact]
    public void NobodySingsAPieceInParts()
    {
        Assert.Contains(ChartPart.Singing, ChartPages.Parts(Chart));
        Assert.DoesNotContain(ChartPart.Singing, ChartPages.Parts(Chart with { Sections = [new ChartSection(0, 10, SectionKind.Part, "A")] }));
    }

    [Fact]
    public void WordsThatComeLaterNameTheSections()
    {
        var parts = Chart with { Sections = [new ChartSection(0, 8, SectionKind.Part, "A"), new ChartSection(8, 2, SectionKind.Part, "B")] };
        var named = SectionFinder.Named(parts, ChartSamples.Words())!;
        Assert.Contains(ChartPart.Singing, ChartPages.Parts(named));
        Assert.Null(SectionFinder.Named(named, ChartSamples.Words()));
        Assert.Null(SectionFinder.Named(parts, Lyrics.None));
        Assert.Null(SectionFinder.Named(ChartEdits.Rename(parts, 0, "Theme"), ChartSamples.Words()));
    }

    [Fact]
    public void TheHeaderSaysTheKeyAndTheBeat()
    {
        Assert.Equal("G · 120 beats a minute · 4/4", ChartPages.Line(Chart));
        Assert.Equal("F, moved from G · 120 beats a minute · 4/4", ChartPages.Line(Chart with { Moved = -2 }));
        Assert.Equal("G · no steady beat, so the bars are a guide", ChartPages.Line(Chart with { Grid = Chart.Grid with { Steady = false } }));
    }

    [Fact]
    public void TheGuitarNamesTheShapeAndEverythingFollowsTheKey()
    {
        var g = new Chord(7, ChordKind.Major);
        Assert.Equal("G", ChartPages.Name(Chart, ChartPart.Piano, g));
        Assert.Equal("G", ChartPages.Name(Chart, ChartPart.Guitar, g));
        var moved = Chart with { Moved = 1 };
        Assert.Equal("A♭", ChartPages.Name(moved, ChartPart.Singing, g));
        Assert.Equal("G", ChartPages.Name(moved, ChartPart.Guitar, g)); // the capo takes it up
        Assert.Equal("F", ChartPages.Name(moved with { Capo = 3 }, ChartPart.Guitar, g));
        Assert.Equal(["A♭", "E♭", "Fm", "D♭"], ChartPages.Used(moved).Select(chord => chord.Name(moved.PlayedKey)));
    }

    [Fact]
    public void TheCapoSaysWhatItIsDoing()
    {
        Assert.Equal("Easiest hands. Shapes in G", ChartPages.CapoLine(Chart));
        Assert.Equal("No capo", ChartPages.CapoHeading(0));
        var moved = Chart with { Moved = 1 };
        Assert.Equal("Easiest hands. Sounds in A♭, shapes in G", ChartPages.CapoLine(moved));
        Assert.Equal("Capo on fret 1", ChartPages.CapoHeading(ChartPages.CapoOf(moved)));
        Assert.Equal("Sounds in A♭, shapes in F. Fret 1 is easiest", ChartPages.CapoLine(moved with { Capo = 3 }));
        Assert.Equal("Sounds in G, shapes in F♯. No capo is easiest", ChartPages.CapoLine(Chart with { Capo = 1 }));
    }

    [Theory]
    [InlineData(0, "The same key as the recording")]
    [InlineData(-1, "One half step down from the recording")]
    [InlineData(3, "3 half steps up from the recording")]
    public void HowFarTheKeyMoved(int moved, string words) => Assert.Equal(words, ChartPages.MovedLine(moved));

    [Fact]
    public void APositionNamesItsNotesFromTheBottom()
    {
        var key = new MusicKey(8, false);
        Assert.Equal("G B♭ E♭", ChartPages.Notes(new Chord(3, ChordKind.Major, 7), key, [55, 58, 63]));
        Assert.Equal("D A D F♯", ChartPages.Notes(new Chord(2, ChordKind.Major), new MusicKey(7, false), [50, 57, 62, 66]));
    }

    [Fact]
    public void ASongYouOwnIsReadFromItsFile()
    {
        var own = new Track("file", "Harbour Light", "Wren Abbott", "Lighthouse Hours", "", 1, 1, "", TimeSpan.FromSeconds(245));
        Assert.Equal(("Chart this song", "Score reads your own file, with no listening"), ChartWords.Row(own, false, null));
        Assert.Equal(("Open the chart", (string?)null), ChartWords.Row(own, true, "Small Rain"));
        Assert.Equal("Score is still charting Small Rain", ChartWords.Row(own, false, "Small Rain")!.Value.Detail);
        Assert.Equal(ChartWords.TooLong, ChartWords.Row(own with { Duration = TimeSpan.FromMinutes(21) }, false, null)!.Value.Detail);

        var streamed = own with { Availability = TrackAvailability.Streaming };
        Assert.Equal(("Chart this song", "Score has to listen all the way through, 4 min 5 sec, somewhere quiet"), ChartWords.Row(streamed, false, null));
        Assert.Equal("Score has to listen all the way through, somewhere quiet", ChartWords.Row(streamed with { Duration = TimeSpan.Zero }, false, null)!.Value.Detail);
        Assert.Equal("Score is still charting Small Rain", ChartWords.Row(streamed, false, "Small Rain")!.Value.Detail);
        Assert.Equal(ChartWords.TooLong, ChartWords.Row(streamed with { Duration = TimeSpan.FromMinutes(21) }, false, null)!.Value.Detail);

        var gone = own with { Availability = TrackAvailability.Unavailable };
        // A classical piece is looked for before it is listened to, however long it is (board 14).
        var sonata = streamed with { Title = "Moonlight Sonata", ArtistName = "Beethoven", Duration = TimeSpan.FromMinutes(40) };
        Assert.Equal(("Chart this song", "Score looks for a published score first"), ChartWords.Row(sonata, false, null));
        Assert.Equal(("Open the score", (string?)null), ChartWords.Row(sonata, false, null, published: true));

        Assert.Null(ChartWords.Row(gone, false, null));
        Assert.NotNull(ChartWords.Row(gone, true, null)); // one already made still opens
    }

    [Fact]
    public void TheStrokesFollowTheSound()
    {
        var sound = new float[1000];
        Array.Fill(sound, 0.5f, 500, 500);
        var heights = Loudness.Of(sound, 10);
        Assert.Equal([0, 0, 0, 0, 0, 1, 1, 1, 1, 1], heights);
        Assert.Equal(new float[10], Loudness.Of([], 10));
    }

    [Fact]
    public void TheLogHoldsCountsOnly() => Assert.Equal(
        "CHART made in 12 s from 245 s of sound: 10 bars of 4, 10 chords, 0 unsure, 3 sections, timed words",
        ChartWords.Log(Chart, TimeSpan.FromSeconds(245), TimeSpan.FromSeconds(12), timedWords: true));
}
