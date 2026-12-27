using Codex.Domain.Books;
using SkiaSharp;
using Storyworthtelling.Paper;
using Storyworthtelling.Paper.Binder;

namespace Codex.BookPaper;

/// <param name="Draw">Draws it from its top.</param>
/// <param name="Baseline">How far under its top its words stand.</param>
/// <param name="Cites">Where each note cited in it has its mark, across the page.</param>
internal sealed record PageRow(double Height, Action<SKCanvas, float> Draw, float Baseline = 0, double Before = 0, bool Keep = false, bool Across = false)
    : SetRow(Height, Before, Keep, Across)
{
    public IReadOnlyDictionary<string, (float Left, float Right)> Cites { get; init; } = new Dictionary<string, (float, float)>();

    /// <summary>The last verse whose number stands in it, or 0.</summary>
    public int Verse { get; init; }

    /// <summary>Where it stands in the chapter, for the pen. Its own top is not known until it is on a page.</summary>
    public SetLine Spot { get; init; } = new(0, 0, 0, 0, -1, "", new WordPlace(0, 0), []);

    /// <summary>What was marked on its words another time.</summary>
    public IReadOnlyList<OldInk> Marks { get; init; } = [];
}

/// <summary>A note set for the margin.</summary>
/// <param name="Mark">Its number or letter as printed, or for a Bible's references the verse they belong to.</param>
/// <param name="Leads">Whether a leader takes it back to its line. A verse's references carry its number instead.</param>
internal sealed record SetNote(string Id, string Mark, IReadOnlyList<Word> Words, IReadOnlyList<Line> Margin, Func<int, int> After, bool Leads)
    : MarginNote(Id, Margin.Count, After)
{
    /// <summary>The first word after that many lines.</summary>
    public int WordAfter(int lines) => lines == 0 ? 0 : Margin[Math.Min(lines, Margin.Count) - 1].To;
}

/// <summary>What was written beside a line another time, as it was written but smaller, each dated.</summary>
internal sealed record InkNote : MarginNote
{
    public InkNote(int row, IReadOnlyList<OldInk> notes, int lines) : base($"ink-{row}", lines, _ => 0)
    {
        (Notes, Whole) = (notes, true);
    }

    public IReadOnlyList<OldInk> Notes { get; }
}

/// <summary>One chapter measured and ready to be put on pages.</summary>
/// <param name="Rest">What finishes at the chapter's end, set.</param>
/// <param name="DrawNotes">Draws a filled page's notes, their leaders, and what goes on across the foot.</param>
internal sealed record SetChapter(string Name, IReadOnlyList<SetRow> Rows, double NoteLine, double FootLine,
    Func<IReadOnlyList<(SetNote Note, int Shown)>, IReadOnlyList<SetRow>> Rest, Action<SKCanvas, FilledPage, IReadOnlyList<SetRow>, int> DrawNotes);

/// <summary>Sets one chapter: its lines, its headings and pictures, and every note measured for the margin.</summary>
/// <param name="at">Which chapter it is, for the places its notes lead to and from.</param>
/// <param name="mark">What verse and note numbers and their leaders are drawn in.</param>
/// <param name="ink">What was written on the chapter before.</param>
internal sealed class ChapterSetter(BookLettering lettering, BookPictures pictures, int at, SKColor mark, IReadOnlyList<OldInk>? ink = null)
{
    private const float Raised = 0.68f;
    private const float RaisedBy = 0.36f;
    private const float FirstLine = 14;
    private const float SetIn = 14;
    private const float TurnedOver = 12;
    private const float OverHeading = 14;
    private const float OverPicture = 8;
    private const float UnderTitle = 10;
    private const float UnderHeading = 4;
    private const float RoundVerse = 6;
    private const float BetweenNotes = 5;
    private const float LeaderStep = 2.6f;
    private const int LeadersApart = 3;

