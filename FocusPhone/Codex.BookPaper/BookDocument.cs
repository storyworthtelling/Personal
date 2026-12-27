using Codex.Domain.Books;
using SkiaSharp;
using Storyworthtelling.Paper;
using Storyworthtelling.Paper.Binder;

namespace Codex.BookPaper;

/// <summary>What the tablet copy says about itself.</summary>
/// <param name="Cover">The cover's photo, a JPEG, or null.</param>
public sealed record TabletBook(string Title, string Author, byte[]? Cover = null);

/// <summary>Where the pictures of a book come from.</summary>
/// <param name="Cut">Cuts a place out of its page as a JPEG, or null when it can't.</param>
/// <param name="PageWidth">How wide a page's photo is, so a picture keeps its size against the page it was printed on.</param>
public sealed record BookPictures(Func<PagePlace, byte[]?> Cut, Func<int, double> PageWidth)
{
    public static readonly BookPictures None = new(_ => null, _ => 0);
}

/// <summary>
/// A scanned book as set pages for the reMarkable (the owner's approved boards 10 to 12), in the frame every document there
/// wears. Each note is in the margin beside its line with a leader back to it, as in Folio's reports; a Bible's references
/// stand beside their verse and its study notes follow their chapter. The epub keeps no margin on the tablet, which is why
/// there are two copies.
///
/// <para>A whole Bible is too much to hold, so chapters are set and written one at a time. The contents and the tabs come
/// before them, from an outline noted while the epub was bound.</para>
/// </summary>
public static class BookDocument
{
    private static readonly SheetSignature Signature =
        new("Plate", AppIdentityTokens.PlateMark, AppIdentityTokens.PlateGround, AppIdentityTokens.PlateDeep);

    // Set in the tablet's own points, since it is read as a book is; the frame is the shared board, scaled onto it.
    internal static readonly TabletSheet Frame = SheetFrame.LetterBoard;
    internal static readonly float Left = SheetFrame.Margin * Frame.Scale;
    internal static readonly float Right = BinderStrip.ContentRight(Frame.DesignWidth) * Frame.Scale;
    internal static readonly float Top =
        (SheetFrame.Margin + SheetFrame.HeaderHeight + SheetFrame.RuleHeight + (2 * SheetFrame.RuleGap)) * Frame.Scale + 6;
    internal static readonly float Column = SheetFrame.ContentBottom(Frame) * Frame.Scale - Top;
    /// <summary>Where the margin the notes stand in begins.</summary>
    public static readonly float MarginLeft = Right - 108;
    internal static readonly float TextWidth = MarginLeft - 17 - Left;
    internal static float Width => Right - Left;

    private const int PictureQuality = 80;
    private const float BetweenEntries = 5;
    private const int BooksAcross = 2;
    private const int ChaptersAcross = 7;
    private const float ChapterBox = 34;

    internal static readonly SKColor Mark = PaperPalette.ResolveRole(ColorRole.Problem, ColorTier.Mark, UiColorProfile.App);
    internal static readonly SKColor Way = PaperPalette.ResolveRole(ColorRole.Action, ColorTier.Deep, UiColorProfile.App);

    // The tabs after the contents take these in turn.
    private static readonly ColorRole[] Cloths = [ColorRole.Reference, ColorRole.InProgress, ColorRole.Caution, ColorRole.Positive, ColorRole.Resolved];

    /// <summary>Writes the pages as they are set.</summary>
    /// <param name="to">Left open.</param>
    /// <param name="outline">The same chapters' names, noted beforehand.</param>
    /// <returns>How many pages it came to.</returns>
    public static int Write(Stream to, IEnumerable<BookChapter> chapters, BookOutline outline, TabletBook book, BookPictures pictures)
    {
        using var sink = new VectorPdfSink(to, PictureQuality, book.Title);
        var pages = new Pages(sink, book.Title, outline.Entries);
        Cover(pages, book);
        Contents(pages, outline.Entries);
        var lettering = new BookLettering(pictures.Cut);
        var at = 0;
        foreach (var chapter in chapters.Where(BookOutline.Shows))
        {
            var group = chapter.Group;
            if (group.Length > 0 && (at == 0 || outline.Entries[at - 1].Group != group))
            {
                Opening(pages, outline.Entries, at);
            }
            Chapter(pages, new ChapterSetter(lettering, pictures, at, Mark).Set(chapter), at);
            at++;
        }
        sink.Finish();
        return sink.PageCount;
    }

    internal static string ChapterPlace(int at) => $"chapter-{at}";

    private static string BookPlace(int first) => $"book-{first}";

    private const string ContentsPlace = "contents";

    // ---- The frame ----

