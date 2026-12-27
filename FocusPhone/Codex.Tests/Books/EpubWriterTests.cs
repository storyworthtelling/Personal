using System.IO.Compression;
using System.Text;
using System.Xml.Linq;
using Codex.Domain.Books;
using Xunit;

namespace Codex.Tests.Books;

public sealed class EpubWriterTests
{
    private static readonly EpubDetails Details = new("urn:scan:harbor", "Boats & Ice", "Mara Lind", new DateTimeOffset(2026, 12, 27, 7, 0, 0, TimeSpan.FromHours(-5)), Series: "The Harbor", Volume: 2, Cover: [1, 2, 3]);

    private static TextPiece Words(string text) => new(PieceOfText.Words, text);

    private static BookBlock Paragraph(params TextPiece[] pieces) => new(BlockKind.Paragraph, pieces, 0);

    private static readonly ScannedBook Book = new(
    [
        new BookChapter("1", "The Long Freeze",
        [
            Paragraph(Words("The harbor froze"), new TextPiece(PieceOfText.Note, "n1"), Words(" in <January>.")),
            new BookBlock(BlockKind.Picture, [], 3, new Box(0, 0, 1, 1)),
            new BookBlock(BlockKind.Poem, [Words("The ice came down"), new TextPiece(PieceOfText.LineEnd, ""), Words("the river\u0001")], 4),
        ], [new BookNote("n1", "1", [Paragraph(Words("The log says the third."))], 0)]),
        new BookChapter("", "", [Paragraph(Words("A page with no title."))], []),
    ], []);

    private static Dictionary<string, byte[]> Open(byte[] epub)
    {
        using var zip = new ZipArchive(new MemoryStream(epub));
        return zip.Entries.ToDictionary(entry => entry.FullName, entry =>
        {
            using var from = entry.Open();
            using var to = new MemoryStream();
            from.CopyTo(to);
            return to.ToArray();
        });
    }

    private static XDocument Xml(Dictionary<string, byte[]> files, string name) => XDocument.Load(new MemoryStream(files[name]));

    [Fact]
    public void TheKindOfFileStandsUncompressedInItsFirstBytes()
    {
        var epub = EpubWriter.Write(Book, Details);

        Assert.Equal(0, BitConverter.ToUInt16(epub, 8));
        Assert.Equal("mimetypeapplication/epub+zip", Encoding.ASCII.GetString(epub, 30, 28));
    }

    [Fact]
    public void EveryPartIsListedOnceAndIsThere()
    {
        var files = Open(EpubWriter.Write(Book, Details, _ => [9]));
        var package = Xml(files, "OEBPS/content.opf");
        XNamespace opf = "http://www.idpf.org/2007/opf";

        var listed = package.Descendants(opf + "item").Select(item => $"OEBPS/{item.Attribute("href")!.Value}").ToList();

        Assert.Equal(listed.Count, listed.Distinct().Count());
        Assert.Equal(files.Keys.Except(["mimetype", "META-INF/container.xml", "OEBPS/content.opf"]).Order(), listed.Order());
        Assert.Equal(["cover", "part1", "part2"], package.Descendants(opf + "itemref").Select(item => item.Attribute("idref")!.Value));
        Assert.Contains("2026-12-27T12:00:00Z", package.ToString());
        Assert.Contains("The Harbor", package.ToString());
    }

    [Fact]
    public void ANoteStandsAfterItsParagraphAndTheTwoLeadToEachOther()
    {
        var page = Encoding.UTF8.GetString(Open(EpubWriter.Write(Book, Details))["OEBPS/part001.xhtml"]);

        Assert.Contains("froze<a class=\"cite\" id=\"n1-cited\" href=\"#n1\">1</a> in &lt;January&gt;.</p><aside class=\"note\" id=\"n1\"><p><a href=\"#n1-cited\">1</a> The log says the third.</p></aside>", page);
        Assert.Contains("The ice came down<br/>the river</p>", page);
        Assert.DoesNotContain("<img", page);
    }

    [Fact]
    public void AChapterWithNoTitleIsListedByTheBooks()
    {
        var files = Open(EpubWriter.Write(Book, Details));

        Assert.Equal(["1. The Long Freeze", "Boats & Ice"], Xml(files, "OEBPS/nav.xhtml").Descendants().Where(element => element.Name.LocalName == "a").Select(link => link.Value));
        Assert.Equal(["Boats & Ice", "1. The Long Freeze", "Boats & Ice"], Xml(files, "OEBPS/toc.ncx").Descendants().Where(element => element.Name.LocalName == "text").Select(text => text.Value));
    }

    [Fact]
    public void TheSameBookBoundTwiceIsTheSameFile()
    {
        Assert.Equal(EpubWriter.Write(Book, Details), EpubWriter.Write(Book, Details));
    }

    [Fact]
    public void AChapterIsWrittenBeforeTheNextIsMade()
    {
        using var to = new MemoryStream();
        var written = new List<long>();
        IEnumerable<BookChapter> Coming()
        {
            foreach (var chapter in Book.Chapters)
            {
                written.Add(to.Length);
                yield return chapter;
            }
        }

        EpubWriter.Write(to, Coming(), Details);

        Assert.Equal(EpubWriter.Write(Book, Details), to.ToArray());
        Assert.True(written.Count > 1 && written.Zip(written.Skip(1), (one, next) => next > one).All(more => more));
    }

