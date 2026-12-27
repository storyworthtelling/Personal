using System.Globalization;
using System.IO.Compression;
using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Linq;

namespace Codex.Domain.Books;

/// <summary>One chapter as the epub's contents list it.</summary>
/// <param name="Group">The book of the Bible it is listed under, or empty.</param>
public sealed record EpubEntry(string File, string Name, string Group)
{
    /// <summary>The chapter of the Bible its file is named for, or null.</summary>
    public (int Book, int Chapter)? Scripture => EpubReader.ScriptureOf(File);
}

/// <summary>
/// Opens an epub <see cref="EpubWriter"/> bound and gives its chapters back as they went in, one at a time. A picture's
/// <see cref="PagePlace.Page"/> names it for <see cref="Picture"/>: its own page isn't in the epub.
/// </summary>
public sealed partial class EpubReader : IDisposable
{
    private const string Folder = "OEBPS/";

    private readonly ZipArchive zip;
    private readonly List<string> pictures = [];

    /// <param name="from">Left open until the reader is disposed.</param>
    /// <exception cref="InvalidDataException">It isn't an epub Plate made.</exception>
    public EpubReader(Stream from)
    {
        zip = new ZipArchive(from, ZipArchiveMode.Read);
        try
        {
            var package = Xml("content.opf");
            string Said(string name) => package.Descendants().FirstOrDefault(element => element.Name.LocalName == name)?.Value.Trim() ?? "";
            (Title, Author) = (Said("title"), Said("creator"));
            var list = Xml("nav.xhtml").Descendants().First(element => element.Name.LocalName == "nav").Elements().First(element => element.Name.LocalName == "ol");
            Chapters = [.. Entries(list, "")];
        }
        catch (Exception ex) when (ex is XmlException or InvalidOperationException or InvalidDataException)
        {
            zip.Dispose();
            throw new InvalidDataException("That isn’t a book Plate made.", ex);
        }
    }

    public string Title { get; }

    public string Author { get; }

    public IReadOnlyList<EpubEntry> Chapters { get; }

    public BookChapter Read(EpubEntry entry)
    {
        var body = Xml(entry.File).Descendants().First(element => element.Name.LocalName == "section");
        var notes = new List<BookNote>();
        var references = new List<VerseReferences>();
        var study = new List<StudyNote>();
        var articles = new List<BookArticle>();
        var blocks = new List<BookBlock>();
        var (number, title) = ("", "");
        foreach (var element in body.Elements())
        {
            switch (element.Name.LocalName, ClassOf(element))
            {
                case ("h1", _):
                    number = element.Elements().FirstOrDefault(within => ClassOf(within) == "number")?.Value ?? "";
                    title = element.Value[number.Length..].Trim();
                    break;
                case ("aside", "note references"):
                    references.AddRange(element.Elements().Select(ReferencesOf).OfType<VerseReferences>());
                    break;
                case ("aside", _):
                    notes.Add(NoteOf(element));
                    break;
                case ("section", "study"):
                    Study(element, study);
                    break;
                case ("section", _):
                    articles.Add(Article(element, notes));
                    break;
                default:
                    blocks.Add(BlockOf(element));
                    break;
            }
        }
        return new BookChapter(number, title, blocks, notes)
        {
            Group = entry.Group,
            Scripture = entry.Scripture is { } held ? new ScriptureChapter(held.Book, held.Chapter, references, study, articles) : null,
        };
    }

    /// <summary>The picture a block or a word of a chapter read here has, a JPEG, or null.</summary>
    public byte[]? Picture(PagePlace place)
    {
        if (place.Page < 0 || place.Page >= pictures.Count || zip.GetEntry(Folder + pictures[place.Page]) is not { } entry)
        {
            return null;
        }
        using var from = entry.Open();
        using var to = new MemoryStream();
        from.CopyTo(to);
        return to.ToArray();
    }

    public void Dispose() => zip.Dispose();

    internal static (int Book, int Chapter)? ScriptureOf(string file) =>
        ScriptureFile().Match(file) is { Success: true } match && Number(match.Groups[1].Value) is var book && Number(match.Groups[2].Value) is var chapter && BibleCanon.Has(book - 1, chapter, 1)
            ? (book - 1, chapter)
            : null;

    private static int Number(string digits) => int.Parse(digits, CultureInfo.InvariantCulture);

    private static string ClassOf(XElement element) => element.Attribute("class")?.Value ?? "";

    private static IEnumerable<EpubEntry> Entries(XElement list, string group)
    {
        foreach (var item in list.Elements())
        {
            var link = item.Elements().First(element => element.Name.LocalName == "a");
            if (item.Elements().FirstOrDefault(element => element.Name.LocalName == "ol") is { } within)
            {
                foreach (var entry in Entries(within, link.Value))
                {
                    yield return entry;
                }
            }
            else
            {
                yield return new EpubEntry(link.Attribute("href")!.Value, link.Value, group);
            }
        }
    }

    private XDocument Xml(string file)
    {
        using var from = (zip.GetEntry(Folder + file) ?? throw new InvalidDataException($"{file} is missing.")).Open();
        using var reader = XmlReader.Create(from, new XmlReaderSettings { DtdProcessing = DtdProcessing.Ignore, XmlResolver = null });
        return XDocument.Load(reader, LoadOptions.PreserveWhitespace);
    }

