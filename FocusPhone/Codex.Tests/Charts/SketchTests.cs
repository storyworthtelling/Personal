using Codex.Domain.Charts;
using Codex.Domain.Music;
using Codex.Infrastructure.Music;
using Xunit;

namespace Codex.Tests.Charts;

public class PieceFinderTests
{
    private static readonly Lyrics NobodySings = Lyrics.None with { Instrumental = true };

    private static Track Song(string title, string artist = "Wren Abbott", string album = "", string genre = "") =>
        new("a", title, artist, album, artist, 1, 1, genre, TimeSpan.FromMinutes(3));

    private static PieceKind? Of(Track track, Lyrics words, SongChart? chart = null) => PieceFinder.Of(track, chart ?? Sketches.Chart(), words);

    [Fact]
    public void ASongWithWordsIsASong()
    {
        Assert.Equal(PieceKind.Song, Of(Song("Symphony No. 4"), ChartSamples.Words()));
        Assert.Equal(PieceKind.Song, Of(Song("Harbour Light", genre: "Soundtrack"), new Lyrics([new LyricLine(default, "one two")], false)));
    }

    [Fact]
    public void NothingKnownStaysUnknown() => Assert.Null(Of(Song("Waltz for the Harbour"), Lyrics.None));

    [Theory]
    [InlineData("Symphony No. 4 in D minor", "", "")]
    [InlineData("Piano Concerto No. 2", "", "")]
    [InlineData("The Long Crossing", "Original Motion Picture Soundtrack", "")]
    [InlineData("String Quartet, Op. 12", "", "Classical")]
    [InlineData("Allegro", "Piano Trios", "Classical")]
    public void ManyPlayersAreAnEnsemble(string title, string album, string genre) =>
        Assert.Equal(PieceKind.Ensemble, Of(Song(title, album: album, genre: genre), NobodySings));

    [Theory]
    [InlineData("Piano Sonata No. 3 in C", "", "")]
    [InlineData("Nocturne No. 2", "", "Classical")]
    [InlineData("Adagio", "Works for Piano", "Classical")]
    [InlineData("Sonata in A, K. 331", "", "")]
    [InlineData("Étude, Op. 10", "", "Classique")]
    public void APianoAloneIsAPiano(string title, string album, string genre) =>
        Assert.Equal(PieceKind.Piano, Of(Song(title, album: album, genre: genre), Lyrics.None));

    /// <summary>The title speaks for the piece before the record it is on.</summary>
    [Fact]
    public void TheTitleComesFirst() => Assert.Equal(PieceKind.Piano, Of(Song("Piano Sonata No. 1", album: "Symphonies and Sonatas"), NobodySings));

    [Fact]
    public void WithNothingInItsNameTheHandsDecide()
    {
        Assert.Equal(PieceKind.Piano, Of(Song("Lantern"), NobodySings));
        Assert.Equal(PieceKind.Ensemble, Of(Song("Lantern"), NobodySings, Sketches.Chart() with
        {
            Notes = [.. Enumerable.Range(0, 8).SelectMany(beat => new[] { 30, 43, 50, 58, 66, 74, 82, 91 }.Select(pitch => new HeardNote(beat * 0.5, (beat * 0.5) + 0.4, pitch, 0.6)))],
        }));
    }

    [Fact]
    public void TheKindIsKeptAndAnOlderChartHasNone()
    {
        Assert.Equal(PieceKind.Ensemble, SongChartCodec.Read(SongChartCodec.Write(Sketches.Chart()))!.Piece);
        var older = Sketches.Chart() with { Piece = null };
        Assert.DoesNotContain("piece", SongChartCodec.Write(older), StringComparison.Ordinal);
        Assert.Null(SongChartCodec.Read(SongChartCodec.Write(older))!.Piece);
    }
}

public class SketchTests
{
    [Fact]
    public void AStretchWithATuneIsWrittenAndOneWithoutIsBars()
    {
        var sections = Sketch.Of(Sketches.Chart());
        Assert.Equal([0, 1], sections.Select(section => section.Section));
        Assert.Equal(4, sections[0].Music!.Bars.Count);
        Assert.Null(sections[1].Music);
    }