    private static readonly SKFont Text = new(EmbeddedTypefaces.SerifRegular, PaperTypeScale.Body) { Edging = SKFontEdging.Antialias, Subpixel = true };
    private static readonly SKFont TextMark = SheetFrame.Sans(PaperTypeScale.Body * Raised, bold: true);
    private static readonly SKFont Study = SheetFrame.Sans(PaperTypeScale.Secondary);
    private static readonly SKFont StudyBold = SheetFrame.Sans(PaperTypeScale.Secondary, bold: true);
    private static readonly SKFont Note = SheetFrame.Sans(PaperTypeScale.Label);
    private static readonly SKFont NoteBold = SheetFrame.Sans(PaperTypeScale.Label, bold: true);
    private static readonly SKFont Title = SheetFrame.Serif(PaperTypeScale.Title, black: true);
    private static readonly SKFont Heading = SheetFrame.Serif(PaperTypeScale.Heading);

    private static readonly Hand Ink = new(Text, SheetFrame.Ink);
    private static readonly Hand StudyInk = new(Study, SheetFrame.Ink);
    private static readonly Hand Beside = new(Note, SheetFrame.InkSoft);
    private static readonly Hand Head = new(Heading, SheetFrame.Ink);
    private static readonly Hand Name = new(Title, SheetFrame.Ink);

    private static readonly float TextLine = PaperTypeScale.Body * 1.46f;
    private static readonly float StudyLine = PaperTypeScale.Secondary * 1.42f;
    private static readonly float NoteLine = PaperTypeScale.Label * 1.32f;

    private static float Left => BookDocument.Left;

    private static float Room => BookDocument.TextWidth;

    private static float MarginRoom => BookDocument.Right - BookDocument.MarginLeft;

    private readonly Hand raise = new(TextMark, mark, PaperTypeScale.Body * RaisedBy);
    private List<SetRow> rows = [];
    private float over;
    private Dictionary<string, SetNote> notes = [];
    private int verse = 1;

    // Every word of the chapter's own text has a place that comes out the same each time it is set, whatever the page. What is
    // only sometimes there, such as the rest of the notes, is not counted.
    private WordPlace next = new(0, 0);
    private bool counting = true;
    private int block = -1;
    private string near = "";

    public SetChapter Set(BookChapter chapter)
    {
        // One cited twice is printed once, where it is cited first.
        notes = chapter.Notes.DistinctBy(note => note.Id).ToDictionary(note => note.Id, SetNoteOf);
        // The margin is the pen's once anything has been written in it (the owner's approved board 6).
        var moved = ink?.Any(old => !old.OnText) == true;
        var references = new Queue<VerseReferences>(moved ? [] : chapter.Scripture?.References ?? []);
        var name = chapter.Name;
        if (name.Length > 0)
        {
            var titled = chapter.Number.Length > 0 && chapter.Title.Length > 0;
            if (titled)
            {
                Lines([new TextPiece(PieceOfText.Words, chapter.Number)], Name, SheetFrame.LineHeight(Title), Room, keep: true);
            }
            Lines([new TextPiece(PieceOfText.Words, titled || chapter.Number.Length == 0 ? chapter.Title : chapter.Number)], Name, SheetFrame.LineHeight(Title), Room, keep: true);
            over = UnderTitle;
        }

        var set = new HashSet<string>();
        var opens = true;
        for (var i = 0; i < chapter.Blocks.Count; i++)
        {
            var from = rows.Count;
            block = i;
            Block(chapter.Blocks[i], opens, set);
            opens = chapter.Blocks[i].Kind is not (BlockKind.Paragraph or BlockKind.Picture);
            if (chapter.Blocks[i].Kind != BlockKind.Section)
            {
                References(references, from);
            }
        }
        // One whose verse was never found.
        if (rows.FindLastIndex(row => row is PageRow { Baseline: > 0 }) is >= 0 and var last)
        {
            Reference(references, last, _ => true);
        }
        block = -1;
        if (moved && chapter.Scripture is { References.Count: > 0 } crossed)
        {
            counting = false;
            Rule("Cross-references");
            foreach (var verses in crossed.References)
            {
                Paragraph(Marked($"{verses.Verse}", [new TextPiece(PieceOfText.Words, verses.Text)], new Hand(Study, SheetFrame.Ink), Room, StudyBold), Study, StudyLine, Left, Room, set);
            }
            counting = true;
        }
        if (chapter.Scripture is { Study.Count: > 0 } scripture)
        {
            Rule($"Notes on {name}");
            foreach (var note in scripture.Study)
            {
                near = note.Place;
                for (var i = 0; i < note.Blocks.Count; i++)
                {
                    var words = i == 0 && note.Place.Length > 0 ? lettering.Words([new TextPiece(PieceOfText.Words, note.Place)], new Hand(StudyBold, SheetFrame.Ink), Room) : [];
                    Paragraph([.. words, .. Following(words, note.Blocks[i].Pieces, StudyInk, Room)], Study, StudyLine, Left, Room, set, before: BetweenNotes);
                }
            }
        }
        foreach (var article in chapter.Scripture?.Articles ?? [])
        {
            near = article.Title;
            Rule(article.Title);
            opens = true;
            foreach (var block in article.Blocks)
            {
                Block(block, opens, set);
                opens = block.Kind is not (BlockKind.Paragraph or BlockKind.Picture);
            }
        }
        counting = false;
        Written();
        return new SetChapter(name.Length > 0 ? name : "Text", rows, NoteLine, NoteLine, Rest, DrawNotes);
    }

