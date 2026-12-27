using System.Text;
using System.Text.RegularExpressions;

namespace Codex.Domain.Books;

/// <summary>
/// Turns the pages of a study Bible back into its books and chapters: every verse numbered, its references and translators'
/// notes beside it, the study notes after the chapter under their verses, and any article that broke into the text after
/// those. It takes one book of the Bible at a time, so a phone never holds the whole of it.
/// </summary>
public static partial class BibleMaker
{
    private const int EnoughMarks = 3;
    private const int ManyMarks = 7;
    private const double LikelyVerse = 1.5;
    private const double TitleSize = 1.4;
    private const int MostInTitle = 6;
    private const double HeadHeight = 0.16;
    private const int MostMissing = 12;
    private const double Indented = 0.6;
    private const double Stanza = 1.45;
    private const double UsualIndent = 1.5;
    private const double WidestIndent = 2.4;

    /// <param name="Glance">What the page says about itself.</param>
    internal sealed record Seen(int Index, BibleHead? Head, bool Scripture, PageGlance Glance);

    /// <summary>
    /// What a page says about itself before it is read closely. Small enough to keep one for every page of a Bible, when the
    /// pages themselves are too much for a phone.
    /// </summary>
    /// <param name="Marks">How much on it may be a verse's number.</param>
    /// <param name="Verses">The height of the type of each line with a likely verse number, once for every such line.</param>
    /// <param name="VerseCount">How many of those numbers there are.</param>
    /// <param name="Names">The books of the Bible named alone on a line, each with the height of its type.</param>
    /// <param name="Numbers">The numbers standing where a page number might.</param>
    internal sealed record PageGlance(BibleHead? Head, int Marks, int VerseCount, IReadOnlyList<double> Verses, IReadOnlyList<(double Size, int Book)> Names, IReadOnlyList<int> Numbers)
    {
        public static PageGlance At(ReadPage page)
        {
            var (marks, count, verses, names) = (0, 0, new List<double>(), new List<(double, int)>());
            foreach (var line in page.Lines)
            {
                var likely = 0;
                foreach (var mark in VerseMarks.Of(line, 0))
                {
                    marks += mark.Skipped >= 1 ? 1 : 0;
                    likely += mark.Skipped >= LikelyVerse ? 1 : 0;
                }
                count += likely;
                if (likely > 0)
                {
                    verses.Add(line.Size);
                }
                if (line.Words.Count <= MostInTitle && BibleHead.Read(line.Text) is { Chapter: null } named)
                {
                    names.Add((line.Size, named.Book));
                }
            }
            return new PageGlance(HeadOf(page), marks, count, verses, names, PageLabeller.NumbersSeen(page));
        }
    }

    /// <summary>Whether these pages are a Bible's: heads that name chapter and verse, over text with its verses numbered.</summary>
    public static bool IsBible(IReadOnlyList<ReadPage> pages) => IsBible(pages.Select(PageGlance.At).ToList());

    internal static bool IsBible(IReadOnlyList<PageGlance> pages)
    {
        // A commentary's heads name chapter and verse too, but the text under them isn't numbered.
        var headed = pages.Count(page => page.Head?.Verse is not null);
        return headed >= 2 && headed * 5 >= pages.Count && pages.Count(page => page.Head?.Verse is not null && page.Marks >= EnoughMarks) * 2 >= headed;
    }

    /// <summary>A Bible cut into the parts it is made in, going by a glance at each page.</summary>
    internal sealed class Plan
    {
        private readonly List<Seen> seen;
        private readonly IReadOnlyList<int?> numbers;
        private readonly double body;

        public Plan(IReadOnlyList<PageGlance> glances)
        {
            seen = Look(glances);
            numbers = PageNumbers.Of(glances.Select(glance => glance.Numbers).ToList()).Numbers;
            // One word put right shifts it by a hair, and no other part is to be made again for that.
            body = Math.Round(LineReader.Median(seen.Where(page => page.Scripture).SelectMany(page => page.Glance.Verses)), 1);
            Parts = Cut(seen, body);
        }

        public IReadOnlyList<Part> Parts { get; }

        /// <summary>Everything a part's making turns on besides what its pages say, which <paramref name="page"/> tells for each.</summary>
        public string Key(Part part, Func<int, string> page) => FormattableString.Invariant($"{part.Book}|{part.Introduces}|{body}|")
            + string.Join('|', part.Pages.Select(at => $"{at} {numbers[at]} {seen[at].Scripture} {seen[at].Head} {page(at)}"));

        public ScannedBook Make(int at, IReadOnlyList<ReadPage> pages, bool asItIs)
        {
            var part = Parts[at];
            if (part.Book is { } book)
            {
                return new BookPass(book, pages, part.Pages, seen, numbers, body, asItIs, $"b{at}").Make();
            }
            var plain = Plain(pages, part.Pages, numbers, asItIs, $"p{at}");
            return part.Introduces is { } introduced ? plain with { Chapters = [Introduction(introduced, plain.Chapters)] } : plain;
        }
    }