    [Fact]
    public void TheTuneIsOnTopWithTheBassAndTheChordUnderIt()
    {
        var music = Sketch.Of(Sketches.Chart())[0].Music!;
        Assert.Equal([Clef.Treble, Clef.Bass], music.Staves);
        Assert.Equal(["Dm"], music.Bars[0].Names.Select(name => name.Name));
        Assert.Equal(StaffPitch.Of(69, music.Key), music.Bars[0].Staves[0][0][0].Heads[0].At);

        var left = music.Bars[0].Staves[1][0];
        Assert.Equal([(0, 8), (8, 8)], left.Select(chord => (chord.Step, chord.Steps)));
        Assert.Equal([StaffPitch.Of(38, music.Key)], left[0].Heads.Select(head => head.At));
        Assert.Equal(new[] { 53, 57 }.Select(pitch => StaffPitch.Of(pitch, music.Key)), left[1].Heads.Select(head => head.At).OrderBy(at => at.Place));
    }

    [Fact]
    public void ItFollowsTheMovedKeyAndLeavesABlankBarBlank()
    {
        var music = Sketch.Of(Sketches.Chart() with { Moved = 2, BlankBars = [1] })[0].Music!;
        Assert.Equal("E minor", music.Key.Name);
        Assert.Equal("Em", music.Bars[0].Names[0].Name);
        Assert.True(music.Bars[1].Blank);
    }

    /// <summary>A later section keeps its own place in the piece, for the numbers over it and the band behind it.</summary>
    [Fact]
    public void ALaterSectionCountsFromWhereItIs()
    {
        var chart = Sketches.Chart();
        chart = chart with { Melody = [.. chart.Melody, .. chart.Melody.Select(note => note with { Step = note.Step + 64 })] };
        var music = Sketch.Of(chart)[1].Music!;
        Assert.Equal(4, music.FirstBar);
        var systems = ScoreEngraver.Engrave(music, 60, (text, _) => text.Length);
        Assert.Equal(4, systems[0].From);
        Assert.Equal(8, systems[^1].Until);
        Assert.NotNull(systems[0].BandOf(4));
        Assert.Null(systems[0].BandOf(0));
        Assert.Contains(systems[0].Words, word => word is { Kind: ScoreLettering.BarNumber, Text: "5" });
        Assert.StartsWith("Bars 5 to 8. ", ChartPages.Spoken(music, 4, 8), StringComparison.Ordinal);
    }

    [Fact]
    public void OnlyThePiecesOfManyPlayersAreSketched()
    {
        var chart = Sketches.Chart();
        Assert.True(Sketch.Is(chart));
        Assert.False(Sketch.Is(chart with { Piece = PieceKind.Piano }));
        Assert.False(Sketch.Is(chart with { Piece = null }));
        Assert.Equal("Piano sketch", TabletPages.Name(TabletPart.Piano, sung: false, sketch: true));
        Assert.Equal("Piano score", TabletPages.Name(TabletPart.Piano, sung: false));
    }
}

internal static class Sketches
{
    /// <summary>Eight bars in D minor for many players: a tune over the first four, and only chords after.</summary>
    public static SongChart Chart()
    {
        Chord dm = new(2, ChordKind.Minor), bFlat = new(10, ChordKind.Major), gm = new(7, ChordKind.Minor), c = new(0, ChordKind.Major);
        Chord[] bars = [dm, bFlat, gm, c, gm, dm, bFlat, c];
        return ChartSamples.Sung() with
        {
            Key = new MusicKey(2, true),
            Grid = new BeatGrid([.. Enumerable.Range(0, (bars.Length * 4) + 1).Select(beat => beat * 0.5)], 4),
            Chords = [.. bars.Select((chord, bar) => new PlacedChord(bar * 4, 4, chord, true, []))],
            Melody = [new(0, 12, 69), new(12, 4, 74), new(16, 16, 74), new(32, 8, 70), new(40, 8, 69), new(48, 16, 67)],
            Bass = [new(0, 8, 38), new(16, 8, 34), new(32, 8, 43), new(48, 8, 36)],
            Sections = [new ChartSection(0, 4, SectionKind.Part, "A"), new ChartSection(4, 4, SectionKind.Part, "B")],
            Notes = [new HeardNote(0, 1, 38, 0.6), new HeardNote(0, 1, 50, 0.6), new HeardNote(0, 1, 69, 0.7)],
            Piece = PieceKind.Ensemble,
        };
    }
}