    private sealed class Pages(VectorPdfSink sink, string title, IReadOnlyList<OutlineEntry> outline)
    {
        /// <param name="at">The chapter it belongs to, or null for the contents.</param>
        /// <param name="cover">A cover has its tabs, none of them open, and no folio.</param>
        public void Draw(int? at, string foot, Action<SKCanvas> content, bool cover = false)
        {
            var canvas = sink.BeginPage(RemarkablePage.Width, RemarkablePage.Height);
            SheetFrame.Clear(canvas);
            canvas.Save();
            canvas.Scale(Frame.Scale);
            var (tabs, open) = BookTabs.For(outline, at);
            var drawn = tabs.Select((tab, i) =>
            {
                var role = Cloths[i % Cloths.Length];
                return new BinderTab(
                    SheetFrame.Fit(tab.Label, SheetFrame.Sans(PaperTypeScale.Label, bold: true), BinderStrip.TabHeight - 6),
                    tab.Entry is { } entry ? tab.IsBook ? BookPlace(entry) : ChapterPlace(entry) : ContentsPlace,
                    PaperPalette.ResolveRole(role, ColorTier.Fill, UiColorProfile.App), PaperPalette.ResolveRole(role, ColorTier.Deep, UiColorProfile.App));
            }).ToList();
            if (!cover)
            {
                SheetFrame.Header(canvas, Frame, title, Signature);
                SheetFrame.Folio(canvas, Frame, SheetFrame.Fit(foot, SheetFrame.Sans(PaperTypeScale.Label), Width / Frame.Scale - 80), sink.PageCount);
            }
            // Every place is anchored by the page that has it, not by its tab.
            SheetFrame.Binder(canvas, Frame, drawn, cover ? -1 : open, anchor: false);
            canvas.Restore();
            content(canvas);
            sink.EndPage();
        }
    }

    internal static void Anchor(SKCanvas canvas, string place, float top = 0) => canvas.DrawNamedDestinationAnnotation(new SKPoint(0, Math.Max(0, top)), place);

    private static void Cover(Pages pages, TabletBook book) => pages.Draw(null, "", canvas =>
    {
        var (title, author) = (SheetFrame.Serif(PaperTypeScale.Display, black: true), SheetFrame.Sans(PaperTypeScale.Heading));
        canvas.Save();
        canvas.Scale(Frame.Scale);
        var foot = SheetFrame.Colophon(canvas, Frame, Signature, SheetFrame.ContentBottom(Frame), Width / Frame.Scale) * Frame.Scale - 14;
        canvas.Restore();

        using var cover = book.Cover is { Length: > 0 } jpeg ? SKImage.FromEncodedData(jpeg) : null;
        if (cover is { Width: > 0, Height: > 0 })
        {
            var scale = Math.Min(Width / cover.Width, (foot - Left) / cover.Height);
            var (wide, tall) = (cover.Width * scale, cover.Height * scale);
            var box = SKRect.Create(Left + (Width - wide) / 2, Left, wide, tall);
            canvas.DrawImage(cover, box, new SKSamplingOptions(SKFilterMode.Linear));
            using var edge = new SKPaint { Color = SheetFrame.Hairline, IsStroke = true, StrokeWidth = 0.8f, IsAntialias = true };
            canvas.DrawRect(box, edge);
            return;
        }
        using var ink = new SKPaint { Color = SheetFrame.Ink, IsAntialias = true };
        var y = Top + Column / 5;
        foreach (var line in SkiaText.Wrap(title, book.Title, Width))
        {
            canvas.DrawText(line, Left, y, title, ink);
            y += SheetFrame.LineHeight(title);
        }
        canvas.DrawText(book.Author, Left, y, author, ink);
    }, cover: true);

    // ---- The contents ----

    private sealed record Listed(string Text, string Number, string Place);