    // Which pages are the Bible's text, going by their heads and by each other.
    private static List<Seen> Look(IReadOnlyList<PageGlance> glances)
    {
        var seen = glances.Select((glance, i) => new Seen(i, glance.Head,
            glance.Head?.Verse is not null || (glance.Head is { Chapter: not null } && glance.Marks >= EnoughMarks), glance)).ToList();
        // A page whose head can't be read is still text when it is full of verse numbers and its neighbors are of one book.
        for (var i = 0; i < seen.Count; i++)
        {
            if (seen[i].Head is null && seen[i].Glance.VerseCount >= ManyMarks)
            {
                var before = seen.FindLastIndex(i, page => page.Scripture) is >= 0 and var last ? seen[last].Head : null;
                var after = seen.FindIndex(i, page => page.Scripture) is >= 0 and var next ? seen[next].Head : null;
                if ((before ?? after) is { } near && (before is null || after is null || before.Value.Book == after.Value.Book))
                {
                    seen[i] = seen[i] with { Scripture = true, Head = new BibleHead(near.Book, null, null) };
                }
            }
        }
        return seen;
    }

    private static BibleHead? HeadOf(ReadPage page)
    {
        if (page.Lines.Count == 0)
        {
            return null;
        }
        var top = page.Lines.Min(line => line.Foot);
        var lines = page.Lines.Where(line => line.Foot <= top + page.Height * 0.03).OrderBy(line => line.Box.Left).ToList();
        return BibleHead.Read(string.Join(' ', lines.Select(line => line.Text))) ?? lines.Select(line => BibleHead.Read(line.Text)).FirstOrDefault(head => head is not null);
    }

    // The page without its head and its number.
    private static ReadPage WithoutHead(ReadPage page, int? number)
    {
        if (page.Lines.Count == 0)
        {
            return page;
        }
        var (top, foot) = (page.Lines.Min(line => line.Foot), page.Lines.Max(line => line.Foot));
        var rule = page.Rules.Where(rule => rule.At(page.Width / 2) < page.Height * HeadHeight).Cast<PageRule?>().FirstOrDefault(rule =>
            page.Lines.Count(line => line.Foot < rule!.Value.At(line.Box.Middle)) is > 0 and <= 4);
        bool IsHead(ReadLine line) => (rule is { } ruled && line.Foot < ruled.At(line.Box.Middle))
            || (line.Foot <= top + page.Height * 0.03 && (BibleHead.Read(line.Text) is not null || (line.Words.Count <= 9 && BibleHead.Read(string.Join(' ', line.Words.SkipLast(1).Select(word => word.Text))) is not null)))
            || (number is { } own && (line.Foot <= top + page.Height * 0.04 || line.Foot >= foot - page.Height * 0.02) && line.Words.Count == 1 && BibleHead.Number(line.Text) == own);
        return page with { Lines = page.Lines.Where(line => !IsHead(line)).ToList() };
    }

    /// <param name="Book">The book of the Bible these pages are of, or null for pages that aren't its text.</param>
    /// <param name="Introduces">The book such pages introduce.</param>
    internal sealed record Part(int? Book, IReadOnlyList<int> Pages, int? Introduces = null);

    // The pages cut into the Bible's books, each with whatever broke into it, and what stands before, between and after.
    private static List<Part> Cut(List<Seen> seen, double body)
    {
        var parts = new List<Part>();
        var other = new List<int>();
        for (var i = 0; i < seen.Count; i++)
        {
            if (!seen[i].Scripture)
            {
                other.Add(i);
                continue;
            }
            var book = seen[i].Head!.Value.Book;
            var last = parts.LastOrDefault();
            if (last?.Book == book)
            {
                parts[^1] = last with { Pages = [.. last.Pages, .. other, i] };
                other.Clear();
                continue;
            }
            var opens = other.FindIndex(page => Introduces(seen[page], book, body));
            // A head that says so runs over every page but the first, which has the title.
            if (opens > 0 && seen[other[opens]].Head is not null && seen[other[opens - 1]].Head is null)
            {
                opens--;
            }
            var (before, introducing) = opens < 0 ? (other.ToList(), []) : (other.Take(opens).ToList(), other.Skip(opens).ToList());
            if (before.Count > 0)
            {
                // What follows a book's last page broke into its last chapter, unless there was no book yet.
                if (last?.Book is not null)
                {
                    parts[^1] = last with { Pages = [.. last.Pages, .. before] };
                }
                else
                {
                    parts.Add(new Part(null, before));
                }
            }
            if (introducing.Count > 0)
            {
                parts.Add(new Part(null, introducing, book));
            }
            parts.Add(new Part(book, [i]));
            other.Clear();
        }
        if (other.Count > 0)
        {
            var end = parts.LastOrDefault();
            if (end?.Book is { } ended && !(ended == BibleCanon.Books.Count - 1 && seen[end.Pages[^1]].Head?.Chapter == BibleCanon.Books[ended].Verses.Count))
            {
                parts[^1] = end with { Pages = [.. end.Pages, .. other] };
            }
            else
            {
                parts.Add(new Part(null, other));
            }
        }
        return parts;
    }