    // ---- What the writer wrote, read back ----

    private BookBlock BlockOf(XElement element)
    {
        var kind = (element.Name.LocalName, ClassOf(element)) switch
        {
            ("h2", _) => BlockKind.Section,
            ("blockquote", _) => BlockKind.Quotation,
            (_, "poem") => BlockKind.Poem,
            (_, "break") => BlockKind.Break,
            (_, "picture") => BlockKind.Picture,
            _ => BlockKind.Paragraph,
        };
        if (kind == BlockKind.Break)
        {
            return new BookBlock(kind, [], 0);
        }
        if (kind == BlockKind.Picture)
        {
            var place = PlaceOf(element.Descendants().First());
            return new BookBlock(kind, [], place.Page, place.Box);
        }
        return new BookBlock(kind, PiecesOf((kind == BlockKind.Quotation ? element.Elements().First() : element).Nodes()), 0);
    }

    private PagePlace PlaceOf(XElement image)
    {
        pictures.Add(image.Attribute("src")?.Value ?? "");
        return new PagePlace(pictures.Count - 1, new Box(0, 0, 1, 1));
    }

    private List<TextPiece> PiecesOf(IEnumerable<XNode> nodes)
    {
        var pieces = new List<TextPiece>();
        foreach (var node in nodes)
        {
            switch (node)
            {
                case XText text:
                    pieces.Add(new TextPiece(PieceOfText.Words, text.Value));
                    break;
                case XElement { Name.LocalName: "br" }:
                    pieces.Add(new TextPiece(PieceOfText.LineEnd, ""));
                    break;
                case XElement { Name.LocalName: "img" } image:
                    pieces.Add(new TextPiece(PieceOfText.Cut, image.Attribute("alt")?.Value ?? "", PlaceOf(image)));
                    break;
                case XElement element when ClassOf(element) == "verse":
                    pieces.Add(new TextPiece(PieceOfText.Verse, element.Value));
                    break;
                case XElement element when ClassOf(element) == "cite":
                    pieces.Add(new TextPiece(PieceOfText.Note, element.Attribute("href")!.Value.TrimStart('#')));
                    break;
                case XElement element:
                    pieces.AddRange(PiecesOf(element.Nodes()));
                    break;
            }
        }
        return pieces;
    }

    // What follows a mark or a place, without the space that parted them.
    private List<TextPiece> After(XElement paragraph, XElement mark)
    {
        var pieces = PiecesOf(mark.NodesAfterSelf());
        if (pieces is [{ Kind: PieceOfText.Words } first, ..])
        {
            pieces[0] = first with { Value = first.Value.TrimStart(' ') };
        }
        return pieces;
    }

    private BookNote NoteOf(XElement aside)
    {
        var id = aside.Attribute("id")!.Value;
        var paragraphs = aside.Elements().ToList();
        var mark = paragraphs[0].Elements().First();
        return new BookNote(id, mark.Value, [.. paragraphs.Select((paragraph, i) =>
            new BookBlock(BlockKind.Paragraph, i == 0 ? After(paragraph, mark) : PiecesOf(paragraph.Nodes()), 0))], 0);
    }

    private static VerseReferences? ReferencesOf(XElement paragraph)
    {
        var said = paragraph.Value;
        var space = said.IndexOf(' ', StringComparison.Ordinal);
        return space > 0 && int.TryParse(said[..space], NumberStyles.None, CultureInfo.InvariantCulture, out var verse) ? new VerseReferences(verse, said[(space + 1)..]) : null;
    }

    private void Study(XElement section, List<StudyNote> study)
    {
        foreach (var paragraph in section.Elements().Where(element => element.Name.LocalName == "p"))
        {
            if (paragraph.Elements().FirstOrDefault() is { } place && ClassOf(place) == "place")
            {
                study.Add(new StudyNote(place.Value, VerseOf(place.Value), [new BookBlock(BlockKind.Paragraph, After(paragraph, place), 0)]));
            }
            else
            {
                var block = new BookBlock(BlockKind.Paragraph, PiecesOf(paragraph.Nodes()), 0);
                if (study.Count == 0)
                {
                    study.Add(new StudyNote("", 1, [block]));
                }
                else
                {
                    study[^1] = study[^1] with { Blocks = [.. study[^1].Blocks, block] };
                }
            }
        }
    }

    private static int VerseOf(string place) => PlaceVerse().Match(place) is { Success: true } match ? Number(match.Groups[1].Value) : 1;

    private BookArticle Article(XElement section, List<BookNote> notes)
    {
        var blocks = new List<BookBlock>();
        var title = "";
        foreach (var element in section.Elements())
        {
            if (element.Name.LocalName == "aside")
            {
                notes.Add(NoteOf(element));
            }
            else if (element.Name.LocalName == "h2" && blocks.Count == 0 && title.Length == 0)
            {
                title = element.Value;
            }
            else
            {
                blocks.Add(BlockOf(element));
            }
        }
        return new BookArticle(title, blocks);
    }

    [GeneratedRegex(@"^scripture-(\d{2})-(\d{3})\.xhtml$")]
    private static partial Regex ScriptureFile();

    [GeneratedRegex(@"^(?:\d{1,3}:)?(\d{1,3})")]
    private static partial Regex PlaceVerse();
}
