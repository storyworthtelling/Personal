using System.Text.RegularExpressions;

namespace Codex.Domain.Books;

/// <summary>
/// Turns the pages of a printed book back into its text, on the phone and at no cost (owner's ruling, Dec 2026): chapters,
/// paragraphs, and every note tied to the mark that cites it. What it can't settle it lists, and only that goes further.
/// </summary>
public static partial class BookMaker
{
    private const double UnsureWord = 0.5;
    private const int AroundWord = 4;
    private const int PagesAtOnce = 40;
    private const int MostToLookOn = 5;

    /// <summary>The chapter of notes nobody could place.</summary>
    public const string NotesAtBack = "Notes";

    private const string Raised = "⁰¹²³⁴⁵⁶⁷⁸⁹";

    /// <param name="asItIs">Whether this is the last word: what is still in doubt goes in as a picture of itself.</param>
    public static ScannedBook Make(IReadOnlyList<ReadPage> pages, bool asItIs = false) =>
        BookParts.Of(pages).Whole(asItIs);

    /// <summary>A book that isn't a Bible, or the pages of one that aren't its text.</summary>
    internal static ScannedBook Ordinary(IReadOnlyList<ReadPage> pages, bool asItIs)
    {
        // Every rule looks at the whole book at once, so pages that are read as they are asked for are read once here.
        pages = pages.ToList();
        var book = PageLabeller.Label(pages);
        var blank = Blank(book);
        if (asItIs)
        {
            book = book with
            {
                Pages = book.Pages.Select(page => blank.Contains(page.Index) ? page with { Pictures = [new Box(0, 0, pages[page.Index].Width, pages[page.Index].Height)] } : page).ToList(),
            };
        }
        return Make(book, blank, asItIs);
    }

    // Pages with nothing on them that nobody has said are blank.
    private static HashSet<int> Blank(LabelledBook book) =>
        book.Pages.Where(page => !page.KnownBlank && page.Pictures.Count == 0 && page.Lines.Sum(line => line.Text.Length) < 3).Select(page => page.Index).ToHashSet();

    private static ScannedBook Make(LabelledBook book, HashSet<int> blank, bool asItIs)
    {
        var vocabulary = new Vocabulary(book.Pages.SelectMany(page => page.Lines));
        var builder = new ParagraphBuilder(vocabulary, book.BodySize);
        var chapters = Gather(book);
        var endnotes = TakeEndnotes(chapters);
        var footnotes = Footnotes(chapters);

        var placeless = new List<HeldNote>();
        foreach (var run in footnotes.GroupBy(note => note.Page / PagesAtOnce))
        {
            var (first, last) = (run.First().Page - 1, run.Last().Page);
            var words = chapters.SelectMany(chapter => chapter.Text).Where(line => line.Page >= first && line.Page <= last)
                .SelectMany(line => line.Words.Select(word => (Word: word, line.Page))).ToList();
            placeless.AddRange(NoteMatcher.Match(words.Select(word => word.Word).ToList(), run.ToList(), words.Select(word => word.Page).ToList()));
        }
        placeless.AddRange(MatchEndnotes(chapters, endnotes));

        var cites = chapters.SelectMany(chapter => chapter.Text).SelectMany(line => line.Words.Where(word => word.NoteId is not null).Select(word => (Note: word.NoteId!, line.Page)))
            .GroupBy(cite => cite.Note).ToDictionary(cite => cite.Key, cite => cite.First().Page);
        var doubts = placeless.Select(note => new PageDoubt(note.Page, DoubtKind.NoteWithoutPlace, note.Mark, note.Opening, note.Lines[0].Words[0].Read.Box,
            endnotes.FindIndex(held => held.Note.Id == note.Id) is >= 0 and var at ? EndnotePages(endnotes, at, cites, chapters)
                : footnotes.First(held => held.Page == note.Page) == note && note.Page > 0 ? [note.Page - 1, note.Page] : [note.Page])).ToList();
        var notes = footnotes.Concat(endnotes.Select(note => note.Note)).ToDictionary(note => note.Id);
        var awaited = Awaited(chapters, footnotes, endnotes, placeless);
        var made = new List<BookChapter>();
        foreach (var chapter in chapters)
        {
            doubts.AddRange(LooseMarks(chapter, awaited));
            foreach (var (word, doubt) in UnsureWords(chapter, vocabulary).ToList())
            {
                word.Cut = asItIs;
                doubts.Add(doubt);
            }
            var blocks = Blocks(chapter, builder);
            var cited = blocks.SelectMany(block => block.Pieces).Where(piece => piece.Kind == PieceOfText.Note)
                .Select(piece => notes[piece.Value]).Select(note => new BookNote(note.Id, note.Mark, builder.Build(note.Lines), note.Page)).ToList();
            var (number, title) = NameOf(chapter.Heading);
            made.Add(new BookChapter(number, title, blocks, cited));
        }

        // A note nobody can place stays at the back of the book, where it can still be read.
        if (placeless.Count > 0)
        {
            made.Add(new BookChapter("", NotesAtBack, placeless.SelectMany(note => WithMark(note, builder.Build(note.Lines))).ToList(), []));
        }

        doubts.AddRange(blank.Select(page => new PageDoubt(page, DoubtKind.Blank, "", "", default, [page])));
        return new ScannedBook(made, doubts.OrderBy(doubt => doubt.Page).ToList());
    }