    // ---- The text's own rows ----

    private void Block(BookBlock block, bool opens, HashSet<string> set)
    {
        switch (block.Kind)
        {
            case BlockKind.Break:
                Lines([new TextPiece(PieceOfText.Words, "* * *")], Ink, TextLine * 1.6f, Room, centered: true);
                break;
            case BlockKind.Picture:
                Picture(block);
                break;
            case BlockKind.Section:
                Lines(block.Pieces, Head, SheetFrame.LineHeight(Heading), Room, before: OverHeading, keep: true, set: set);
                over = UnderHeading;
                break;
            case BlockKind.Quotation:
                Paragraph(Words(block.Pieces, Room - 2 * SetIn), Text, TextLine, Left + SetIn, Room - 2 * SetIn, set, before: RoundVerse);
                over = RoundVerse;
                break;
            case BlockKind.Poem:
                Paragraph(Words(block.Pieces, Room - SetIn), Text, TextLine, Left + SetIn, Room - SetIn, set, turned: TurnedOver, before: opens ? 0 : RoundVerse);
                over = RoundVerse;
                break;
            default:
                Paragraph(Words(block.Pieces, Room), Text, TextLine, Left, Room, set, first: opens ? 0 : FirstLine);
                break;
        }
    }

    private List<Word> Words(IReadOnlyList<TextPiece> pieces, float room) => lettering.Words(pieces, Ink, room, raise, note => notes.GetValueOrDefault(note)?.Mark);

    private void Lines(IReadOnlyList<TextPiece> pieces, Hand hand, float leading, float room, float before = 0, bool keep = false, bool centered = false, HashSet<string>? set = null)
    {
        var words = lettering.Words(pieces, hand, room, raise, note => notes.GetValueOrDefault(note)?.Mark);
        foreach (var line in lettering.Wrap(words, 0, room, hand.Font))
        {
            var x = Left + (centered ? (room - lettering.WidthOf(words, line, hand.Font)) / 2 : 0);
            Row(words, line, hand.Font, leading, x, before, keep, set);
            before = 0;
        }
    }

    private void Paragraph(IReadOnlyList<Word> words, SKFont font, float leading, float left, float room, HashSet<string> set, float first = 0, float turned = 0, float before = 0)
    {
        var lines = lettering.Wrap(words, 0, room, font, first, turned);
        for (var i = 0; i < lines.Count; i++)
        {
            // Neither its first line nor its last is left alone on a page.
            Row(words, lines[i], font, leading, left, i == 0 ? before : 0, keep: lines.Count > 2 && (i == 0 || i == lines.Count - 2), set);
        }
    }

