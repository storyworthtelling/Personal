using Codex.Domain.Charts;
using Codex.Domain.Music;
using Xunit;

namespace Codex.Tests.Charts;

/// <summary>A recording's own title, read as a published work's, and matched with what Mutopia holds (board 14).</summary>
public class PublishedScoreTests
{
    private const string Piano = "Piano";

    private static readonly IReadOnlyList<PublishedScore> Shelf =
    [
        Score("Sonata No. 14 “Moonlight” (1st Movement: Adagio sostenuto)", "L. V. Beethoven", "", "2 Guitars", arranged: true),
        Score("Sonata No. 14 “Moonlight”", "L. V. Beethoven", "Op. 27, No. 2"),
        Score("Claro de Luna (Beethoven's Moonlight Sonata)", "F. Tarrega", "", "Guitar"),
        Score("Sonata No. 1 (1st Movement: Allegro)", "L. V. Beethoven", "Op. 2, No. 1"),
        Score("Sonata No. 1 (2nd Movement: Adagio)", "L. V. Beethoven", "Op. 2, No. 1"),
        Score("Sonata No. 8 “Pathétique” (1st Movement: Grave, Allegro molto e con brio)", "L. V. Beethoven", "Op. 13"),
        Score("Sonata No. 8 “Pathétique” (2nd Movement: Adagio cantabile)", "L. V. Beethoven", "Op. 13"),
        Score("Violin Sonata No. 9 in A Minor, 1st Movement: Adagio sostenuto - Presto - Adagio", "L. V. Beethoven", "Op. 47", "Violin and Piano"),
        Score("Für Elise", "L. V. Beethoven", "WoO 59", "2 Guitars", arranged: true),
        Score("Für Elise", "L. V. Beethoven", "WoO 59"),
        Score("Symphony No. 5 - Opus 67 (1st Movement)", "L. V. Beethoven", "Op. 67", "Orchestra"),
        Score("Symphony No. 5 - Opus 67 (2nd Movement)", "L. V. Beethoven", "Op. 67", "Orchestra"),
        Score("Symphony no. 5, Piano reduction", "L. V. Beethoven", "Op. 67"),
        Score("Symphony No. 5 - Movement 1", "L. V. Beethoven", "Op. 67", "2 Guitars", arranged: true),
        Score("Nocturne", "F. F. Chopin", "Op. 9, No. 2"),
        Score("Nocturne No. 3", "F. F. Chopin", "Opus 9, No. 3"),
        Score("Nocturne No. 1 in B-flat minor", "F. F. Chopin", "Op. 9, No. 1"),
        Score("Prélude 3", "F. F. Chopin", "Op 28, No 3"),
        Score("Prelude: Op. 28, No. 4 ('Suffocation')", "F. F. Chopin", "Op. 28"),
        Score("Etüde a-moll", "F. F. Chopin", "Op. 10, No. 2"),
        Score("Das Wohltemperierte Clavier I, Fuga I", "J. S. Bach", "BWV 846", "Harpsichord, Piano"),
        Score("Das Wohltemperierte Klavier I, Praeludium I", "J. S. Bach", "BWV 846", "2 Guitars"),
        Score("Das Wohltemperierte Clavier I, Praeludium I", "J. S. Bach", "BWV 846", "Harpsichord, Piano"),
        Score("Goldberg Variations - Aria", "J. S. Bach", "BWV 988", "Harpsichord,Clavichord"),
        Score("Goldberg Variations - 1", "J. S. Bach", "BWV 988", "Harpsichord,Clavichord"),
        Score("Goldberg Variations - 3", "J. S. Bach", "BWV 988", "Harpsichord,Clavichord"),
        Score("Sonate Opus KV 331 - Tema", "W. A. Mozart", "KV 331"),
        Score("Sonate Opus KV 331 - Rondo Alla Turca", "W. A. Mozart", "KV 331"),
        Score("Sonata Facile - First movement", "W. A. Mozart", "K 545"),
        Score("Sonata Facile - Second movement", "W. A. Mozart", "K 545"),
        Score("Suite Bergamasque: Clair de Lune", "C. Debussy", "L75"),
        Score("Nº. 21. Au Clair De la Lune.", "F. Horetzky", "", "Classical Guitar"),
        Score("Première Arabesque", "C. Debussy", "L66 No.1"),
        Score("Deuxième Arabesque", "C. Debussy", "L66 No.2"),
        Score("Gnossienne No. 1", "E. Satie", ""),
        Score("Gnossienne No. 2", "E. Satie", ""),
        Score("Prelude in C# minor", "S. Rachmaninoff", "Op. 3, No. 2"),
        Score("Prelude Op. 23, No. 5", "S. Rachmaninoff", "Op. 23"),
        Score("Dies Irae", "W. A. Mozart", "KV 626", "Voice (SATB), Orchestra"),
        Score("Sonatina", "M. Clementi", "O 36"),
        Score("Menuet in G", "J. S. Bach", "BWV Anh. 114", "Guitar"),
        Score("Menuet", "J. S. Bach", "BWV Anh. 114", "Harpsichord, Piano, Clavichord"),
    ];