    // Whether a page opens a book's introduction: its head says so, or the book's name stands on it in big type.
    private static bool Introduces(Seen page, int book, double body) =>
        page.Head is { Chapter: null } head && head.Book == book || page.Glance.Names.Any(name => name.Book == book && name.Size > body * TitleSize);

    /// <summary>Pages that aren't the Bible's text, made as any other book's are.</summary>
    private static ScannedBook Plain(IReadOnlyList<ReadPage> pages, IReadOnlyList<int> of, IReadOnlyList<int?> numbers, bool asItIs, string name)
    {
        var made = BookMaker.Ordinary(of.Select(page => WithoutHead(pages[page], numbers[page])).ToList(), asItIs);
        TextPiece Piece(TextPiece piece) => piece.Kind == PieceOfText.Note ? piece with { Value = name + piece.Value }
            : piece.Place is { } place ? piece with { Place = place with { Page = of[place.Page] } } : piece;
        BookBlock Block(BookBlock block) => block with { Page = of[block.Page], Pieces = block.Pieces.Select(Piece).ToList() };
        return new ScannedBook(
            made.Chapters.Select(chapter => chapter with
            {
                Blocks = chapter.Blocks.Select(Block).ToList(),
                Notes = chapter.Notes.Select(note => note with { Id = name + note.Id, Page = of[note.Page], Blocks = note.Blocks.Select(Block).ToList() }).ToList(),
            }).ToList(),
            made.Doubts.Select(doubt => doubt with { Page = of[doubt.Page], LookOn = doubt.LookOn.Select(page => of[page]).ToList() }).ToList());
    }

    private static BookChapter Introduction(int book, IReadOnlyList<BookChapter> chapters)
    {
        var name = BibleCanon.Books[book].Name;
        return new BookChapter("", $"Introduction to {name}", Run(chapters, name), chapters.SelectMany(chapter => chapter.Notes).ToList()) { Group = name };
    }

    // Several titled parts as one run of blocks, each title a heading in it.
    private static List<BookBlock> Run(IEnumerable<BookChapter> chapters, string named)
    {
        var blocks = new List<BookBlock>();
        foreach (var chapter in chapters)
        {
            if (chapter.Name.Length > 0 && Phrase.Folded(chapter.Name) != Phrase.Folded(named) && chapter.Blocks.Count > 0)
            {
                blocks.Add(new BookBlock(BlockKind.Section, [new TextPiece(PieceOfText.Words, chapter.Name)], chapter.Blocks[0].Page));
            }
            blocks.AddRange(chapter.Blocks);
        }
        // A heading over blank lines for the reader's own notes has nothing under it.
        while (blocks.Count > 0 && blocks[^1].Kind == BlockKind.Section)
        {
            blocks.RemoveAt(blocks.Count - 1);
        }
        return blocks;
    }