    private sealed record FlowItem(LineRole Role, int Page, FlowLine? Line, string Mark = "", Box? Picture = null);

    private sealed class HeldChapter
    {
        public List<string> Heading { get; } = [];

        public List<FlowItem> Items { get; } = [];

        public IEnumerable<FlowLine> Text => Items.Where(item => item.Role is LineRole.Body or LineRole.Section && item.Line is not null).Select(item => item.Line!);
    }

    /// <param name="Chapter">The chapter its heading names, or null when nothing does.</param>
    /// <param name="Set">Which run of numbers it is in, counting from 0 each time they start again.</param>
    private sealed record Endnote(HeldNote Note, HeldChapter? Chapter, int Set);

    private static List<HeldChapter> Gather(LabelledBook book)
    {
        var chapters = new List<HeldChapter> { new() };
        var naming = false;
        foreach (var page in book.Pages)
        {
            var pictures = new Queue<Box>(page.Pictures.OrderBy(picture => picture.Top));
            foreach (var line in page.Lines.Where(line => line.Role is not (LineRole.Furniture or LineRole.Contents)))
            {
                if (line.Role == LineRole.Chapter)
                {
                    if (!naming)
                    {
                        chapters.Add(new HeldChapter());
                    }
                    chapters[^1].Heading.Add(line.Text);
                    naming = true;
                    continue;
                }

                naming = false;
                while (line.Role != LineRole.Note && pictures.TryPeek(out var next) && next.Top < line.Placed.Line.Box.Top)
                {
                    chapters[^1].Items.Add(new FlowItem(LineRole.Body, page.Index, null, "", pictures.Dequeue()));
                }
                chapters[^1].Items.Add(new FlowItem(line.Role, page.Index, new FlowLine(WithoutFalseMarks(line, book.BodySize), page.Index, page.Leading), line.Mark));
            }
            chapters[^1].Items.AddRange(pictures.Select(picture => new FlowItem(LineRole.Body, page.Index, null, "", picture)));
        }
        return chapters.Where(chapter => chapter.Heading.Count > 0 || chapter.Items.Count > 0).ToList();
    }

    // A line read far larger than the text around it was read badly, and what it takes for raised marks aren't. And a mark
    // that opens a paragraph cites nothing: it is the quotation mark the reader left out.
    private static PlacedLine WithoutFalseMarks(LabelledLine line, double body)
    {
        var (placed, words) = (line.Placed, line.Placed.Line.Words);
        if (line.Role != LineRole.Body)
        {
            return placed;
        }
        if (placed.Line.Size >= body * 1.25)
        {
            return placed with { Line = placed.Line with { Words = words.Select(word => word with { Lead = Unread(word.Lead), Trail = Unread(word.Trail) }).ToList() } };
        }
        if (words[0].Lead == $"{LineReader.Unread}" && placed.Indent > placed.Line.Size * 1.1)
        {
            var opening = words[0].Text.StartsWith('“') ? "" : "“";
            return placed with { Line = placed.Line with { Words = [words[0] with { Lead = "", Text = opening + words[0].Text }, .. words.Skip(1)] } };
        }
        return placed;
    }

