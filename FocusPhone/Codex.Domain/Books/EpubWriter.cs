using System.IO.Compression;
using System.Text;

namespace Codex.Domain.Books;

/// <summary>What the epub says about itself.</summary>
/// <param name="Id">Names this scan for good, so a reading app keeps its place when the book is made again.</param>
/// <param name="Cover">The cover's photo, a JPEG, or null.</param>
public sealed record EpubDetails(string Id, string Title, string Author, DateTimeOffset Made, string Language = "en", string? Series = null, int? Volume = null, byte[]? Cover = null)
{
    /// <summary>The same name every time for the same scanned book.</summary>
    public static string IdOf(string book) => $"urn:uuid:{new Guid(System.Security.Cryptography.SHA256.HashData(Encoding.UTF8.GetBytes(book)).AsSpan(0, 16), bigEndian: true)}"; // not copy: an identifier
}

/// <summary>
/// Binds a scanned book as an EPUB 3 any reading app opens, with an EPUB 2 contents beside the new one for the older ones.
///
/// <para>A note stands right after the paragraph that cites it, linked both ways, and moves out into the margin beside that
/// paragraph on a page wide enough to have one.</para>
/// </summary>
public static class EpubWriter
{
    private const string Folder = "OEBPS/";

    // The same book bound twice is the same file, byte for byte.
    private static readonly DateTimeOffset Stamp = new(2000, 1, 1, 0, 0, 0, TimeSpan.Zero);