    private void Row(IReadOnlyList<Word> words, Line line, SKFont font, float leading, float left, float before, bool keep, HashSet<string>? set)
    {
        var baseline = (leading + BookDocument.Ascent(font) - Descent(font)) / 2;
        var cites = new Dictionary<string, (float, float)>();
        foreach (var (note, from, to) in lettering.Cites(words, line, font))
        {
            if (set is null || set.Add(note))
            {
                cites.TryAdd(note, (left + from, left + to));
            }
        }
        Add(new PageRow(leading, (canvas, top) => lettering.Draw(canvas, words, line, left, top + baseline, font), baseline, before, keep)
        {
            Notes = cites.Count == 0 ? [] : [.. cites.Keys.Select(note => notes[note])], Cites = cites, Verse = words.Take(line.To).Skip(line.From).SelectMany(word => word.Runs).Max(run => run.Verse) ?? 0,
            Spot = Spot([.. words.Take(line.To).Skip(line.From).Select(word => word.Runs.Select(run => run.Verse).FirstOrDefault(v => v is not null))],
                [.. lettering.Places(words, line, font).Select(place => (place.Word - line.From, left + place.Left, left + place.Right))], baseline, Left + Room),
        });
    }

    /// <param name="verses">The verse each of the line's words opens, or null.</param>
    private SetLine Spot(IReadOnlyList<int?> verses, IReadOnlyList<(int Word, float Left, float Right)> places, float baseline, float right)
    {
        var first = next;
        if (!counting)
        {
            return new SetLine(0, 0, baseline, right, block, near, first, []);
        }
        var counted = new WordPlace[verses.Count];
        for (var i = 0; i < verses.Count; i++)
        {
            next = verses[i] is { } opened ? new WordPlace(opened, 0) : next;
            counted[i] = next;
            next = next with { Nth = next.Nth + 1 };
        }
        return new SetLine(0, 0, baseline, right, block, near, counted.Length > 0 ? counted[0] : first, [.. places.Select(place => new SetWord(place.Left, place.Right, counted[place.Word]))]);
    }

    // Each thing written before goes beside the line, or on the word, it was written at; where that word has gone, the nearest before it.
    private void Written()
    {
        if (ink is not { Count: > 0 } || !rows.Any(row => ((PageRow)row).Spot.Words.Count > 0))
        {
            return;
        }
        var held = new Dictionary<int, List<OldInk>>();
        foreach (var old in ink)
        {
            var at = rows.FindIndex(row => ((PageRow)row).Spot.Words.Any(word => word.At == old.At));
            if (at < 0)
            {
                at = Math.Max(rows.FindLastIndex(row => ((PageRow)row).Spot is { Words.Count: > 0 } spot && (spot.At.Verse, spot.At.Nth).CompareTo((old.At.Verse, old.At.Nth)) <= 0),
                    rows.FindIndex(row => ((PageRow)row).Spot.Words.Count > 0));
            }
            if (old.OnText)
            {
                var row = (PageRow)rows[at];
                rows[at] = row with { Marks = [.. row.Marks, old] };
            }
            else
            {
                (held.TryGetValue(at, out var here) ? here : held[at] = []).Add(old);
            }
        }
        // A margin too full for one line's goes on beside the next, and past the chapter's last line where it has to.
        var owed = new Queue<OldInk>();
        for (var i = 0; i < rows.Count || owed.Count > 0; i++)
        {
            foreach (var old in held.GetValueOrDefault(i) ?? [])
            {
                owed.Enqueue(old);
            }
            if (owed.Count == 0)
            {
                continue;
            }
            if (i == rows.Count)
            {
                rows.Add(new PageRow(TextLine, (_, _) => { }) { Spot = new SetLine(0, 0, 0, Left + Room, -1, "", next, []) });
            }
            var here = new List<OldInk>();
            var tall = 0f;
            while (owed.TryPeek(out var old) && (here.Count == 0 || tall + TallOf(old) <= BookDocument.Column / 2))
            {
                here.Add(owed.Dequeue());
                tall += TallOf(old);
            }
            rows[i] = rows[i] with { Notes = [new InkNote(i, here, (int)Math.Ceiling(tall / NoteLine)), .. rows[i].Notes] };
        }
    }

    // Smaller than it was written, and never too wide for the margin or too tall for a page.
    private static float ScaleOf(OldInk old) => Math.Min(BookDocument.Smaller, Math.Min(MarginRoom / Math.Max(1, old.Width), (BookDocument.Column - 4 * NoteLine) / Math.Max(1, old.Height)));