    private static string Unread(string mark) => mark.Replace($"{LineReader.Unread}", "");

    private static List<HeldNote> Footnotes(List<HeldChapter> chapters)
    {
        var sets = new List<List<HeldNote>>();
        var count = 0;
        foreach (var chapter in chapters)
        {
            var notes = new List<HeldNote>();
            foreach (var item in chapter.Items.Where(item => item.Role == LineRole.Note))
            {
                // A chapter's first note with no mark read is still a note, unless it goes on from the last chapter's.
                var goesOn = notes.Count > 0 || (sets.Count > 0 && !ParagraphBuilder.Finished(sets[^1][^1].Lines[^1].Text));
                if (item.Mark.Length > 0 || !goesOn)
                {
                    notes.Add(new HeldNote($"n{++count}", item.Mark.Length > 0 ? item.Mark : $"{LineReader.Unread}", item.Page, []));
                }
                (notes.Count > 0 ? notes : sets[^1])[^1].Lines.Add(item.Line!);
            }
            if (notes.Count > 0)
            {
                sets.Add(notes);
            }
        }

        // Whether the numbers start again with each chapter, going by the chapters whose numbers could be read.
        var firsts = sets.Skip(1).Select(set => set.FindIndex(note => int.TryParse(note.Mark, out _)) is var at and >= 0 ? int.Parse(set[at].Mark) - at : 0).Where(first => first != 0).ToList();
        var again = firsts.Count(first => first <= 1) * 2 >= firsts.Count;
        var numbered = new List<HeldNote>();
        foreach (var set in sets)
        {
            numbered.AddRange(NoteMatcher.Numbered(set, numbered.Count > 0 && int.TryParse(numbered[^1].Mark, out var last) ? last : 0, again));
        }
        return numbered;
    }

    // The notes printed at the back, each under the heading of the chapter it belongs to where the book gives one.
    private static List<Endnote> TakeEndnotes(List<HeldChapter> chapters)
    {
        var notes = new List<Endnote>();
        for (var i = 1; i < chapters.Count; i++)
        {
            if (!NotesTitle().IsMatch(string.Join(' ', chapters[i].Heading)))
            {
                continue;
            }

            HeldChapter? about = null;
            var (last, set) = ("", 0);
            while (i < chapters.Count)
            {
                var taken = chapters[i];
                if (!NotesTitle().IsMatch(string.Join(' ', taken.Heading)))
                {
                    about = Named(chapters, i, string.Join(' ', taken.Heading));
                    if (about is null)
                    {
                        break;
                    }
                    last = "";
                }
                foreach (var item in taken.Items.Where(item => item.Line is not null))
                {
                    var line = item.Line!;
                    // "1. The Long Freeze" over the notes looks just like note 1.
                    if (Named(chapters, i, $"{item.Mark} {line.Text}".Trim()) is { } named)
                    {
                        (about, last) = (named, "");
                        continue;
                    }

                    (string Mark, ReadLine Line)? read = item.Mark.Length > 0 ? (item.Mark, line.Placed.Line)
                        : item.Role == LineRole.Note ? null : NoteMark.Read(line.Placed.Line, last);
                    if (read is { } opened)
                    {
                        set += notes.Count > 0 && int.TryParse(opened.Mark, out var number) && int.TryParse(last.Length > 0 ? last : "9999", out var before) && number < before ? 1 : 0;
                        last = opened.Mark;
                        notes.Add(new Endnote(new HeldNote($"e{notes.Count + 1}", opened.Mark, item.Page, []), about, set));
                        line = new FlowLine(line.Placed with { Line = opened.Line }, line.Page, line.Leading);
                    }
                    if (notes.Count > 0)
                    {
                        notes[^1].Note.Lines.Add(line);
                    }
                }
                chapters.RemoveAt(i);
            }
        }
        // Each chapter's notes are counted on their own, or one that starts again at 1 would look like a slip.
        return notes.GroupBy(note => (note.Chapter, note.Set)).SelectMany(run =>
            NoteMatcher.Numbered(run.Select(note => note.Note).ToList()).Zip(run, (counted, note) => note with { Note = counted })).ToList();
    }