    [Theory]
    [InlineData("Moonlight Sonata", "Beethoven", "Sonata No. 14 “Moonlight”")]
    [InlineData("Piano Sonata No. 14 in C-Sharp Minor, Op. 27 No. 2 “Moonlight”: I. Adagio sostenuto", "Wren Abbott", "Sonata No. 14 “Moonlight”")]
    [InlineData("Beethoven: Piano Sonata No.14", "Wren Abbott", "Sonata No. 14 “Moonlight”")]
    [InlineData("Piano Sonata No. 8 in C minor, Op. 13: II. Adagio cantabile", "Ludwig van Beethoven", "Sonata No. 8 “Pathétique” (2nd Movement: Adagio cantabile)")]
    [InlineData("Bagatelle No. 25 in A Minor, WoO 59 “Für Elise”", "Beethoven", "Für Elise")]
    [InlineData("Fur Elise", "Beethoven", "Für Elise")]
    [InlineData("Symphony No. 5 in C Minor, Op. 67: I. Allegro con brio", "Beethoven", "Symphony No. 5 - Opus 67 (1st Movement)")]
    [InlineData("Violin Sonata No. 9 in A major, Op. 47 “Kreutzer”: 1st movement", "Beethoven", null)] // another key
    [InlineData("Violin Sonata No. 9, Op. 47 “Kreutzer”: 1st movement", "Beethoven", "Violin Sonata No. 9 in A Minor, 1st Movement: Adagio sostenuto - Presto - Adagio")]
    [InlineData("Nocturne No. 2 in E-Flat Major, Op. 9 No. 2", "Frédéric Chopin", "Nocturne")]
    [InlineData("Nocturnes, Op. 9: No. 1 in B-Flat Minor", "Chopin", "Nocturne No. 1 in B-flat minor")]
    [InlineData("Preludes, Op. 28: No. 3 in G Major", "Chopin", "Prélude 3")]
    [InlineData("Prelude in E minor, Op. 28, No. 4", "Chopin", "Prelude: Op. 28, No. 4 ('Suffocation')")]
    [InlineData("The Well-Tempered Clavier, Book 1: Prelude No. 1 in C Major, BWV 846", "Johann Sebastian Bach", "Das Wohltemperierte Clavier I, Praeludium I")]
    [InlineData("Goldberg Variations, BWV 988: Aria", "J.S. Bach", "Goldberg Variations - Aria")]
    [InlineData("Goldberg Variations, BWV 988: Variation 3. Canone all’Unisono", "Bach", "Goldberg Variations - 3")]
    [InlineData("Piano Sonata No. 11 in A Major, K. 331: III. Rondo alla turca", "Mozart", "Sonate Opus KV 331 - Rondo Alla Turca")]
    [InlineData("Piano Sonata No. 16 in C, K545: II. Andante", "Mozart", "Sonata Facile - Second movement")]
    [InlineData("Clair de Lune", "Claude Debussy", "Suite Bergamasque: Clair de Lune")]
    [InlineData("Deux Arabesques, L. 66: No. 2 in G major", "Debussy", "Deuxième Arabesque")]
    [InlineData("Minuet in G Major, BWV Anh. 114", "Bach", "Menuet")]
    [InlineData("Gnossienne No. 2", "Erik Satie", "Gnossienne No. 2")]
    [InlineData("Prelude in C-sharp minor", "Rachmaninov", "Prelude in C# minor")]
    public void TheScoreThatMatchesIsFound(string title, string artist, string? found) => Assert.Equal(found, Find(title, artist)?.Title);

    /// <summary>A wrong score looks right on the page, so nothing is offered unless one of them is plainly it.</summary>
    [Theory]
    [InlineData("Piano Sonata No. 8, Op. 13 “Pathétique”", "Beethoven")] // both movements fit as well as each other
    [InlineData("Goldberg Variations, BWV 988", "Bach")]
    [InlineData("Piano Sonata No. 1 in F minor, Op. 2 No. 1: IV. Prestissimo", "Beethoven")]
    [InlineData("Cello Sonata No. 1", "Beethoven")]
    [InlineData("Symphony No. 9 in D minor, Op. 125", "Beethoven")]
    [InlineData("Nocturne in G minor", "Chopin")]
    [InlineData("Nocturne", "Chopin")]
    [InlineData("Piano Sonata No. 14, K. 457", "Mozart")]
    [InlineData("Requiem in D Minor, K. 626: Lacrimosa", "Mozart")] // Mutopia has another part of it
    [InlineData("Sonatina in G Major, Op. 36 No. 5", "Clementi")] // and one of the six, not saying which
    [InlineData("Clair de Lune", "Wren Abbott")] // no composer named, and two of them have one
    public void NothingIsOfferedWhenNoneIsPlainlyIt(string title, string artist) => Assert.Null(Find(title, artist));

    [Fact]
    public void AnArrangementIsForARecordingOfOne() =>
        Assert.True(Find("Moonlight Sonata (for 2 guitars): 1st movement", "Beethoven")!.Arranged);