    private static float TallOf(OldInk old) => old.Height * ScaleOf(old) + NoteLine + BetweenNotes;

    // The space under one thing and the space over the next are one space.
    private void Add(PageRow row)
    {
        rows.Add(row with { Before = Math.Max(over, row.Before) });
        over = 0;
    }

    private void Rule(string heading)
    {
        Add(new PageRow(9, (canvas, top) => Hairline(canvas, top, Left, Left + Room), Before: 14, Keep: true));
        if (heading.Length > 0)
        {
            Lines([new TextPiece(PieceOfText.Words, heading)], Head, SheetFrame.LineHeight(Heading), Room, keep: true);
            over = UnderHeading;
        }
    }

    private void Picture(BookBlock block)
    {
        if (block.Picture is not { } box || pictures.Cut(new PagePlace(block.Page, box)) is not { Length: > 0 } jpeg || SKImage.FromEncodedData(jpeg) is not { Width: > 0, Height: > 0 } image)
        {
            return;
        }
        // As big against this page as it was against its own, or as big as the page will hold.
        var page = pictures.PageWidth(block.Page);
        var wide = BookDocument.Width * (page > 0 ? Math.Clamp((float)(box.Width / page) * 1.2f, 0.25f, 1) : 1);
        var tall = wide * image.Height / image.Width;
        if (tall > BookDocument.Column)
        {
            (wide, tall) = (wide * BookDocument.Column / tall, BookDocument.Column);
        }
        var across = wide > Room;
        var left = Left + ((across ? BookDocument.Width : Room) - wide) / 2;
        Add(new PageRow(tall, (canvas, top) => canvas.DrawImage(image, SKRect.Create(left, top, wide, tall), new SKSamplingOptions(SKFilterMode.Linear)), Before: OverPicture, Across: across)
        {
            Spot = Spot([null], [(0, left, left + wide)], tall, across ? BookDocument.Right : Left + Room),
        });
        over = OverPicture;
    }

    // ---- Notes ----

    // A note whose own number was never made out still needs something to be known by.
    private static string Printed(BookNote note) => note.Mark.Length == 0 || note.Mark == $"{LineReader.Unread}" ? "*" : note.Mark;

    private SetNote SetNoteOf(BookNote note) => Measured(note.Id, Printed(note), note.Blocks.SelectMany((block, i) =>
        i == 0 ? block.Pieces : block.Pieces.Prepend(new TextPiece(PieceOfText.LineEnd, ""))), leads: true);

    private SetNote Measured(string id, string printed, IEnumerable<TextPiece> pieces, bool leads)
    {
        var words = Marked(printed, pieces, Beside, MarginRoom);
        return new SetNote(id, printed, words, lettering.Wrap(words, 0, MarginRoom, Note), shown => After(words, shown), leads);

        int After(IReadOnlyList<Word> set, int shown) =>
            lettering.Wrap(set, shown == 0 ? 0 : lettering.Wrap(set, 0, MarginRoom, Note)[shown - 1].To, BookDocument.Width - ContinuedWidth(printed), Note).Count;
    }

    private List<Word> Marked(string printed, IEnumerable<TextPiece> pieces, Hand hand, float room, SKFont? bold = null)
    {
        var words = lettering.Words([new TextPiece(PieceOfText.Words, printed)], new Hand(bold ?? NoteBold, mark), room);
        return [.. words, .. Following(words, pieces, hand, room)];
    }

    private List<Word> Following(IReadOnlyList<Word> before, IEnumerable<TextPiece> pieces, Hand hand, float room)
    {
        var words = lettering.Words(pieces, hand, room);
        return before.Count > 0 && words is [var first, .. var others] ? [first with { Spaced = true }, .. others] : words;
    }

    private static string Continued(string printed) => $"{printed}, continued";

    private float ContinuedWidth(string printed) => lettering.Measure(Continued(printed), NoteBold) + 5;