    // The chapter a line of the notes names, by its number or its title.
    private static HeldChapter? Named(List<HeldChapter> chapters, int before, string text)
    {
        var folded = Folded(text);
        if (folded.Length == 0)
        {
            return null;
        }
        return chapters.Take(before).FirstOrDefault(chapter =>
        {
            var (number, title) = NameOf(chapter.Heading);
            var names = new[] { number, title, $"{number} {title}", $"chapter {number}", $"chapter {number} {title}" };
            return chapter.Heading.Count > 0 && names.Any(name => Folded(name) is { Length: > 0 } held && held == folded && (held.Any(char.IsLetter) || !int.TryParse(text, out _)));
        });
    }

    private static List<HeldNote> MatchEndnotes(List<HeldChapter> chapters, List<Endnote> endnotes)
    {
        var placeless = new List<HeldNote>();
        List<FlowWord> WordsOf(IEnumerable<HeldChapter> held) => held.SelectMany(chapter => chapter.Text).SelectMany(line => line.Words).ToList();
        foreach (var chapter in endnotes.Where(note => note.Chapter is not null).GroupBy(note => note.Chapter!))
        {
            placeless.AddRange(NoteMatcher.Match(WordsOf([chapter.Key]), chapter.Select(note => note.Note).ToList()));
        }

        // With no headings, a run of numbers that starts again belongs to the next chapter that has any marks.
        var sets = endnotes.Where(note => note.Chapter is null).GroupBy(note => note.Set).Select(set => set.Select(note => note.Note).ToList()).ToList();
        if (sets.Count == 1)
        {
            placeless.AddRange(NoteMatcher.Match(WordsOf(chapters), sets[0]));
        }
        else
        {
            var marked = chapters.Where(chapter => WordsOf([chapter]).Any(word => word.NoteId is null && NoteMatcher.MarkOf(word).Length > 0)).ToList();
            for (var i = 0; i < sets.Count; i++)
            {
                placeless.AddRange(i < marked.Count ? NoteMatcher.Match(WordsOf([marked[i]]), sets[i]) : sets[i]);
            }
        }
        return placeless;
    }

    // An endnote is cited somewhere between the notes on either side of it.
    private static List<int> EndnotePages(List<Endnote> endnotes, int at, Dictionary<string, int> cites, List<HeldChapter> chapters)
    {
        var note = endnotes[at];
        var run = endnotes.Where(held => held.Chapter == note.Chapter && held.Set == note.Set).ToList();
        var here = run.IndexOf(note);
        var pages = (note.Chapter is { } chapter ? chapter.Text : chapters.SelectMany(held => held.Text)).Select(line => line.Page).DefaultIfEmpty(0).ToList();
        int? Cited(IEnumerable<Endnote> held) => held.Select(other => cites.TryGetValue(other.Note.Id, out var page) ? page : (int?)null).FirstOrDefault(page => page is not null);
        var first = Cited(run.Take(here).Reverse()) ?? pages.Min();
        var last = Cited(run.Skip(here + 1)) ?? pages.Max();
        return last >= first && last - first < MostToLookOn ? [.. Enumerable.Range(first, last - first + 1)] : [];
    }

    /// <summary>A mark left beside a word once every note has its place.</summary>
    private sealed record LooseMark(FlowLine Line, int At)
    {
        public FlowWord Word => Line.Words[At];

        public string Read => NoteMatcher.MarkOf(Word);