    private static void Contents(Pages pages, IReadOnlyList<OutlineEntry> outline)
    {
        var isBible = outline.Any(entry => entry.Group.Length > 0);
        var entries = new List<Listed>();
        for (var i = 0; i < outline.Count; i++)
        {
            var entry = outline[i];
            if (entry.Group.Length == 0)
            {
                entries.Add(entry.Number.Length is > 0 and <= 4 && entry.Name.StartsWith($"{entry.Number}. ", StringComparison.Ordinal)
                    ? new Listed(entry.Name[(entry.Number.Length + 2)..], entry.Number, ChapterPlace(i))
                    : new Listed(entry.Name.Length > 0 ? entry.Name : "Text", "", ChapterPlace(i)));
            }
            else if (i == 0 || outline[i - 1].Group != entry.Group)
            {
                entries.Add(new Listed(entry.Group, "", BookPlace(i)));
            }
        }

        var (heading, font) = (SheetFrame.Serif(PaperTypeScale.Title, black: true), new SKFont(EmbeddedTypefaces.SerifRegular, PaperTypeScale.Body) { Edging = SKFontEdging.Antialias, Subpixel = true });
        var numbered = entries.Any(entry => entry.Number.Length > 0) ? 26f : 0;
        var across = isBible ? BooksAcross : 1;
        var wide = Width / across;
        var leading = SheetFrame.LineHeight(font);
        var top = SheetFrame.LineHeight(heading) + 10;
        var rows = entries.Select(entry => (Entry: entry, Lines: SkiaText.Wrap(font, entry.Text, wide - numbered - 10))).ToList();
        var first = true;
        for (var at = 0; at < rows.Count || first;)
        {
            // Down one column and then the next.
            var placed = new List<(Listed Entry, List<string> Lines, float X, float Y)>();
            for (var column = 0; column < across; column++)
            {
                var y = top;
                while (at < rows.Count && (y == top || y + rows[at].Lines.Count * leading <= Column))
                {
                    placed.Add((rows[at].Entry, rows[at].Lines, Left + column * wide, Top + y));
                    y += rows[at++].Lines.Count * leading + BetweenEntries;
                }
            }
            var opens = first;
            var name = isBible ? "Books" : "Contents";
            pages.Draw(null, name, canvas =>
            {
                if (opens)
                {
                    Anchor(canvas, ContentsPlace);
                }
                Say(canvas, name, Left, Top + Ascent(heading), heading, SheetFrame.Ink);
                foreach (var (entry, lines, x, y) in placed)
                {
                    Say(canvas, entry.Number, x, y + Ascent(font), SheetFrame.Sans(PaperTypeScale.Secondary, bold: true), Mark);
                    for (var i = 0; i < lines.Count; i++)
                    {
                        Say(canvas, lines[i], x + numbered, y + i * leading + Ascent(font), font, SheetFrame.Ink);
                    }
                    canvas.DrawLinkDestinationAnnotation(SKRect.Create(x, y - 2, wide - 10, lines.Count * leading + 4), entry.Place);
                }
            });
            first = false;
        }
    }

    // A book of the Bible opens at the numbers of its chapters, since a list of a hundred and fifty of them is no contents.
    private static void Opening(Pages pages, IReadOnlyList<OutlineEntry> outline, int from)
    {
        var name = outline[from].Group;
        var held = Enumerable.Range(from, outline.Count - from).TakeWhile(i => outline[i].Group == name).ToList();
        pages.Draw(from, name, canvas =>
        {
            Anchor(canvas, BookPlace(from));
            var heading = SheetFrame.Serif(PaperTypeScale.Title, black: true);
            var (words, numbers) = (SheetFrame.Sans(PaperTypeScale.Body), SheetFrame.Sans(PaperTypeScale.Body, bold: true));
            Say(canvas, name, Left, Top + Ascent(heading), heading, SheetFrame.Ink);
            var y = Top + SheetFrame.LineHeight(heading) + 10;
            foreach (var i in held.Where(i => outline[i].Chapter is null))
            {
                Say(canvas, SheetFrame.Fit(outline[i].Name, words, Width), Left, y + Ascent(words), words, SheetFrame.Ink);
                canvas.DrawLinkDestinationAnnotation(SKRect.Create(Left, y - 2, Width, SheetFrame.LineHeight(words) + 4), ChapterPlace(i));
                y += SheetFrame.LineHeight(words) + BetweenEntries;
            }
            y += 6;
            using var edge = new SKPaint { Color = SheetFrame.Hairline, IsStroke = true, StrokeWidth = 0.8f, IsAntialias = true };
            var chapters = held.Where(i => outline[i].Chapter is not null).ToList();
            // The Psalms are still one page.
            var rows = (chapters.Count + ChaptersAcross - 1) / ChaptersAcross;
            var tall = Math.Min(ChapterBox, rows == 0 ? ChapterBox : (Top + Column - y) / rows);
            var wide = Width / ChaptersAcross;
            for (var i = 0; i < chapters.Count; i++)
            {
                var box = SKRect.Create(Left + (i % ChaptersAcross) * wide, y + (i / ChaptersAcross) * tall, wide, tall);
                canvas.DrawRect(SKRect.Inflate(box, -2, -2), edge);
                var number = $"{outline[chapters[i]].Chapter}";
                Say(canvas, number, box.MidX - numbers.MeasureText(number) / 2, box.MidY + numbers.Size * 0.34f, numbers, SheetFrame.Ink);
                canvas.DrawLinkDestinationAnnotation(box, ChapterPlace(chapters[i]));
            }
        });
    }

    // ---- The text ----