    // A verse has its references beside the line its number is on, or where that wasn't found, beside the next one that was.
    private void References(Queue<VerseReferences> references, int from)
    {
        for (var i = from; i < rows.Count && references.Count > 0; i++)
        {
            verse = Math.Max(verse, ((PageRow)rows[i]).Verse);
            Reference(references, i, next => next.Verse <= verse);
        }
    }

    private void Reference(Queue<VerseReferences> references, int row, Func<VerseReferences, bool> belongs)
    {
        var here = new List<MarginNote>();
        while (references.TryPeek(out var next) && belongs(next))
        {
            references.Dequeue();
            here.Add(Measured($"verse-{references.Count}", $"{next.Verse}", [new TextPiece(PieceOfText.Words, next.Text)], leads: false));
        }
        if (here.Count > 0)
        {
            rows[row] = rows[row] with { Notes = [.. here, .. rows[row].Notes] };
        }
    }

    private string CitePlace(SetNote note) => $"cite-{at}-{note.Id}";

    private string RestPlace(SetNote note) => $"rest-{at}-{note.Id}";

    private IReadOnlyList<SetRow> Rest(IReadOnlyList<(SetNote Note, int Shown)> owed)
    {
        (rows, over) = ([], 0);
        Lines([new TextPiece(PieceOfText.Words, "The rest of the notes")], Head, SheetFrame.LineHeight(Heading), Room, keep: true);
        over = UnderHeading;
        foreach (var (note, shown) in owed)
        {
            var printed = shown == 0 ? note.Mark : Continued(note.Mark);
            var words = lettering.Words([new TextPiece(PieceOfText.Words, printed)], new Hand(StudyBold, mark), Room);
            var wide = lettering.WidthOf(words, new Line(0, words.Count, 0), StudyBold);
            // Its own mark is the first of its words. The rest are measured again, in the size a page is read at.
            var others = note.Words.Skip(Math.Max(note.WordAfter(shown), 1)).Select((word, i) => new Word(
                [.. word.Runs.Select(run => run with { Font = Study, Width = run.Picture is null ? lettering.Measure(run.Text, Study) : run.Width })], word.Spaced || i == 0, word.EndsLine)).ToList();
            var from = rows.Count;
            Paragraph([.. words, .. others], Study, StudyLine, Left, Room, [], before: RoundVerse);
            if (rows.Count > from && rows[from] is PageRow first)
            {
                rows[from] = first with
                {
                    Draw = (canvas, top) =>
                    {
                        BookDocument.Anchor(canvas, RestPlace(note), top - 20);
                        canvas.DrawLinkDestinationAnnotation(SKRect.Create(Left, top - 3, wide, StudyLine + 6), CitePlace(note));
                        first.Draw(canvas, top);
                    },
                };
            }
        }
        return rows;
    }