    /// <summary>One book of the Bible.</summary>
    private sealed partial class BookPass(
        int book, IReadOnlyList<ReadPage> pages, IReadOnlyList<int> of, List<Seen> seen, IReadOnlyList<int?> numbers, double body, bool asItIs, string name)
    {
        private sealed class HeldLine(ScriptureLine line, int page, double leading, double body)
        {
            public ScriptureLine Line { get; } = line;

            public int Page { get; } = page;

            public double Body { get; } = body;

            public FlowLine Flow { get; set; } = new(line.Placed, page, leading);

            public bool IsHeading { get; set; }

            /// <summary>The chapter that starts here, or 0.</summary>
            public int Starts { get; set; }

            /// <summary>The chapter of the first verse found in it, or 0.</summary>
            public int Holds { get; set; }

            /// <summary>The chapter it is in.</summary>
            public int Chapter { get; set; }

            public double Indent => Line.Beside ? 0 : Flow.Placed.Indent / Body;
        }

        private sealed class HeldStudy(int chapter, int verse, string place)
        {
            public int Chapter { get; } = chapter;

            public int Verse { get; } = verse;

            public string Place { get; } = place;

            public List<FlowLine> Lines { get; } = [];
        }

        private readonly List<HeldLine> text = [];
        private readonly List<(int Page, BibleZones Zones)> zones = [];
        private readonly List<PageDoubt> doubts = [];

        public ScannedBook Make()
        {
            var articles = new List<(List<int> Pages, int After)>();
            foreach (var page in of)
            {
                if (!seen[page].Scripture)
                {
                    if (articles.Count == 0 || articles[^1].Pages[^1] != of[of.ToList().IndexOf(page) - 1])
                    {
                        articles.Add(([], text.Count - 1));
                    }
                    articles[^1].Pages.Add(page);
                    continue;
                }
                var cut = BibleZones.Of(WithoutHead(pages[page], numbers[page]), body);
                zones.Add((page, cut));
                text.AddRange(cut.Text.Where(line => !IsTitle(line.Placed.Line)).Select(line => new HeldLine(line, page, cut.Leading, body)));
            }

            NumberVerses();
            FindHeadings();
            SetChapters();
            Shape();

            var vocabulary = new Vocabulary(text.Select(line => line.Flow.Placed.Line).Concat(zones.SelectMany(zone => zone.Zones.Study.Lines).Select(line => line.Line)));
            var notes = TranslatorsNotes(out var placeless);
            var references = References();
            var study = StudyNotes();
            foreach (var line in text.Select(held => held.Flow).Concat(study.SelectMany(note => note.Lines)))
            {
                foreach (var (word, doubt) in BookMaker.UnsureWords(line, vocabulary))
                {
                    word.Cut = asItIs;
                    doubts.Add(doubt);
                }
            }

            var builder = new ParagraphBuilder(vocabulary, body);
            var small = new ParagraphBuilder(vocabulary, LineReader.Median(study.SelectMany(note => note.Lines).Select(line => line.Size)));
            var tiny = new ParagraphBuilder(vocabulary, LineReader.Median(notes.SelectMany(note => note.Lines).Select(line => line.Size)));
            var chapters = new List<BookChapter>();
            foreach (var chapter in text.GroupBy(line => line.Chapter))
            {
                var blocks = Blocks(chapter.ToList(), builder);
                var cited = blocks.SelectMany(block => block.Pieces).Where(piece => piece.Kind == PieceOfText.Note).Select(piece => notes.First(note => note.Id == piece.Value))
                    .Select(note => new BookNote(note.Id, note.Mark, tiny.Build(note.Lines), note.Page)).ToList();
                chapters.Add(new BookChapter("", BibleCanon.Books[book].Chapter(chapter.Key), blocks, cited)
                {
                    Group = BibleCanon.Books[book].Name,
                    Scripture = new ScriptureChapter(book, chapter.Key,
                        references.Where(reference => reference.Chapter == chapter.Key).Select(reference => new VerseReferences(reference.Verse, reference.Text)).ToList(), [], []),
                });
            }
            if (chapters.Count == 0)
            {
                return new ScannedBook([], doubts);
            }

            foreach (var note in study)
            {
                Amend(chapters, note.Chapter, scripture => scripture with { Study = [.. scripture.Study, new StudyNote(note.Place, note.Verse, small.Build(note.Lines))] });
            }
            for (var i = 0; i < articles.Count; i++)
            {
                var plain = Plain(pages, articles[i].Pages, numbers, asItIs, $"{name}a{i}");
                doubts.AddRange(plain.Doubts);
                var after = articles[i].After >= 0 ? text[articles[i].After].Chapter : text[0].Chapter;
                var titled = plain.Chapters.FirstOrDefault(chapter => chapter.Blocks.Count > 0)?.Name ?? "";
                var blocks = Run(plain.Chapters, titled);
                if (blocks.Count == 0)
                {
                    continue;
                }
                var at = Amend(chapters, after, scripture => scripture with { Articles = [.. scripture.Articles, new BookArticle(titled, blocks)] });
                chapters[at] = chapters[at] with { Notes = [.. chapters[at].Notes, .. plain.Chapters.SelectMany(chapter => chapter.Notes)] };
            }
            foreach (var note in placeless)
            {
                doubts.Add(new PageDoubt(note.Page, DoubtKind.NoteWithoutPlace, note.Mark, note.Opening, note.Lines[0].Words[0].Read.Box, [note.Page]));
                // With no place in the text it still says something, so it stands with the study notes.
                var beside = text.FindLast(line => line.Page == note.Page)?.Chapter ?? chapters[^1].Scripture!.Chapter;
                Amend(chapters, beside, scripture => scripture with { Study = [.. scripture.Study, new StudyNote("", 0, tiny.Build(note.Lines))] });
            }
            return new ScannedBook(chapters, doubts);
        }

        private static int Amend(List<BookChapter> chapters, int chapter, Func<ScriptureChapter, ScriptureChapter> change)
        {
            var at = Math.Max(0, chapters.FindLastIndex(held => held.Scripture!.Chapter <= chapter));
            chapters[at] = chapters[at] with { Scripture = change(chapters[at].Scripture!) };
            return at;
        }

        // The book's own name in big type over its first chapter.
        private bool IsTitle(ReadLine line) => line.Size > body * TitleSize && line.Words.Count <= MostInTitle && BibleHead.Read(line.Text) is { Chapter: null } named && named.Book == book;

        private void NumberVerses()
        {
            var marks = new List<VerseMark>();
            for (var i = 0; i < text.Count; i++)
            {
                if (text[i].Line.Chapter is { } chapter)
                {
                    marks.Add(new VerseMark(i, -1, $"{chapter}", "", 3));
                }
                marks.AddRange(VerseMarks.Of(text[i].Flow.Placed.Line, i));
            }
            var run = VerseRun.Of(book, marks, marks.Select(mark => seen[text[mark.Line].Page].Head).ToList());

            // From the end, since a number that stood alone takes a word out of its line.
            foreach (var found in run.AsEnumerable().Reverse())
            {
                var mark = marks[found.Mark];
                var line = text[mark.Line];
                if (mark.IsChapter && found.Verse > 1)
                {
                    (line.Holds, line.Flow.Words[0].Verse) = (found.Chapter, found.Verse);
                    continue;
                }
                if (mark.IsChapter)
                {
                    line.Starts = found.Chapter;
                    continue;
                }
                line.Holds = found.Chapter;
                if (found.Verse == 1)
                {
                    line.Starts = found.Chapter;
                }
                var words = line.Flow.Words;
                if (mark.Rest.Length > 0)
                {
                    (words[mark.Word].Text, words[mark.Word].Lead, words[mark.Word].Verse) = (mark.Rest, "", found.Verse);
                }
                else if (mark.Word == 0)
                {
                    // Out in the margin, it is no part of where the poem's line starts.
                    var placed = line.Flow.Placed;
                    var rest = new FlowLine(placed with { Line = placed.Line with { Words = placed.Line.Words.Skip(1).ToList() } }, line.Page, line.Flow.Leading);
                    for (var w = 0; w < rest.Words.Count; w++)
                    {
                        (rest.Words[w].Text, rest.Words[w].Lead, rest.Words[w].Verse) = (words[w + 1].Text, words[w + 1].Lead, words[w + 1].Verse);
                    }
                    rest.Words[0].Verse = found.Verse;
                    line.Flow = rest;
                }
                else if (mark.Word + 1 < words.Count)
                {
                    words[mark.Word + 1].Verse = found.Verse;
                    words.RemoveAt(mark.Word);
                }
            }

            // The raised letters that point to the references have done their work: those stand beside their verse.
            foreach (var word in text.SelectMany(line => line.Flow.Words))
            {
                word.Lead = "";
                word.Trail = word.Trail.Any(char.IsAsciiDigit) || word.Trail == $"{LineReader.Unread}" ? word.Trail : "";
            }
            DoubtMissing(run, marks);
        }

        // The verses that must stand between two found ones, on pages that were taken.
        private void DoubtMissing(List<FoundVerse> run, List<VerseMark> marks)
        {
            var verses = VerseRun.Verses(book).ToList();
            var places = verses.Select((verse, i) => (verse, i)).ToDictionary(item => (item.verse.Chapter, item.verse.Verse), item => item.i);
            for (var i = 1; i < run.Count; i++)
            {
                var (from, to) = (places[(run[i - 1].Chapter, run[i - 1].Verse)], places[(run[i].Chapter, run[i].Verse)]);
                var (first, last) = (marks[run[i - 1].Mark].Line, marks[run[i].Mark].Line);
                if (to - from - 1 > MostMissing || of.ToList().IndexOf(text[last].Page) - of.ToList().IndexOf(text[first].Page) > 2)
                {
                    continue;
                }
                var here = text.Skip(first).Take(last - first + 1).Select(line => line.Page).Distinct().ToList();
                foreach (var verse in verses.Skip(from + 1).Take(to - from - 1).Where(verse => !verse.MayBeMissing))
                {
                    doubts.Add(new PageDoubt(here[0], DoubtKind.VerseWithoutPlace, $"{verse.Verse}", $"{BibleCanon.Books[book].Chapter(verse.Chapter)}:{verse.Verse}", default, here));
                }
            }
        }

        private void FindHeadings()
        {
            for (var i = text.Count - 1; i >= 0; i--)
            {
                var (line, next) = (text[i], i + 1 < text.Count ? text[i + 1] : null);
                var placed = line.Flow.Placed;
                var words = line.Flow.Words;
                if (words.Count == 0 || IsPsalmTitle(line) || words.Exists(word => word.Verse is not null) || line.Line.Beside || line.Indent > Indented && !placed.Centered)
                {
                    continue;
                }
                var said = line.Flow.Text;
                var apart = placed.Above == 0 || placed.Above > line.Flow.Leading * 1.25;
                var opens = next is null || next.IsHeading || IsPsalmTitle(next) || next.Line.Chapter is not null || next.Starts > 0 || next.Indent > Indented || next.Flow.Words.Exists(word => word.Verse is not null);
                line.IsHeading = apart && opens && said.Length > 3 && said[^1] is not ('.' or ',' or ';' or ':' or '-' or '”' or '’')
                    && (placed.Slack > line.Flow.Size || next?.Line.Chapter is not null) && char.IsUpper(said.FirstOrDefault(char.IsLetter))
                    && words.Where(word => word.Text.Count(char.IsLetter) > 4).All(word => char.IsUpper(word.Text.First(char.IsLetter)));
            }
        }

        // Every line's chapter: the one whose verse was last seen. A heading over a chapter's big number belongs to the
        // chapter it opens, and a chapter whose own opening couldn't be read starts at the last heading before its verses.
        private void SetChapters()
        {
            var first = text.FindIndex(line => line.Starts > 0 || line.Holds > 0);
            var known = seen[of.First(page => seen[page].Scripture)].Head?.Chapter ?? 1;
            var chapter = first < 0 ? known : text[first].Starts > 0 && text.Take(first).Any(line => !line.IsHeading) ? Math.Max(1, text[first].Starts - 1) : Math.Max(text[first].Starts, text[first].Holds);
            var last = 0;
            for (var i = 0; i < text.Count; i++)
            {
                var line = text[i];
                var opens = line.Starts > 0 ? line.Starts : line.Holds;
                if (opens > chapter || line.Starts > 0)
                {
                    var from = i;
                    if (line.Starts == 0 && text.FindLastIndex(i, i - last, over => over.IsHeading) is >= 0 and var heading)
                    {
                        from = heading;
                    }
                    while (from > 0 && (text[from - 1].IsHeading || IsPsalmTitle(text[from - 1])))
                    {
                        from--;
                    }
                    for (var over = from; over < i; over++)
                    {
                        text[over].Chapter = opens;
                    }
                    chapter = opens;
                }
                last = line.Holds > 0 || line.Starts > 0 ? i : last;
                line.Chapter = chapter;
            }
        }

        // What each line is: prose fills its column, a poem's lines stop where they like and are set in, and the end of one
        // that didn't fit is set in further.
        private void Shape()
        {
            var usual = LineReader.Median(text.Zip(text.Skip(1), (line, next) => (line, next)).Where(pair =>
                pair.line.Indent is > Indented and < WidestIndent && pair.next.Indent < Indented && !pair.line.IsHeading && pair.line.Flow.Placed.Slack < pair.line.Body * 2.5).Select(pair => pair.line.Indent));
            usual = usual > 0 ? usual : UsualIndent;

            var turned = TurnedOver();
            HeldLine? before = null;
            HeldLine? stem = null;
            for (var i = 0; i < text.Count; i++)
            {
                var line = text[i];
                if (line.IsHeading)
                {
                    before = stem = null;
                    continue;
                }
                var after = text.Skip(i + 1).FirstOrDefault(next => !next.Line.Beside);
                var next = i + 1 < text.Count ? text[i + 1] : null;
                var steps = Math.Abs(line.Indent - usual) < 0.4;
                // A line at the margin alone among indented ones is a poem's.
                var alone = line.Indent < Indented && before?.Flow.Shape?.Kind != BlockKind.Paragraph && next is not null && !next.IsHeading && !next.Line.Beside && next.Indent > Indented
                    && !(Math.Abs(next.Indent - usual) < 0.4 && i + 2 < text.Count && text[i + 2].Indent < Indented && !HasRoom(next, text[i + 2]));
                var prose = line.Line.Beside ? after is null || after.Indent < Indented
                    : line.Indent < Indented && !alone
                    || steps && next is not null && next.Indent < Indented && next.Line.Chapter is null && !HasRoom(line, next)
                    || line.Indent < UsualIndent && next is not null && Math.Abs(next.Indent - line.Indent) < 0.35 && next.Line.Chapter is null && !HasRoom(line, next)
                    || line.Indent < UsualIndent && before is { Flow.Shape.Kind: BlockKind.Paragraph } && Math.Abs(line.Indent - before.Indent) < 0.35 && !HasRoom(before, line)
                    || line.Indent < UsualIndent && before is { Flow.Shape.Kind: BlockKind.Paragraph } && next is not null && next.Indent < Indented && !HasRoom(before, line) && !HasRoom(line, next)
                    || steps && before?.Flow.Shape?.Kind == BlockKind.Paragraph && ParagraphBuilder.Finished(before.Flow.Text) && (next is null || next.IsHeading || Math.Abs(next.Indent - usual) < 0.4);
                var white = line.Flow.Placed.Above > line.Flow.Leading * Stanza;
                var title = IsPsalmTitle(line);
                if (prose || title)
                {
                    var starts = before?.Flow.Shape?.Kind != BlockKind.Paragraph || line.Starts > 0 || white || (!line.Line.Beside && line.Indent > Indented && !(before.Indent > Indented && Math.Abs(before.Indent - line.Indent) < 0.35)) || title != IsPsalmTitle(before);
                    line.Flow.Shape = new LineShape(BlockKind.Paragraph, starts);
                    (before, stem) = (line, null);
                    continue;
                }

                var goesOn = stem is not null && before is not null && !white && line.Starts == 0 && line.Flow.Words[0].Verse is null
                    && (turned is { } deep ? line.Indent > deep : line.Indent - stem.Indent > 0.5 && !HasRoom(before, line));
                line.Flow.Shape = new LineShape(BlockKind.Poem, stem is null || white || line.Starts > 0, goesOn);
                stem = goesOn ? stem : line;
                before = line;
            }
        }

        // How far in a poem's turned-over ends stand, when the book sets them deeper than any line of its own: past the
        // clearest white between its two depths. Null when it has only one.
        private double? TurnedOver()
        {
            var deep = text.Zip(text.Skip(1), (over, line) => (line, Full: !HasRoom(over, line))).Where(item => item.line is { IsHeading: false, Line.Beside: false } && item.line.Indent is > WidestIndent and < 9).ToList();
            double? best = null;
            var fewest = int.MaxValue;
            for (var at = 3.0; at < 7; at += 0.25)
            {
                var (near, past) = (deep.Count(item => Math.Abs(item.line.Indent - at) < 0.5), deep.Where(item => item.line.Indent > at).ToList());
                if (past.Count * 10 >= deep.Count && (deep.Count - past.Count) * 10 >= deep.Count && past.Count > 0 && past.Count < deep.Count && near < fewest && near * 10 <= deep.Count && past.Count(item => item.Full) * 10 >= past.Count * 6)
                {
                    (best, fewest) = (at, near);
                }
            }
            return best;
        }

        // Whether the next line's first word would have fitted at the end of this one.
        private static bool HasRoom(HeldLine line, HeldLine next) =>
            line.Flow.Placed.Slack > next.Flow.Placed.Line.Words[0].Box.Width + line.Body * 0.6;

        // "A Song of Ascents. Of David.", set in small capitals.
        private bool IsPsalmTitle(HeldLine? line)
        {
            if (line is null || BibleCanon.Books[book].Verses.Count != 150)
            {
                return false;
            }
            var letters = line.Flow.Text.Where(char.IsLetter).ToList();
            return letters.Count > 5 && letters.Count(char.IsUpper) > letters.Count * 0.75 && line.Flow.Size < body * 0.9;
        }

        private List<BookBlock> Blocks(List<HeldLine> lines, ParagraphBuilder builder)
        {
            var blocks = new List<BookBlock>();
            var run = new List<FlowLine>();
            foreach (var line in lines)
            {
                if (line.IsHeading)
                {
                    blocks.AddRange(builder.Build(run));
                    run.Clear();
                    blocks.Add(new BookBlock(BlockKind.Section, builder.Heading(line.Flow), line.Page));
                    continue;
                }
                run.Add(line.Flow);
            }
            blocks.AddRange(builder.Build(run));
            return blocks;
        }

        // "¹Or strike it ²Or for two winters": the notes run on in one line, counted afresh on every page.
        private List<HeldNote> TranslatorsNotes(out List<HeldNote> placeless)
        {
            var all = new List<HeldNote>();
            placeless = [];
            foreach (var (page, cut) in zones)
            {
                var notes = new List<HeldNote>();
                foreach (var line in cut.Translators)
                {
                    var from = 0;
                    void Close(int to)
                    {
                        if (to > from && notes.Count > 0)
                        {
                            var part = line with { Words = line.Words.Skip(from).Take(to - from).ToList() };
                            notes[^1].Lines.Add(new FlowLine(new PlacedLine(part, part.Box.Left, part.Box.Right, 0, 0), page, cut.Leading) { Shape = new LineShape(BlockKind.Paragraph, false) });
                        }
                        from = to;
                    }

                    for (var w = 0; w < line.Words.Count; w++)
                    {
                        if (OpensNote(line, w, notes.Count == 0) is not { } mark)
                        {
                            continue;
                        }
                        Close(w);
                        notes.Add(new HeldNote($"{name}n{all.Count + notes.Count + 1}", mark, page, []));
                        from = line.Words[w].Text.All(char.IsAsciiDigit) ? w + 1 : w;
                    }
                    Close(line.Words.Count);
                }
                notes = NoteMatcher.Numbered(notes.Where(note => note.Lines.Count > 0).ToList());
                foreach (var word in notes.SelectMany(note => note.Lines).SelectMany(line => line.Words))
                {
                    word.Text = OpeningFigure().Replace(word.Text, "$1");
                    (word.Lead, word.Trail) = ("", "");
                }
                all.AddRange(notes);
                placeless.AddRange(NoteMatcher.Match(text.Where(line => line.Page == page).SelectMany(line => line.Flow.Words).ToList(), notes));
            }
            // What is still beside a word is no note's.
            foreach (var word in text.SelectMany(line => line.Flow.Words))
            {
                word.Trail = "";
            }
            return all;
        }

        private static string? OpensNote(ReadLine line, int at, bool first)
        {
            var word = line.Words[at];
            bool Opens(string said) => said.FirstOrDefault(char.IsLetter) is var letter && char.IsUpper(letter);
            if (word.Lead.Length > 0 && (Opens(word.Text) || first))
            {
                return word.Lead.All(char.IsAsciiDigit) ? word.Lead : $"{LineReader.Unread}";
            }
            if (OpeningFigure().Match(word.Text) is { Success: true })
            {
                return char.IsAsciiDigit(word.Text[0]) ? $"{word.Text[0]}" : $"{LineReader.Unread}";
            }
            if (word.Text.Length == 1 && char.IsAsciiDigit(word.Text[0]) && at + 1 < line.Words.Count && Opens(line.Words[at + 1].Text))
            {
                return word.Text;
            }
            return first ? $"{LineReader.Unread}" : null;
        }

        // The study notes in order, a long one going on from page to page past whatever stands between.
        private List<HeldStudy> StudyNotes()
        {
            var notes = new List<HeldStudy>();
            var starts = false;
            foreach (var (page, cut) in zones)
            {
                var here = text.Where(line => line.Page == page).Select(line => line.Chapter).DefaultIfEmpty(1).ToList();
                foreach (var placed in cut.Study.Lines)
                {
                    var line = placed;
                    if (BibleZones.OpensStudyNote(line.Line) && BibleZones.NotePlace().Match(line.Line.Words[0].Lead + line.Line.Words[0].Text) is var place
                        && int.Parse(place.Groups[1].Value) is var chapter && int.Parse(place.Groups[2].Value) is var verse && BibleCanon.Has(book, chapter, verse)
                        && chapter >= here.Min() - 1 && chapter <= here.Max() + 1 && (notes.Count == 0 || chapter > notes[^1].Chapter || (chapter == notes[^1].Chapter && verse >= notes[^1].Verse)))
                    {
                        notes.Add(new HeldStudy(chapter, verse, place.Value.TrimEnd('.', ',', ':', ';').Replace('-', '–').Replace('~', '–').Replace('—', '–')));
                        line = placed with { Line = placed.Line with { Words = placed.Line.Words.Skip(1).ToList() } };
                        starts = true;
                    }
                    else if (notes.Count == 0)
                    {
                        notes.Add(new HeldStudy(here[0], 0, ""));
                    }
                    var before = notes[^1].Lines.LastOrDefault();
                    var flow = new FlowLine(line, page, cut.Study.Leading);
                    flow.Shape = new LineShape(BlockKind.Paragraph, !starts && placed.Indent > placed.Line.Size * Indented && placed.Indent < placed.Line.Size * 4 && before is not null && ParagraphBuilder.Finished(before.Text));
                    foreach (var word in flow.Words)
                    {
                        // Nothing cites a note here, so a figure that looked raised is the word's own.
                        word.Text = $"{Own(word.Lead)}{word.Text}{Own(word.Trail)}";
                        (word.Lead, word.Trail) = ("", "");
                    }
                    notes[^1].Lines.Add(flow);
                    starts = false;
                }
            }
            return notes;
        }

        private static string Own(string mark) => mark == $"{LineReader.Unread}" ? "" : mark;

        // The reference column: "22" and a raised letter open a verse's, and a line set in goes on with it.
        private List<(int Chapter, int Verse, string Text)> References()
        {
            var found = new List<(int Chapter, int Verse, StringBuilder Text)>();
            foreach (var (page, cut) in zones)
            {
                var here = text.Where(line => line.Page == page).ToList();
                if (here.Count == 0)
                {
                    continue;
                }
                // The chapter and verse the page opens in, and those it ends in.
                var chapter = here[0].Chapter;
                var (final, ends) = (here[^1].Chapter, here.SelectMany(line => line.Flow.Words.Select(word => (line.Chapter, word.Verse))).LastOrDefault(word => word.Verse is not null).Verse ?? int.MaxValue);
                var last = 0;
                var open = false;
                foreach (var line in cut.References)
                {
                    if (BibleZones.ChapterHeading().Match(line.Text) is { Success: true } heading && int.Parse(heading.Groups[1].Value) is var named && named >= chapter && named <= final)
                    {
                        (chapter, last, open) = (named, 0, false);
                        continue;
                    }
                    var words = line.Words.Select(word => (word.Lead, word.Text, word.Trail)).ToList();
                    var first = words[0].Lead.Any(char.IsAsciiDigit) ? words[0].Lead + words[0].Text : words[0].Text;
                    if (ReferenceOpens().Match(first) is { Success: true } opens && int.Parse(opens.Groups[1].Value) is var verse
                        && verse >= last && BibleCanon.Has(book, chapter, verse) && (chapter < final || verse <= ends))
                    {
                        if (found.Count == 0 || found[^1].Chapter != chapter || found[^1].Verse != verse)
                        {
                            found.Add((chapter, verse, new StringBuilder()));
                        }
                        (last, open) = (verse, true);
                        words[0] = ("", opens.Groups[2].Value, words[0].Trail);
                    }
                    if (!open)
                    {
                        continue;
                    }
                    foreach (var word in words)
                    {
                        var said = LeadingLetter().Replace((word.Lead.All(char.IsAsciiDigit) ? word.Lead : "") + word.Text + (word.Trail.All(char.IsAsciiDigit) ? word.Trail : ""), "$1");
                        if (said.Length > 0)
                        {
                            found[^1].Text.Append(found[^1].Text.Length > 0 ? " " : "").Append(said);
                        }
                    }
                }
            }
            return found.Where(reference => reference.Text.Length > 0).Select(reference => (reference.Chapter, reference.Verse, reference.Text.ToString())).ToList();
        }

        // A note's figure read flat against its first word, or a sign in its place.
        [GeneratedRegex(@"^[\d'‘’*°>«“]([A-Z].*)$")]
        private static partial Regex OpeningFigure();

        // A verse's number runs straight into its raised letter; one with a stop or a colon after it is part of a reference.
        [GeneratedRegex(@"^(\d{1,3})(?:[a-z*°'‘’«»¢<>=-](?![a-z]{2})|[a-z](?=(?:ver|vv|ch|chs|cf)\.)|(?=[\[({\p{Lu}])|(?=[a-z]{2,}))(.*)$")]
        private static partial Regex ReferenceOpens();

        [GeneratedRegex(@"^[a-z*°'‘’«»¢<>=]([\[({\d\p{Lu}].*)$")]
        private static partial Regex LeadingLetter();
    }
}