        public int? Number => int.TryParse(Read.Replace($"{LineReader.Unread}", ""), out var number) ? number : null;
    }

    // Marks left standing with no note. One is a doubt only when a note is missing for it; the rest are the verse numbers of
    // a passage, which are raised just as a note's are, and specks.
    private static List<PageDoubt> LooseMarks(HeldChapter chapter, Func<LooseMark, bool> awaited)
    {
        var doubts = new List<PageDoubt>();
        var loose = chapter.Text.SelectMany(line => Enumerable.Range(0, line.Words.Count).Select(i => new LooseMark(line, i))).Where(mark => mark.Read.Length > 0).ToList();
        var verses = Verses(loose);
        var opens = new Dictionary<FlowWord, string>();
        foreach (var mark in loose)
        {
            var word = mark.Word;
            var read = mark.Read;
            if (verses.TryGetValue(word, out var verse))
            {
                // It opens the word after it, whichever it was read against.
                var after = word.Lead.Length == 0 && mark.At + 1 < mark.Line.Words.Count ? mark.Line.Words[mark.At + 1] : null;
                (word.Lead, word.Trail) = (after is null ? verse : "", "");
                if (after is { Lead.Length: 0 })
                {
                    opens[after] = verse;
                }
            }
            else if (!read.Any(char.IsLetter) && word.Text.Any(char.IsLetter))
            {
                if (awaited(mark))
                {
                    doubts.Add(new PageDoubt(mark.Line.Page, DoubtKind.PlaceWithoutNote, read, Around(mark.Line, mark.At), word.Read.Box, [mark.Line.Page]));
                }
                else
                {
                    (word.Lead, word.Trail) = (Figures(word.Lead), Figures(word.Trail));
                }
            }
        }

        foreach (var (word, verse) in opens)
        {
            word.Lead = verse;
        }
        foreach (var word in chapter.Text.SelectMany(line => line.Words))
        {
            var mark = NoteMatcher.MarkOf(word);
            // Beside a figure, a figure is one more of its own: "9:1" with its 1 read a little high.
            string Own(string beside) => word.Text.Any(char.IsLetter) ? Shown(beside, mark) : Figures(beside);
            word.Text = Own(word.Lead) + word.Text + Own(word.Trail);
            (word.Lead, word.Trail) = ("", "");
        }
        return doubts;
    }

    private static string Figures(string mark) => string.Concat(mark.Where(char.IsAsciiDigit));

    // What to print for the marks that stand in a passage of scripture. Its verse numbers go up by one, so three that do
    // say what the ones between them are, and what breaks the count was misread and is left out.
    private static Dictionary<FlowWord, string> Verses(List<LooseMark> loose)
    {
        // Where a word ends with a mark and the next begins with one, the two are one.
        var run = new List<List<LooseMark>>();
        foreach (var mark in loose)
        {
            if (run.Count > 0 && run[^1][^1] is var last && last.Line == mark.Line && last.At == mark.At - 1 && mark.Word.Lead.Length > 0)
            {
                run[^1].Add(mark);
            }
            else
            {
                run.Add([mark]);
            }
        }

        var said = new Dictionary<FlowWord, string>();
        for (var from = 0; from < run.Count;)
        {
            var to = from + 1;
            while (to < run.Count && run[to][0].Line.Page - run[to - 1][0].Line.Page <= 1)
            {
                to++;
            }
            var passage = run[from..to];
            from = to;
            var read = passage.Select(marks => marks.Select(mark => mark.Number).FirstOrDefault(number => number is not null)).ToList();
            // 24 is often read as 4, which still bears out a 28 four marks on.
            bool Bears(int count, int at) => read[at] is { } number && (at + count == number || (at + count > 9 && $"{at + count}".EndsWith($"{number}", StringComparison.Ordinal)));
            var bearing = read.Select((number, i) => number - i).Where(count => count is not null).Select(count => count!.Value).Distinct()
                .Select(count => (Count: count, At: Enumerable.Range(0, read.Count).Where(i => Bears(count, i)).ToList())).Where(counted => counted.At.Count >= CountedOn || counted.At.Count(i => read[i] == counted.Count + i && read[i] > 9) > 1).ToList();
            // A verse's number stands against the word it opens. Marks that mostly follow a word cite notes that weren't scanned.
            if (bearing.Count == 0 || passage.Count(marks => marks[^1].Word.Lead.Length > 0) * 2 <= passage.Count)
            {
                continue;
            }
            for (var i = 0; i < passage.Count; i++)
            {
                var counted = bearing.Where(held => i >= held.At[0] && i <= held.At[^1]).OrderByDescending(held => held.At.Count).Select(held => (int?)(held.Count + i)).FirstOrDefault();
                // 42 after a run that reaches 28 is the passage going on after a gap.
                if (counted is null && read[i] is > 9 and var far && !bearing.Exists(held => held.At[^1] < i ? held.Count + held.At[^1] >= far : held.Count + held.At[0] <= far))
                {
                    counted = far;
                }
                foreach (var mark in passage[i].Where(mark => !mark.Read.Any(char.IsLetter)))
                {
                    said[mark.Word] = counted is not null && mark == passage[i][^1] ? $"{counted}" : "";
                }
            }
        }
        return said;
    }