    private void DrawNotes(SKCanvas canvas, FilledPage page, IReadOnlyList<SetRow> on, int from)
    {
        var foot = BookDocument.Top + (float)page.FootTop + (float)PageFiller.NoteGap;
        if (page.Notes.Any(note => note.GoesOn == NoteGoesOn.Below))
        {
            Hairline(canvas, foot - 3, Left, BookDocument.Right);
        }
        var stack = 0;
        var before = -1;
        for (var i = 0; i < page.Notes.Count; i++)
        {
            var placed = page.Notes[i];
            if (placed.Note is InkNote written)
            {
                Handwriting(canvas, written, BookDocument.Top + (float)placed.Top);
                continue;
            }
            var note = (SetNote)placed.Note;
            var row = (PageRow)on[from + placed.Row];
            var line = BookDocument.Top + (float)page.Tops[placed.Row];
            // Its first line stands level with the line it belongs to.
            var top = BookDocument.Top + (float)placed.Top + TextBaseline - NoteBaseline;
            stack = placed.Row == before ? stack + 1 : 0;
            before = placed.Row;

            if (note.Leads && row.Cites.TryGetValue(note.Id, out var cite))
            {
                Leader(canvas, cite, line + row.Baseline, top + NoteLine * 0.55f, stack, i, placed.Shown == 0);
                if (placed.GoesOn == NoteGoesOn.AtTheEnd)
                {
                    BookDocument.Anchor(canvas, CitePlace(note), line - 20);
                    canvas.DrawLinkDestinationAnnotation(new SKRect(cite.Left - 4, line - 2, cite.Right + 4, line + (float)row.Height), RestPlace(note));
                }
            }
            else if (placed.GoesOn == NoteGoesOn.AtTheEnd)
            {
                BookDocument.Anchor(canvas, CitePlace(note), line - 20);
            }

            for (var j = 0; j < placed.Shown; j++)
            {
                lettering.Draw(canvas, note.Words, note.Margin[j], BookDocument.MarginLeft, top + j * NoteLine + NoteBaseline, Note);
            }
            if (placed.GoesOn != NoteGoesOn.Nowhere && placed.Shown > 0)
            {
                var y = top + placed.Shown * NoteLine;
                BookDocument.Say(canvas, placed.GoesOn == NoteGoesOn.Below ? "Goes on below" : "At the chapter’s end", BookDocument.MarginLeft, y + NoteBaseline, NoteBold, BookDocument.Way);
                if (placed.GoesOn == NoteGoesOn.AtTheEnd)
                {
                    canvas.DrawLinkDestinationAnnotation(SKRect.Create(BookDocument.MarginLeft, y - 3, MarginRoom, NoteLine + 6), RestPlace(note));
                }
            }
            if (placed.GoesOn == NoteGoesOn.Below)
            {
                BookDocument.Say(canvas, Continued(note.Mark), Left, foot + NoteBaseline, NoteBold, mark);
                var set = ContinuedWidth(note.Mark);
                foreach (var rest in lettering.Wrap(note.Words, note.WordAfter(placed.Shown), BookDocument.Width - set, Note))
                {
                    lettering.Draw(canvas, note.Words, rest, Left + set, foot + NoteBaseline, Note);
                    foot += NoteLine;
                }
                foot += (float)PageFiller.NoteGap;
            }
        }
    }

    private static void Handwriting(SKCanvas canvas, InkNote written, float top)
    {
        foreach (var note in written.Notes)
        {
            var scale = ScaleOf(note);
            foreach (var stroke in note.Strokes)
            {
                BookDocument.Draw(canvas, stroke, BookDocument.MarginLeft, top, scale);
            }
            top += note.Height * scale;
            BookDocument.Say(canvas, note.Date, BookDocument.MarginLeft, top + NoteBaseline, Note, SheetFrame.InkSoft);
            top += NoteLine + BetweenNotes;
        }
    }

    private static readonly float TextBaseline = (TextLine + BookDocument.Ascent(Text) - Descent(Text)) / 2;
    private static readonly float NoteBaseline = (NoteLine + BookDocument.Ascent(Note) - Descent(Note)) / 2;

    // Out of the note, down the gutter, back along the white under its line, and up to the foot of its number. Each keeps a
    // way of its own down the gutter, so two that pass can be told apart.
    private void Leader(SKCanvas canvas, (float Left, float Right) cite, float baseline, float noteY, int stack, int nth, bool noNote)
    {
        using var line = new SKPaint { Color = mark.WithAlpha(150), IsStroke = true, StrokeWidth = 0.7f, IsAntialias = true };
        var level = baseline + 3.4f + Math.Min(stack, 2) * 1.2f;
        var gutter = BookDocument.MarginLeft - 5 - nth % LeadersApart * LeaderStep;
        using var way = new SKPath();
        way.MoveTo(cite.Left + 1, level);
        if (!noNote)
        {
            way.LineTo(gutter, level);
            way.LineTo(gutter, noteY);
            way.LineTo(BookDocument.MarginLeft - 1.5f, noteY);
        }
        else
        {
            way.LineTo(cite.Right, level);
        }
        canvas.DrawPath(way, line);
    }

    private static void Hairline(SKCanvas canvas, float y, float from, float to)
    {
        using var line = new SKPaint { Color = SheetFrame.Hairline, IsStroke = true, StrokeWidth = 0.8f, IsAntialias = true };
        canvas.DrawLine(from, y, to, y, line);
    }

    private static float Descent(SKFont font)
    {
        font.GetFontMetrics(out var metrics);
        return metrics.Descent;
    }
}