    [Theory]
    [InlineData("Harbour Light", "Wren Abbott", "Folk")]
    [InlineData("Roll Over Beethoven", "Wren Abbott", "Rock")]
    [InlineData("Prelude", "Wren Abbott", "Pop")]
    [InlineData("Handel with Care", "Wren Abbott", "Pop")]
    [InlineData("Quiet Life", "Sebastian Bach", "Rock")]
    [InlineData("Route K 9", "Wren Abbott", "Rock")]
    [InlineData("Suite for the End", "Wren Abbott", "Soundtrack")]
    public void AnOrdinarySongIsNotLookedFor(string title, string artist, string genre) => Assert.Null(WorkName.Of(Song(title, artist, genre)));

    [Fact]
    public void ItSaysWhoWroteItAndWhichMovement()
    {
        Assert.Equal("Beethoven · first movement", Named("Moonlight Sonata: I. Adagio sostenuto", "Ludwig van Beethoven").Line);
        Assert.Equal("Dvořák", Named("Symphony No. 9 in E minor, Op. 95", "Antonin Dvorak").Line);
        Assert.Null(WorkName.Of(Song("Evening Piece", "Wren Abbott", "Classical"))!.Line);
        Assert.Equal("Beethoven", Named("Beethoven: Für Elise", "Wren Abbott").Line);
        Assert.Equal("C. P. E. Bach", Named("Solfeggietto in C minor, H. 220", "Carl Philipp Emanuel Bach").Line);
    }

    /// <summary>Mutopia never matches an accent, and wants every word it is given.</summary>
    [Fact]
    public void TheSearchesGoFromTheNarrowestToTheComposerAlone()
    {
        var asked = Named("Nocturne No. 2 in E-Flat Major, Op. 9 No. 2", "Chopin").Searches;
        Assert.Equal(new ScoreSearch("ChopinFF", "9 2"), asked[0]);
        Assert.Equal(new ScoreSearch("ChopinFF", string.Empty), asked[^1]);
        Assert.Contains(new ScoreSearch("BeethovenLv", "Elise"), Named("Für Elise", "Beethoven").Searches);
        Assert.Contains(new ScoreSearch("SatieE", "gymnop 1"), Named("Gymnopédie No. 1", "Satie").Searches);
        Assert.Equal([new ScoreSearch(null, "Clair Lune")], WorkName.Of(Song("Clair de Lune", "Wren Abbott", "Classical"))!.Searches);
        Assert.Empty(Named("Boléro", "Maurice Ravel").Searches); // Mutopia has nothing of theirs to ask for
        Assert.All(asked, search => Assert.All(search.Words, letter => Assert.True(char.IsAscii(letter))));
    }

    [Fact]
    public void ImslpIsAskedForTheWorkByName() => Assert.Equal(
        "https://imslp.org/index.php?title=Special%3ASearch&search=Beethoven%20Piano%20Sonata%20No.%2014%20in%20C-Sharp%20Minor%2C%20Op.%2027%20No.%202%20%22Moonlight%22",
        Named("Piano Sonata No. 14 in C-Sharp Minor, Op. 27 No. 2 “Moonlight”: I. Adagio sostenuto", "Beethoven").ImslpSearch);

    [Theory]
    [InlineData("Piano", "Mutopia · typeset, free to use · piano")]
    [InlineData("2 Guitars", "Mutopia · typeset, free to use · 2 guitars")]
    [InlineData("Orchestra: Flutes, Oboes, Clarinets", "Mutopia · typeset, free to use · orchestra")]
    [InlineData("", "Mutopia · typeset, free to use")]
    public void TheCardSaysWhereItIsFrom(string instruments, string said) =>
        Assert.Equal(said, PublishedWords.From(Score("Nocturne", "F. F. Chopin", "Op. 9, No. 2", instruments), Named("Nocturne, Op. 9 No. 2", "Chopin")));

    /// <summary>The recording is the whole work and Mutopia has one movement of it: the card says so.</summary>
    [Fact]
    public void AScoreOfOneMovementSaysWhich() => Assert.Equal("Mutopia · typeset, free to use · piano · first movement",
        PublishedWords.From(Score("Sonata No. 1 (1st Movement: Allegro)", "L. V. Beethoven", "Op. 2, No. 1"), Named("Piano Sonata No. 1", "Beethoven")));

    private static WorkName Named(string title, string artist) => WorkName.Of(Song(title, artist))!;

    private static PublishedScore? Find(string title, string artist) => Named(title, artist).Best(Shelf);

    private static Track Song(string title, string artist, string genre = "Classical") =>
        new("one", title, artist, "Evening Pieces", artist, 1, 1, genre, TimeSpan.FromMinutes(5));

    private static PublishedScore Score(string title, string composer, string opus, string instruments = Piano, bool arranged = false) =>
        new(title, composer, opus, instruments, arranged, new Uri($"https://www.mutopiaproject.org/ftp/a/{(title + opus + instruments).GetHashCode():x}-a4.pdf"));
}