    private const int CountedOn = 3;

    /// <summary>
    /// Whether a mark still wants its note: one on its page has no place, or the notes cited on either side of it skip a
    /// number that the mark could be.
    /// </summary>
    private static Func<LooseMark, bool> Awaited(List<HeldChapter> chapters, List<HeldNote> footnotes, List<Endnote> endnotes, List<HeldNote> placeless)
    {
        var homeless = placeless.Select(note => note.Id).ToHashSet();
        var numbers = footnotes.Concat(endnotes.Select(note => note.Note)).ToDictionary(note => note.Id, note => int.TryParse(note.Mark, out var number) ? number : 0);
        var words = chapters.SelectMany(chapter => chapter.Text).SelectMany(line => line.Words).ToList();
        var (before, after) = (new Dictionary<FlowWord, int>(), new Dictionary<FlowWord, int>());
        var near = 0;
        foreach (var word in words)
        {
            before[word] = near;
            near = word.NoteId is { } id ? numbers[id] : near;
        }
        near = 0;
        foreach (var word in Enumerable.Reverse(words))
        {
            after[word] = near;
            near = word.NoteId is { } id ? numbers[id] : near;
        }
        var noted = footnotes.Select(note => note.Page).ToHashSet();
        return mark =>
        {
            if (footnotes.Any(note => homeless.Contains(note.Id) && (note.Page - mark.Line.Page is 0 or 1)))
            {
                return true;
            }
            var (last, next) = (before[mark.Word], after[mark.Word]);
            var again = next <= last;
            var skipped = again ? next > 1 : next - last > 1;
            // A figure read plainly over a page's notes is asked about even when it breaks their count.
            return noted.Contains(mark.Line.Page) ? skipped || mark.Number is not null
                : numbers.Count > 0 && skipped && (mark.Number is { } number ? number < next && (again || number > last) : endnotes.Count > 0);
        };
    }

    private static string Shown(string mark, string cites) =>
        cites.Length == 0 ? mark : string.Concat(mark.Select(letter => char.IsAsciiDigit(letter) ? Raised[letter - '0'] : letter));

    private static IEnumerable<(FlowWord Word, PageDoubt Doubt)> UnsureWords(HeldChapter chapter, Vocabulary vocabulary) =>
        chapter.Items.Where(item => item.Line is not null).SelectMany(item => UnsureWords(item.Line!, vocabulary));

    internal static IEnumerable<(FlowWord Word, PageDoubt Doubt)> UnsureWords(FlowLine line, Vocabulary vocabulary) =>
        from i in Enumerable.Range(0, line.Words.Count)
        let word = line.Words[i]
        where word.Read.Sure < UnsureWord && word.Text.Any(char.IsLetter) && vocabulary.Uses(word.Text) < 2
        select (word, new PageDoubt(line.Page, DoubtKind.Word, word.Text, Around(line, i), word.Read.Box, [line.Page]));

