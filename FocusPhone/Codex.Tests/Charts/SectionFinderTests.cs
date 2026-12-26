using Codex.Domain.Charts;
using Codex.Domain.Music;
using Xunit;

namespace Codex.Tests.Charts;

public class SectionFinderTests
{
    // One beat a second and four to a bar, so bar 3 starts at 12 seconds.
    private static BeatGrid Grid(int bars) => new([.. Enumerable.Range(0, (bars * 4) + 1).Select(beat => (double)beat)], 4);

    private static List<PlacedChord> Chords(params string[] bars) =>
        [.. bars.Select((name, bar) => new PlacedChord(bar * 4, 4, new Chord("CDEFGAB".IndexOf(name[0]) switch
        {
            0 => 0, 1 => 2, 2 => 4, 3 => 5, 4 => 7, 5 => 9, _ => 11,
        }, name.EndsWith('m') ? ChordKind.Minor : ChordKind.Major), true, []))];

    private static string[] Repeat(string bars, int times) => [.. Enumerable.Repeat(bars.Split(' '), times).SelectMany(bar => bar)];

    private static Lyrics Words(params (int Bar, string Text)[] lines) =>
        new([.. lines.Select(line => new LyricLine(TimeSpan.FromSeconds((line.Bar * 4) + 0.2), line.Text))], Timed: true);

    private static string[] Named(IReadOnlyList<ChartSection> sections) => [.. sections.Select(section => $"{section.Name} {section.Bar}+{section.Bars}")];

    [Fact]
    public void WordsThatComeBackAreTheChorus()
    {
        var words = Words(
            (4, "The keeper climbs at half past four"), (6, "and counts the boats along the shore"),
            (8, "So leave it burning, leave it on"), (10, "I’ll know the way when you are gone"),
            (12, "The kettle ticks, the stairwell sighs"), (14, "the gulls go home with salted cries"),
            (16, "So leave it burning, leave it on"), (18, "I'll know the way when you are gone!"),
            (28, "And every ship that passes by"), (30, "is one more lantern in the sky"),
            (32, "So leave it burning, leave it on"), (34, "I’ll know the way when you are gone"));
        var chords = Chords([.. Repeat("C G Am F", 7), .. Repeat("Am F G G", 1), .. Repeat("C G Am F", 2)]);

        var sections = SectionFinder.Find(Grid(40), chords, words);

        Assert.Equal(
            ["Intro 0+4", "Verse 1 4+4", "Chorus 8+4", "Verse 2 12+4", "Chorus 16+4", "Instrumental 20+8", "Bridge 28+4", "Chorus 32+4", "Ending 36+4"],
            Named(sections));
    }

    [Fact]
    public void ABlankLineOrALongRestStartsANewVerse()
    {
        var words = Words((0, "One line here"), (2, "two lines here"), (4, ""), (6, "three lines here"), (8, "four lines here"));
        Assert.Equal(["Verse 1 0+4", "Instrumental 4+2", "Verse 2 6+4"], Named(SectionFinder.Find(Grid(10), Chords(Repeat("C G", 5)), words)));
    }

    [Fact]
    public void ALineSungJustBeforeTheBarBelongsToIt()
    {
        var words = new Lyrics([new LyricLine(TimeSpan.FromSeconds(7.2), "And off we go"), new LyricLine(TimeSpan.FromSeconds(15.4), "and home again")], true);
        Assert.Equal(2, SectionFinder.Find(Grid(8), Chords(Repeat("C G", 4)), words).First(section => section.Kind == SectionKind.Verse).Bar);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void WithNoTimedWordsTheSectionsAreLetters(bool untimed)
    {
        var words = untimed ? new Lyrics([new LyricLine(TimeSpan.Zero, "Words")], Timed: false) : Lyrics.None;
        var chords = Chords([.. Repeat("C G Am F", 2), .. Repeat("F G Em Am", 2), .. Repeat("C G Am F", 4)]);

        Assert.Equal(["A 0+8", "B 8+8", "A 16+16"], Named(SectionFinder.Find(Grid(32), chords, words)));
    }

    [Fact]
    public void ALongPieceThatNeverRepeatsHasAHandfulOfLettersNotDozens()
    {
        string[] names = ["C", "Dm", "Em", "F", "G", "Am", "B", "D", "E", "Gm", "A", "Bm", "Cm"];
        var chords = Chords([.. Enumerable.Range(0, 200).Select(bar => names[bar * bar * 7 % 13])]);

        Assert.InRange(SectionFinder.Find(Grid(200), chords, null).Select(section => section.Name).Distinct().Count(), 1, 8);
    }

    [Fact]
    public void EveryBarIsInExactlyOneSection()
    {
        var words = Words((3, "a b c"), (4, "d e f"), (9, "a b c"), (10, "d e f"), (17, "g h i"));
        var sections = SectionFinder.Find(Grid(23), Chords(Repeat("C", 23)), words);

        Assert.Equal(0, sections[0].Bar);
        Assert.Equal(23, sections.Sum(section => section.Bars));
        Assert.All(sections.Zip(sections.Skip(1)), pair => Assert.Equal(pair.First.Bar + pair.First.Bars, pair.Second.Bar));
    }
}