    private static void Chapter(Pages pages, SetChapter chapter, int at)
    {
        foreach (var page in PagesOf(chapter, at))
        {
            pages.Draw(at, chapter.Name, page.Draw);
        }
    }

    /// <summary>
    /// Chapters set on pages of another document that wears the same frame, such as Foreword's morning reading: what each page
    /// draws between the frame's header and its folio, in the tablet's own points. Every chapter opens a page.
    /// </summary>
    /// <param name="from">Tells these chapters' links from those of others in the document; each takes the next number.</param>
    /// <param name="mark">What verse and note numbers and their leaders are drawn in.</param>
    /// <param name="ink">What was written on each chapter before, by its place among them; it prints again where it was.</param>
    public static IReadOnlyList<SetPage> SetPages(IEnumerable<BookChapter> chapters, BookPictures pictures, int from, SKColor mark, Func<int, IReadOnlyList<OldInk>>? ink = null)
    {
        var lettering = new BookLettering(pictures.Cut);
        return [.. chapters.Where(BookOutline.Shows).SelectMany((chapter, i) => PagesOf(new ChapterSetter(lettering, pictures, from + i, mark, ink?.Invoke(i)).Set(chapter), from + i)
            .Select(page => page with { Chapter = i }))];
    }

    private static IEnumerable<SetPage> PagesOf(SetChapter chapter, int at)
    {
        var measures = new PageMeasures(Column, chapter.NoteLine, chapter.FootLine);
        // What didn't fit beside its line is set after the last one, and that can only be known page by page.
        var owed = new List<(SetNote, int)>();
        for (var pass = 0; pass < 2; pass++)
        {
            var rows = pass == 0 ? chapter.Rows : chapter.Rest(owed);
            for (var from = 0; from < rows.Count;)
            {
                var filled = PageFiller.Fill(rows, from, measures);
                var (first, opens) = (from, from == 0 && pass == 0);
                var lines = filled.Tops.Select((top, i) => ((PageRow)rows[first + i]).Spot with { Top = Top + (float)top, Height = (float)rows[first + i].Height }).ToList();
                yield return new SetPage(canvas =>
                {
                    if (opens)
                    {
                        Anchor(canvas, ChapterPlace(at));
                    }
                    for (var i = 0; i < filled.Tops.Count; i++)
                    {
                        var row = (PageRow)rows[first + i];
                        var top = Top + (float)filled.Tops[i];
                        row.Draw(canvas, top);
                        foreach (var old in row.Marks)
                        {
                            // Where the words have moved within their line, the mark goes with the first of them.
                            var word = row.Spot.Words.FirstOrDefault(word => word.At == old.At) ?? row.Spot.Words[0];
                            foreach (var stroke in old.Strokes)
                            {
                                Draw(canvas, stroke, word.Left, top + row.Spot.Baseline, 1);
                            }
                        }
                    }
                    chapter.DrawNotes(canvas, filled, rows, first);
                }, 0, lines);
                owed.AddRange(filled.Notes.Where(note => note.GoesOn == NoteGoesOn.AtTheEnd && note.Note is SetNote).Select(note => ((SetNote)note.Note, note.Shown)));
                from += filled.Tops.Count;
            }
            if (owed.Count == 0)
            {
                break;
            }
        }
    }

    /// <summary>How much smaller what was written in the margin prints the next time, so there is room beside it for more.</summary>
    internal const float Smaller = 0.7f;

    private const byte HighlighterStrength = 102;

    internal static void Draw(SKCanvas canvas, InkLine stroke, float left, float top, float scale)
    {
        using var paint = new SKPaint
        {
            Color = stroke.IsHighlighter ? stroke.Color.WithAlpha(HighlighterStrength) : stroke.Color, IsStroke = true, IsAntialias = true,
            StrokeWidth = Math.Max(0.5f, stroke.Width * scale), StrokeCap = SKStrokeCap.Round, StrokeJoin = SKStrokeJoin.Round,
        };
        using var way = new SKPath();
        for (var i = 0; i < stroke.Points.Count; i++)
        {
            var point = new SKPoint(left + stroke.Points[i].X * scale, top + stroke.Points[i].Y * scale);
            if (i == 0)
            {
                way.MoveTo(point);
            }
            if (i > 0 || stroke.Points.Count == 1)
            {
                way.LineTo(point);
            }
        }
        canvas.DrawPath(way, paint);
    }

    internal static void Say(SKCanvas canvas, string text, float x, float baseline, SKFont font, SKColor color)
    {
        if (text.Length > 0)
        {
            using var paint = new SKPaint { Color = color, IsAntialias = true };
            canvas.DrawText(text, x, baseline, font, paint);
        }
    }

    internal static float Ascent(SKFont font)
    {
        font.GetFontMetrics(out var metrics);
        return -metrics.Ascent;
    }
}