    /// <param name="picture">Cuts a place out of its page as a JPEG, or null when it can't.</param>
    public static byte[] Write(ScannedBook book, EpubDetails details, Func<PagePlace, byte[]?>? picture = null)
    {
        using var stream = new MemoryStream();
        using (var zip = new ZipArchive(stream, ZipArchiveMode.Create, leaveOpen: true))
        {
            void Add(string name, byte[] content, CompressionLevel level = CompressionLevel.Optimal)
            {
                var entry = zip.CreateEntry(name, level);
                entry.LastWriteTime = Stamp;
                using var to = entry.Open();
                to.Write(content);
            }
            void AddText(string name, string content) => Add(name, Encoding.UTF8.GetBytes(content));

            // The format asks for this first and uncompressed, so the kind of file shows in its opening bytes.
            Add("mimetype", Encoding.ASCII.GetBytes("application/epub+zip"), CompressionLevel.NoCompression);
            AddText("META-INF/container.xml", """
                <?xml version="1.0" encoding="utf-8"?>
                <container version="1.0" xmlns="urn:oasis:names:tc:opendocument:xmlns:container"><rootfiles><rootfile full-path="OEBPS/content.opf" media-type="application/oebps-package+xml"/></rootfiles></container>
                """);
            AddText($"{Folder}style.css", Style);

            var chapters = book.Chapters.Where(chapter => chapter.Name.Length > 0 || chapter.Blocks.Count > 0)
                .Select((chapter, i) => (Chapter: chapter, File: $"part{i + 1:000}.xhtml", Name: chapter.Name.Length > 0 ? chapter.Name : details.Title)).ToList();
            var images = new List<string>();
            foreach (var (chapter, file, name) in chapters)
            {
                var body = new ChapterPage(chapter, place =>
                {
                    if (picture?.Invoke(place) is not { Length: > 0 } content)
                    {
                        return null;
                    }
                    images.Add($"picture{images.Count + 1:000}.jpg");
                    Add($"{Folder}{images[^1]}", content, CompressionLevel.NoCompression);
                    return images[^1];
                }).Write();
                AddText($"{Folder}{file}", Page(name, details.Language, body));
            }

            if (details.Cover is not null)
            {
                Add($"{Folder}cover.jpg", details.Cover, CompressionLevel.NoCompression);
                AddText($"{Folder}cover.xhtml", Page(details.Title, details.Language,
                    $"<section epub:type=\"cover\" class=\"cover\"><img src=\"cover.jpg\" alt=\"{Escape($"The cover of {details.Title}")}\"/></section>"));
            }

            var entries = chapters.Select(chapter => (chapter.File, chapter.Name)).ToList();
            AddText($"{Folder}nav.xhtml", Page(details.Title, details.Language,
                $"<nav epub:type=\"toc\" id=\"toc\"><h1>Contents</h1><ol>{string.Concat(entries.Select(entry => $"<li><a href=\"{entry.File}\">{Escape(entry.Name)}</a></li>"))}</ol></nav>"));
            AddText($"{Folder}toc.ncx", Ncx(details, entries));
            AddText($"{Folder}content.opf", Package(details, entries.Select(entry => entry.File).ToList(), images));
        }
        return stream.ToArray();
    }

    /// <summary>Text safe to stand in XML, with the control characters a bad read can leave taken out.</summary>
    internal static string Escape(string text)
    {
        var safe = new StringBuilder(text.Length);
        for (var i = 0; i < text.Length; i++)
        {
            var letter = text[i];
            if (char.IsHighSurrogate(letter) && i + 1 < text.Length && char.IsLowSurrogate(text[i + 1]))
            {
                safe.Append(letter).Append(text[++i]);
                continue;
            }
            safe.Append(letter switch
            {
                '&' => "&amp;",
                '<' => "&lt;",
                '>' => "&gt;",
                '"' => "&quot;",
                '\t' or '\n' or '\r' => letter.ToString(),
                < ' ' or '\uFFFE' or '\uFFFF' => "",
                _ when char.IsSurrogate(letter) => "",
                _ => letter.ToString(),
            });
        }
        return safe.ToString();
    }

    private static string Page(string title, string language, string body) => $"""
        <?xml version="1.0" encoding="utf-8"?>
        <!DOCTYPE html>
        <html xmlns="http://www.w3.org/1999/xhtml" xmlns:epub="http://www.idpf.org/2007/ops" lang="{Escape(language)}" xml:lang="{Escape(language)}">
        <head><title>{Escape(title)}</title><link rel="stylesheet" type="text/css" href="style.css"/></head>
        <body>{body}</body>
        </html>
        """;

    private static string Package(EpubDetails details, IReadOnlyList<string> files, IReadOnlyList<string> images)
    {
        var made = details.Made.ToUniversalTime().ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", System.Globalization.CultureInfo.InvariantCulture);
        var series = details.Series is not { Length: > 0 } name ? "" :
            $"<meta property=\"belongs-to-collection\" id=\"series\">{Escape(name)}</meta><meta refines=\"#series\" property=\"collection-type\">series</meta>"
            + (details.Volume is { } volume ? $"<meta refines=\"#series\" property=\"group-position\">{volume}</meta>" : "")
            // What Calibre and most reading apps read.
            + $"<meta name=\"calibre:series\" content=\"{Escape(name)}\"/>"
            + (details.Volume is { } index ? $"<meta name=\"calibre:series_index\" content=\"{index}\"/>" : "");
        var author = details.Author.Length == 0 ? "" : $"<dc:creator>{Escape(details.Author)}</dc:creator>";
        var cover = details.Cover is not null;
        return $"""
            <?xml version="1.0" encoding="utf-8"?>
            <package xmlns="http://www.idpf.org/2007/opf" version="3.0" unique-identifier="id" xml:lang="{Escape(details.Language)}">
            <metadata xmlns:dc="http://purl.org/dc/elements/1.1/"><dc:identifier id="id">{Escape(details.Id)}</dc:identifier><dc:title>{Escape(details.Title)}</dc:title>{author}<dc:language>{Escape(details.Language)}</dc:language><meta property="dcterms:modified">{made}</meta>{series}{(cover ? "<meta name=\"cover\" content=\"cover-image\"/>" : "")}</metadata>
            <manifest><item id="nav" href="nav.xhtml" media-type="application/xhtml+xml" properties="nav"/><item id="ncx" href="toc.ncx" media-type="application/x-dtbncx+xml"/><item id="style" href="style.css" media-type="text/css"/>{(cover ? "<item id=\"cover-image\" href=\"cover.jpg\" media-type=\"image/jpeg\" properties=\"cover-image\"/><item id=\"cover\" href=\"cover.xhtml\" media-type=\"application/xhtml+xml\"/>" : "")}{string.Concat(files.Select((file, i) => $"<item id=\"part{i + 1}\" href=\"{file}\" media-type=\"application/xhtml+xml\"/>"))}{string.Concat(images.Select((file, i) => $"<item id=\"picture{i + 1}\" href=\"{file}\" media-type=\"image/jpeg\"/>"))}</manifest>
            <spine toc="ncx">{(cover ? "<itemref idref=\"cover\"/>" : "")}{string.Concat(files.Select((_, i) => $"<itemref idref=\"part{i + 1}\"/>"))}</spine>
            </package>
            """;
    }

    private static string Ncx(EpubDetails details, IReadOnlyList<(string File, string Name)> entries) => $"""
        <?xml version="1.0" encoding="utf-8"?>
        <ncx xmlns="http://www.daisy.org/z3986/2005/ncx/" version="2005-1"><head><meta name="dtb:uid" content="{Escape(details.Id)}"/></head><docTitle><text>{Escape(details.Title)}</text></docTitle>
        <navMap>{string.Concat(entries.Select((entry, i) => $"<navPoint id=\"point{i + 1}\" playOrder=\"{i + 1}\"><navLabel><text>{Escape(entry.Name)}</text></navLabel><content src=\"{entry.File}\"/></navPoint>"))}</navMap></ncx>
        """;

    // Sizes are in ems, so the reader's own choice of type leads.
    private const string Style = """
        body { margin: 0 5%; line-height: 1.45; }
        h1 { text-align: center; font-size: 1.5em; margin: 2em 0 1.5em; page-break-before: always; }
        h1 .number { display: block; font-size: 0.7em; font-weight: normal; margin-bottom: 0.4em; }
        h2 { font-size: 1.1em; margin: 1.6em 0 0.6em; page-break-after: avoid; }
        p { margin: 0; text-indent: 1.4em; }
        h1 + p, h2 + p, .break + p, blockquote + p, .poem + p, .first { text-indent: 0; }
        blockquote { margin: 0.9em 2em; }
        blockquote p { text-indent: 0; }
        .poem { margin: 0.9em 2em; text-indent: 0; }
        .break { text-align: center; text-indent: 0; margin: 1em 0; }
        .picture { text-align: center; text-indent: 0; margin: 1em 0; page-break-inside: avoid; }
        .picture img, .cover img { max-width: 100%; }
        .cut { height: 1.3em; max-width: 100%; vertical-align: text-bottom; }
        .cover { text-align: center; }
        .cite, .verse { font-size: 0.7em; line-height: 0; vertical-align: super; }
        .verse { font-weight: bold; padding-right: 0.15em; }
        a { text-decoration: none; }
        .note { font-size: 0.82em; line-height: 1.35; margin: 0.5em 0 0.7em 1.4em; padding-left: 0.7em; border-left: 1px solid; }
        .note p { text-indent: 0; }
        @media (min-width: 46em) {
          body { margin: 0 17em 0 5%; }
          .note { float: right; clear: right; width: 15em; margin: 0 -16.5em 0.8em 0; }
        }
        """;

    // One chapter's page.
    private sealed class ChapterPage(BookChapter chapter, Func<PagePlace, string?> picture)
    {
        private readonly Dictionary<string, BookNote> notes = chapter.Notes.ToDictionary(note => note.Id);
        private readonly StringBuilder page = new();

        public string Write()
        {
            page.Append("<section epub:type=\"chapter\">");
            if (chapter.Name.Length > 0)
            {
                var number = chapter.Number.Length > 0 && chapter.Title.Length > 0 ? $"<span class=\"number\">{Escape(chapter.Number)}</span> " : "";
                page.Append($"<h1>{number}{Escape(chapter.Title.Length > 0 ? chapter.Title : chapter.Number)}</h1>");
            }
            foreach (var block in chapter.Blocks)
            {
                Block(block);
                foreach (var cited in block.Pieces.Where(piece => piece.Kind == PieceOfText.Note && notes.ContainsKey(piece.Value)))
                {
                    Note(notes[cited.Value]);
                }
            }
            return page.Append("</section>").ToString();
        }

        private void Block(BookBlock block)
        {
            switch (block.Kind)
            {
                case BlockKind.Break:
                    page.Append("<p class=\"break\">* * *</p>");
                    break;
                case BlockKind.Picture:
                    if (block.Picture is { } box && picture(new PagePlace(block.Page, box)) is { } file)
                    {
                        page.Append($"<p class=\"picture\"><img src=\"{file}\" alt=\"A picture from the book\"/></p>");
                    }
                    break;
                case BlockKind.Section:
                    page.Append($"<h2>{Pieces(block)}</h2>");
                    break;
                case BlockKind.Quotation:
                    page.Append($"<blockquote><p>{Pieces(block)}</p></blockquote>");
                    break;
                case BlockKind.Poem:
                    page.Append($"<p class=\"poem\">{Pieces(block)}</p>");
                    break;
                default:
                    page.Append($"<p>{Pieces(block)}</p>");
                    break;
            }
        }

        // Older apps know nothing of notes and simply show it here. It is not marked as a footnote for newer ones, which
        // would hide it until its number is tapped.
        private void Note(BookNote note)
        {
            page.Append($"<aside class=\"note\" id=\"{note.Id}\">");
            for (var i = 0; i < note.Blocks.Count; i++)
            {
                var back = i == 0 ? $"<a href=\"#{note.Id}-cited\">{Escape(Mark(note))}</a> " : "";
                page.Append($"<p>{back}{Pieces(note.Blocks[i])}</p>");
            }
            page.Append("</aside>");
        }

        private string Pieces(BookBlock block) => string.Concat(block.Pieces.Select(piece => piece.Kind switch
        {
            PieceOfText.Words => Escape(piece.Value),
            PieceOfText.LineEnd => "<br/>",
            PieceOfText.Cut => piece.Place is { } place && picture(place) is { } file
                ? $"<img class=\"cut\" src=\"{file}\" alt=\"{Escape(piece.Value)}\"/>" : Escape(piece.Value),
            PieceOfText.Verse => $"<span class=\"verse\">{Escape(piece.Value)}</span>",
            _ => notes.TryGetValue(piece.Value, out var note)
                ? $"<a class=\"cite\" id=\"{note.Id}-cited\" href=\"#{note.Id}\">{Escape(Mark(note))}</a>" : "",
        }));

        // A note whose own number was never made out still needs something to tap.
        private static string Mark(BookNote note) => note.Mark.Length == 0 || note.Mark == $"{LineReader.Unread}" ? "*" : note.Mark;
    }
}