    [Fact]
    public void AWordNobodyCouldReadIsAPictureWithTheBestGuessBehindIt()
    {
        var place = new PagePlace(3, new Box(1, 2, 3, 4));
        var book = new ScannedBook([new BookChapter("", "The Thaw", [new BookBlock(BlockKind.Paragraph, [new TextPiece(PieceOfText.Words, "had his own "), new TextPiece(PieceOfText.Cut, "idcas & co", place)], 3)], [])], []);
        string Page(Func<PagePlace, byte[]?> picture)
        {
            using var zip = new System.IO.Compression.ZipArchive(new MemoryStream(EpubWriter.Write(book, new EpubDetails(EpubDetails.IdOf("b"), "T", "A", DateTimeOffset.UnixEpoch), picture)));
            using var reader = new StreamReader(zip.GetEntry("OEBPS/part001.xhtml")!.Open());
            return System.Xml.Linq.XDocument.Parse(reader.ReadToEnd()).ToString();
        }

        Assert.Contains("<img class=\"cut\" src=\"picture001.jpg\" alt=\"idcas &amp; co\"", Page(asked => asked == place ? [1] : null));
        Assert.Contains("had his own idcas &amp; co", Page(_ => null));
    }

    private static readonly ScannedBook Bible = new(
    [
        new BookChapter("", "Introduction to Amos", [Paragraph(Words("It was set down by a herdsman."))], []) { Group = "Amos" },
        new BookChapter("", "Amos 1",
        [
            Paragraph(Words("The words of the herdsman. "), new TextPiece(PieceOfText.Verse, "2"), Words("And he said that the hills would dry.")),
            Paragraph(new TextPiece(PieceOfText.Verse, "3"), Words("And the men would not hear it.")),
        ], [])
        {
            Group = "Amos",
            Scripture = new ScriptureChapter(29, 1, [new VerseReferences(1, "ch. 7:14"), new VerseReferences(3, "ver. 6"), new VerseReferences(9, "ver. 3")],
                [new StudyNote("1:3–2:5", 3, [Paragraph(Words("The men of the hills."))]), new StudyNote("1:9", 9, [Paragraph(Words("The rope."))])],
                [new BookArticle("The Bells", [Paragraph(Words("Every ford had a bell."))])]),
        },
        new BookChapter("", "Amos 2", [Paragraph(Words("And again he said it."))], []) { Group = "Amos", Scripture = new ScriptureChapter(29, 2, [], [], []) },
        new BookChapter("", "Weights and Measures", [Paragraph(Words("A cask held nine buckets."))], []),
    ], []);

    [Fact]
    public void AChapterOfTheBibleHasItsVersesReferencesNotesAndArticlesInThatOrder()
    {
        var page = Encoding.UTF8.GetString(Open(EpubWriter.Write(Bible, Details))["OEBPS/scripture-30-001.xhtml"]);

        Assert.Contains("<h1 id=\"v1\">Amos 1</h1><p>The words of the herdsman. <span class=\"verse\" id=\"v2\">2</span>And he said that the hills would dry.</p>"
            + "<aside class=\"note references\"><p><a href=\"#v1\">1</a> ch. 7:14</p></aside>"
            + "<p><span class=\"verse\" id=\"v3\">3</span>And the men would not hear it.</p>"
            + "<aside class=\"note references\"><p><a href=\"#v3\">3</a> ver. 6</p><p>9 ver. 3</p></aside>"
            + "<section class=\"study\"><h2>Notes on Amos 1</h2><p><span class=\"place\"><a href=\"#v3\">1:3–2:5</a></span> The men of the hills.</p><p><span class=\"place\">1:9</span> The rope.</p></section>"
            + "<section class=\"article\"><h2>The Bells</h2><p>Every ford had a bell.</p></section></section>", page);
    }

    [Fact]
    public void ABiblesChaptersAreListedUnderTheirBook()
    {
        var files = Open(EpubWriter.Write(Bible, Details));

        Assert.Contains("<ol><li><a href=\"part001.xhtml\">Amos</a><ol><li><a href=\"part001.xhtml\">Introduction to Amos</a></li><li><a href=\"scripture-30-001.xhtml\">Amos 1</a></li><li><a href=\"scripture-30-002.xhtml\">Amos 2</a></li></ol></li>"
            + "<li><a href=\"part004.xhtml\">Weights and Measures</a></li></ol>", Encoding.UTF8.GetString(files["OEBPS/nav.xhtml"]));
        var points = Xml(files, "OEBPS/toc.ncx").Descendants().Where(element => element.Name.LocalName == "navPoint").Select(point => (point.Attribute("id")!.Value, point.Attribute("playOrder")!.Value));
        Assert.Equal([("point1", "1"), ("point1-1", "1"), ("point1-2", "2"), ("point1-3", "3"), ("point2", "4")], points);
    }
}