    private static string Around(FlowLine line, int at) =>
        string.Join(' ', line.Words.Skip(Math.Max(0, at - AroundWord)).Take(AroundWord * 2 + 1).Select(word => word.Text));

    private static List<BookBlock> Blocks(HeldChapter chapter, ParagraphBuilder builder)
    {
        var blocks = new List<BookBlock>();
        var lines = new List<FlowLine>();
        void Close()
        {
            blocks.AddRange(builder.Build(lines));
            lines.Clear();
        }

        // A picture stands between two paragraphs: one that fell in the middle of a sentence waits until it ends.
        var pictures = new List<BookBlock>();
        foreach (var item in chapter.Items.Where(item => item.Role != LineRole.Note))
        {
            if (item.Picture is not null)
            {
                pictures.Add(new BookBlock(BlockKind.Picture, [], item.Page, item.Picture));
            }
            if (pictures.Count > 0 && (item.Role != LineRole.Body || lines.Count == 0 || ParagraphBuilder.Finished(lines[^1].Text)))
            {
                Close();
                blocks.AddRange(pictures);
                pictures.Clear();
            }
            if (item.Picture is not null)
            {
                continue;
            }
            if (item.Role == LineRole.Body)
            {
                lines.Add(item.Line!);
                continue;
            }

            Close();
            blocks.Add(new BookBlock(item.Role == LineRole.Break ? BlockKind.Break : BlockKind.Section,
                item.Role == LineRole.Break ? [] : builder.Heading(item.Line!), item.Page));
        }
        Close();
        blocks.AddRange(pictures);
        return blocks;
    }

    private static List<BookBlock> WithMark(HeldNote note, List<BookBlock> blocks)
    {
        if (blocks.Count > 0)
        {
            blocks[0] = blocks[0] with { Pieces = [new TextPiece(PieceOfText.Words, $"{note.Mark} "), .. blocks[0].Pieces] };
        }
        return blocks;
    }

    // "7" over "The Long Freeze", "Chapter 7: The Long Freeze" on one line, or a title over two lines.
    // The number is what stands on a line of its own, or what a full stop or a dash cuts off: "Six Weeks" is all title.
    private static (string Number, string Title) NameOf(IReadOnlyList<string> heading)
    {
        if (heading.Count == 0)
        {
            return ("", "");
        }
        if (ChapterNumber().IsMatch(heading[0]))
        {
            return (heading[0].TrimEnd('.', ':', ' '), string.Join(' ', heading.Skip(1)));
        }
        var text = string.Join(' ', heading);
        return NumberedTitle().Match(text) is { Success: true } numbered
            ? (numbered.Groups[1].Success ? numbered.Groups[1].Value : numbered.Groups[2].Value, numbered.Groups[3].Value.Trim())
            : ("", text);
    }

    private static string Folded(string text) => string.Concat(text.Where(char.IsLetterOrDigit)).ToLowerInvariant();

    [GeneratedRegex(@"^(end)?notes(\s+to\b.*)?$", RegexOptions.IgnoreCase)]
    private static partial Regex NotesTitle();

    private const string Counting = @"\d{1,3}|[ivxlc]{1,7}|one|two|three|four|five|six|seven|eight|nine|ten|eleven|twelve|thirteen|fourteen|fifteen|sixteen|seventeen|eighteen|nineteen|(?:twenty|thirty|forty)(?:-\w+)?";

    private const string Division = "(?:chapter|part|book|act|letter)";

    [GeneratedRegex($@"^(?:{Division}\s+)?(?:{Counting})[.:]?$", RegexOptions.IgnoreCase)]
    private static partial Regex ChapterNumber();

    [GeneratedRegex($@"^(?:({Division}\s+(?:{Counting}))\b(?!['’])\s*[.:—–-]?|({Counting})\s*[.:—–-](?!\w)|(?<2>\d{{1,3}})\s)\s*(.*)$", RegexOptions.IgnoreCase)]
    private static partial Regex NumberedTitle();
}
