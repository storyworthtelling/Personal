using Codex.BookPaper;
using Codex.Domain.Books;
using Foreword.Domain.Document;
using Foreword.Domain.Prayer;
using Foreword.Domain.Reading;
using SkiaSharp;
using Storyworthtelling.Paper;
using Storyworthtelling.Paper.Binder;

namespace Foreword.Infrastructure.Pdf;

/// <summary>One line of a title page's contents, a link to where it starts.</summary>
internal sealed record ContentsLine(string Name, string About, string Destination, int Page);

/// <summary>
/// The Bible reading pages bound ahead of the prayer list: a title page with the contents, then the plan's passages in
/// full, the day's primary first.
/// </summary>
internal static class ReadingPages
{
    /// <summary>The readings' own link name, apart from the prayer pages' and The Day's.</summary>
    public const string Destination = "foreword-reading-plan"; // not copy: a link name

    private const double RowPadding = 7;
    private const double MarkSize = 30;
    private const double VerseRise = 2;
    private const double PoemIndent = 14;
    private const double ParagraphGap = 6;
    private const double PassageGap = 18;
    private const double BodySpacing = 1.4;

    /// <summary>Where the strip starts: higher up the page when the owner has put every book on one day.</summary>
    public static float TabsTop(IReadOnlyList<BinderTab> tabs) =>
        tabs.Count <= BinderStrip.Fits(ForewordSheet.Portrait.DesignHeight, PrayerTabs.FirstTabTop) ? PrayerTabs.FirstTabTop : SheetFrame.Margin;

    // Each section takes a cloth of its own; the chapter is the owner's, so it wears Foreword's.
    private static readonly ColorRole[] Cloths = [ColorRole.Reference, ColorRole.InProgress, ColorRole.Positive, ColorRole.Problem];

    public static BinderTab Tab(OwnReading own, int section)
    {
        var chapter = own.Sections[section].Key == OwnSection.Chapter;
        var role = Cloths[own.Sections.Take(section).Count(before => before.Key != OwnSection.Chapter) % Cloths.Length];
        return new BinderTab(
            SheetFrame.Fit(own.Sections[section].Label, SheetFrame.Sans(PaperTypeScale.Label, bold: true), BinderStrip.TabHeight - 6), Place(own.Sections[section]),
            chapter ? PageFurniture.Signature.Cloth : Cloth(role), chapter ? PageFurniture.Signature.Deep : TabInk(role));
    }

    /// <summary>The chapter in its own languages, and the first verse left to translate in it.</summary>
    public const string Interlinear = "foreword-own-interlinear"; // not copy: a link name
    public const string FirstLeft = "foreword-own-first-left"; // not copy: a link name

    public static BinderTab Tab(TranslationChapter chapter) =>
        new(ShortNames.Of(new ReadingPlace(chapter.Text.Book, chapter.Text.Chapter)), Interlinear, PageFurniture.Signature.Cloth, PageFurniture.Signature.Deep);

    /// <summary>The chapter in its own languages, starting on the page just opened. Returns the number of the last page it took.</summary>
    public static int DrawTranslation(SkiaPageLayout layout, TranslationChapter chapter, IReadOnlyList<InterlinearPage> pages, IReadOnlyList<BinderTab> tabs, int active, int page, List<PrintedPage> places)
    {
        var name = BibleCanon.Books[chapter.Text.Book].Chapter(chapter.Text.Chapter);
        for (var i = 0; i < pages.Count; i++)
        {
            if (i > 0)
            {
                layout.NewPage();
            }

            layout.Footer = PageFurniture.Folio(pages.Count == 1 ? name : $"{name} · {Number(i + 1)} of {Number(pages.Count)}", Number(page + i));
            PageFurniture.DrawHeader(layout, name);
            PageFurniture.DrawBinder(layout, tabs, active, TabsTop(tabs), anchor: i == 0);
            layout.Canvas.Save();
            layout.Canvas.Scale(1 / layout.Sheet.Scale);
            if (chapter.FirstLeft is { } left && pages[i].Opens.TryGetValue(left, out var top))
            {
                layout.Canvas.DrawNamedDestinationAnnotation(new SKPoint(0, top), FirstLeft);
            }

            pages[i].Draw(layout.Canvas);
            layout.Canvas.Restore();
            places.Add(new PrintedPage(page + i - 1, PenKind.Interlinear, "", pages[i].Lines) { Blocks = pages[i].Blocks });
        }

        return page + pages.Count - 1;
    }

    /// <summary>The link name of one of the owner's own sections.</summary>
    public static string Place(OwnSection section) => $"foreword-own-{section.Key}"; // not copy: a link name

    // How wide a photo of a whole page is, near enough, so a small picture isn't blown up to the page's width.
    private const double PagePhotoWidth = 1600;

    /// <summary>One section of the owner's own reading, set as Plate sets a scanned book, starting on the page just opened.</summary>
    /// <param name="notes">What was written on these pages before, of whatever book.</param>
    /// <param name="from">Tells its notes' links from the other sections'.</param>
    /// <param name="places">Told where each line came out.</param>
    /// <returns>The number of the last page it took.</returns>
    public static int DrawOwn(SkiaPageLayout layout, OwnSection section, ReadingPlace place, IReadOnlyList<PenNote> notes, IReadOnlyList<BinderTab> tabs, int active, int page, int from, List<PrintedPage> places)
    {
        var kind = section.Key == OwnSection.Chapter ? PenKind.Bible : PenKind.Commentary;
        var written = PenNote.For(notes, kind, section.Title, place.Book, place.Chapter);
        var shown = section.Chapters.Where(BookOutline.Shows).ToList();
        var pages = SetPages(section, from, chapter => [.. written.Where(note => note.Part == shown.Count - 1 - chapter).Select(Ink)]);
        for (var i = 0; i < pages.Count; i++)
        {
            if (i > 0)
            {
                layout.NewPage();
            }

            layout.Footer = PageFurniture.Folio(pages.Count == 1 ? section.Folio : $"{section.Folio} · {Number(i + 1)} of {Number(pages.Count)}", Number(page + i));
            PageFurniture.DrawHeader(layout, section.Heading);
            PageFurniture.DrawBinder(layout, tabs, active, TabsTop(tabs), anchor: i == 0);
            // The setter draws in the tablet's own points; the board under it is scaled.
            layout.Canvas.Save();
            layout.Canvas.Scale(1 / layout.Sheet.Scale);
            pages[i].Draw(layout.Canvas);
            layout.Canvas.Restore();
            places.Add(new PrintedPage(page + i - 1, kind, section.Title, [.. pages[i].Lines.Select(line => Printed(line, section, shown, pages[i].Chapter, place))]));
        }

        return page + pages.Count - 1;
    }

    private static PrintedLine Printed(SetLine line, OwnSection section, IReadOnlyList<BookChapter> shown, int chapter, ReadingPlace place) => new(
        line.Top, line.Height, line.Baseline, line.Right, place.Book, place.Chapter, shown.Count - 1 - chapter, line.At,
        section.Key != OwnSection.Chapter ? PenPlaces.Commentary(section.Label, place.Book, place.Chapter, CommentaryCut.VerseAt(shown[chapter], line.Block, place.Book, place.Chapter))
            : line.Near.Length > 0 ? line.Near.Any(char.IsLetter) ? line.Near : PenPlaces.StudyNote(line.Near)
            : PenPlaces.Verse(place.Book, place.Chapter, line.At.Verse),
        [.. line.Words.Select(word => new PrintedWord(word.Left, word.Right, word.At.Verse, word.At.Nth))]);

    private static OldInk Ink(PenNote note) => new(note.At, note.OnText,
        [.. note.Strokes.Select(stroke => new InkLine([.. stroke.Points.Select(point => new SKPoint(point.X, point.Y))], stroke.Width, new SKColor(stroke.Color).WithAlpha(byte.MaxValue), stroke.IsHighlighter))],
        note.Date.ToString("MMM d, yyyy", System.Globalization.CultureInfo.InvariantCulture));

    /// <summary>How many pages a section takes.</summary>
    public static int Count(OwnSection section) => SetPages(section, 0).Count;

    private static IReadOnlyList<SetPage> SetPages(OwnSection section, int from, Func<int, IReadOnlyList<OldInk>>? ink = null) => BookDocument.SetPages(
        section.Chapters, new BookPictures(place => section.Pictures.GetValueOrDefault(place.Page), picture => WidthOf(section, picture)), from, PageFurniture.Signature.Deep, ink);

    // A picture read out of the epub is one wide, whatever its own dots; what is asked for is its page on that scale.
    private static double WidthOf(OwnSection section, int picture)
    {
        using var stream = new MemoryStream(section.Pictures.GetValueOrDefault(picture) ?? []);
        using var codec = SKCodec.Create(stream);
        return codec is null ? 0 : PagePhotoWidth / codec.Info.Width;
    }

    public static BinderTab Tab(MorningReading reading) => new(
        reading.Label, Destination,
        Cloth(ColorRole.Action), TabInk(ColorRole.Action));

    /// <summary>A tab's cloth, light enough that its name reads on it.</summary>
    public static SKColor Cloth(ColorRole role) => PaperPalette.ResolveRole(role, ColorTier.Fill, UiColorProfile.App);

    /// <summary>The name of the tab that is open, on the page's own ground.</summary>
    public static SKColor TabInk(ColorRole role) => PaperPalette.ResolveRole(role, ColorTier.Deep, UiColorProfile.App);

    /// <summary>The title page: the day, what the document holds and where, and who set it.</summary>
    public static void DrawTitle(SkiaPageLayout layout, DateOnly date, IReadOnlyList<ContentsLine> contents, IReadOnlyList<BinderTab> tabs)
    {
        PageFurniture.DrawBinder(layout, tabs, active: -1, TabsTop(tabs));
        var width = PageFurniture.ContentWidth(layout);
        var display = SkiaPageLayout.Serif(PaperTypeScale.Display, black: true);
        var heading = SkiaPageLayout.Serif(PaperTypeScale.Heading);

        layout.MoveTo(layout.PageHeight * 0.17);
        layout.DrawText(DayTitles.PageHeading(date), display, SkiaPageLayout.Margin, layout.Y, width, SkiaPageLayout.LineHeight(display), TextAlign.TopLeft);
        layout.Advance(SkiaPageLayout.LineHeight(display));
        layout.DrawText("Reading and prayer", heading, SkiaPageLayout.Margin, layout.Y, width, SkiaPageLayout.LineHeight(heading), TextAlign.TopLeft, SkiaPageLayout.InkSoft);
        layout.Advance(SkiaPageLayout.LineHeight(heading) + PassageGap);

        var name = SkiaPageLayout.Sans(PaperTypeScale.Body, bold: true);
        var about = SkiaPageLayout.Sans(PaperTypeScale.Body);
        var line = SkiaPageLayout.LineHeight(about, 1.2);
        var aboutLeft = SkiaPageLayout.Margin + width * 0.28;
        var aboutWidth = width * 0.64;
        Rule(layout, width);
        foreach (var row in contents)
        {
            var top = layout.Y;
            var y = top + RowPadding;
            layout.DrawText(row.Name, name, SkiaPageLayout.Margin, y, width, line, TextAlign.TopLeft);
            layout.DrawText(Number(row.Page), about, SkiaPageLayout.Margin, y, width, line, TextAlign.TopRight, SkiaPageLayout.InkSoft);
            var lines = SkiaText.Wrap(about, row.About, (float)aboutWidth);
            for (var i = 0; i < lines.Count; i++)
            {
                layout.DrawText(lines[i], about, aboutLeft, y + i * line, aboutWidth, line, TextAlign.TopLeft, SkiaPageLayout.InkSoft);
            }

            layout.MoveTo(y + lines.Count * line + RowPadding);
            layout.LinkTo(SkiaPageLayout.Margin, top, width, layout.Y - top, row.Destination);
            Rule(layout, width);
        }

        var label = SkiaPageLayout.Sans(PaperTypeScale.Label);
        var markTop = layout.BottomY - MarkSize;
        SheetFrame.Mark(layout.Canvas, (float)SkiaPageLayout.Margin, (float)markTop, (float)MarkSize);
        layout.DrawText($"Set and delivered by {PageFurniture.Signature.Name}", label, SkiaPageLayout.Margin + MarkSize + 8,
            markTop + (MarkSize - SkiaPageLayout.LineHeight(label)) / 2, width, SkiaPageLayout.LineHeight(label), TextAlign.TopLeft, SkiaPageLayout.InkSoft);
    }

    /// <summary>The plan's passages, starting on the page just opened. Returns the number of the last page they took.</summary>
    public static int Draw(SkiaPageLayout layout, DateOnly date, MorningReading reading, IReadOnlyList<BinderTab> tabs, int active, int page, List<PrintedPage> places)
    {
        var writer = new Writer(layout, DayTitles.PageHeading(date), reading.Label, tabs, active, page);
        writer.OpenPage(anchor: true);

        writer.Line(reading.Label, SkiaPageLayout.Serif(PaperTypeScale.Title), SkiaPageLayout.Ink);
        if (reading.Note.Length > 0)
        {
            writer.Paragraph(reading.Note, SkiaPageLayout.Sans(PaperTypeScale.Secondary), SkiaPageLayout.InkSoft);
        }

        layout.Advance(ParagraphGap);
        Rule(layout, PageFurniture.ContentWidth(layout));
        if (reading.Notice.Length > 0)
        {
            layout.Advance(ParagraphGap);
            writer.Paragraph(reading.Notice, SkiaPageLayout.Sans(PaperTypeScale.Body), SkiaPageLayout.InkSoft);
        }

        foreach (var passage in reading.Passages)
        {
            writer.Passage(passage);
        }

        if (reading.NamedLine.Length > 0)
        {
            layout.Advance(PassageGap);
            writer.Paragraph(reading.NamedLine, SkiaPageLayout.Sans(PaperTypeScale.Body), SkiaPageLayout.Ink);
        }

        if (reading.Copyright.Length > 0)
        {
            layout.Advance(PassageGap);
            writer.Paragraph(reading.Copyright, SkiaPageLayout.Sans(PaperTypeScale.Label), SkiaPageLayout.InkSoft);
        }

        places.AddRange(writer.Places);
        return writer.Page;
    }

    private static void Rule(SkiaPageLayout layout, double width) =>
        layout.DrawLine(SkiaPageLayout.Margin, layout.Y, SkiaPageLayout.Margin + width, layout.Y, SkiaPageLayout.Hairline, 0.7f);

    private static string Number(int page) => page.ToString(System.Globalization.CultureInfo.InvariantCulture);

    /// <summary>Flowed text over as many framed pages as it needs.</summary>
    private sealed class Writer(SkiaPageLayout layout, string title, string label, IReadOnlyList<BinderTab> tabs, int active, int page)
    {
        private static readonly SKFont Body = new(EmbeddedTypefaces.SerifRegular, PaperTypeScale.Body) { Edging = SKFontEdging.Antialias, Subpixel = true };
        private static readonly SKFont VerseNumber = SkiaPageLayout.Sans(PaperTypeScale.Label, bold: true);

        private readonly double width = PageFurniture.ContentWidth(layout);

        // Where each line of the passages came out, by the page it is on.
        private readonly List<(int Page, PrintedLine Line)> printed = [];
        private (int Book, int Chapter, int Verse)? at;

        public int Page { get; private set; } = page;

        public IEnumerable<PrintedPage> Places => printed.GroupBy(line => line.Page).Select(lines => new PrintedPage(lines.Key - 1, PenKind.Plan, "", [.. lines.Select(line => line.Line)]));

        /// <summary>The frame of the page that is open: only the first of the section is where its tab leads.</summary>
        public void OpenPage(bool anchor)
        {
            layout.Footer = PageFurniture.Folio(label, Number(Page));
            PageFurniture.DrawHeader(layout, title);
            PageFurniture.DrawBinder(layout, tabs, active, TabsTop(tabs), anchor);
            layout.Advance(ParagraphGap);
        }

        public void Line(string text, SKFont font, SKColor ink)
        {
            var height = SkiaPageLayout.LineHeight(font, 1.2);
            Need(height);
            layout.DrawText(text, font, SkiaPageLayout.Margin, layout.Y, width, height, TextAlign.TopLeft, ink);
            layout.Advance(height);
        }

        public void Paragraph(string text, SKFont font, SKColor ink)
        {
            foreach (var line in SkiaText.Wrap(font, text, (float)width))
            {
                Line(line, font, ink);
            }
        }

        public void Passage(PrintedPassage passage)
        {
            var heading = SkiaPageLayout.Serif(PaperTypeScale.Heading);
            var line = SkiaPageLayout.LineHeight(Body, BodySpacing);
            layout.Advance(PassageGap);
            // A passage's name never stands alone at the foot of a page.
            Need(SkiaPageLayout.LineHeight(heading, 1.2) + (passage.Paragraphs.Count > 0 ? 3 * line : 0));
            if (passage.IsPrimary)
            {
                var tag = SkiaPageLayout.Sans(PaperTypeScale.Label, bold: true);
                var drop = SkiaPageLayout.LineHeight(heading) - SkiaPageLayout.LineHeight(tag) - 2;
                layout.DrawText("Today’s primary reading", tag, SkiaPageLayout.Margin + layout.MeasureText(passage.Name, heading) + 12, layout.Y + drop, width,
                    SkiaPageLayout.LineHeight(tag), TextAlign.TopLeft, PageFurniture.Signature.Deep);
            }

            Line(passage.Name, heading, SkiaPageLayout.Ink);
            at = HeadingReference.Find(passage.Name, null, out _) is { } span ? (span.Book, span.FromChapter, 0) : null;
            for (var i = 0; i < passage.Paragraphs.Count; i++)
            {
                var paragraph = passage.Paragraphs[i];
                if (paragraph.Spaced || (i > 0 && !(IsPoetry(paragraph) && IsPoetry(passage.Paragraphs[i - 1]))))
                {
                    layout.Advance(ParagraphGap);
                }

                Set(paragraph, line);
            }
        }

        private static bool IsPoetry(ScriptureParagraph paragraph) => paragraph.Style is ScriptureStyle.Poetry or ScriptureStyle.PoetryInner;

        // A verse's number travels with its first word, and a word split between two runs of a verse is still one word.
        private void Set(ScriptureParagraph paragraph, double line)
        {
            var font = paragraph.Style == ScriptureStyle.Heading ? SkiaPageLayout.Sans(PaperTypeScale.Secondary) : Body;
            var ink = paragraph.Style == ScriptureStyle.Heading ? SkiaPageLayout.InkSoft : SkiaPageLayout.Ink;
            var indent = paragraph.Style switch { ScriptureStyle.Poetry => PoemIndent, ScriptureStyle.PoetryInner => 2 * PoemIndent, _ => 0 };
            // A line of a poem that turns over hangs further in than any line starts.
            var turned = indent > 0 ? 3 * PoemIndent : 0;
            var space = font.MeasureText(" ");
            var x = indent;
            var started = false;
            var words = new List<PrintedWord>();
            Need(line);
            foreach (var piece in paragraph.Pieces)
            {
                var number = piece.Number;
                foreach (var word in piece.Text.Split(' ', StringSplitOptions.RemoveEmptyEntries))
                {
                    var numberWidth = number is null ? 0 : VerseNumber.MeasureText(number) + 2;
                    var wide = numberWidth + font.MeasureText(word);
                    if (started && x + wide > width)
                    {
                        Printed(words, line, font);
                        layout.Advance(line);
                        Need(line);
                        x = turned;
                    }

                    if (number is not null)
                    {
                        Opened(number);
                        layout.DrawText(number, VerseNumber, SkiaPageLayout.Margin + x, layout.Y - VerseRise, numberWidth, line, TextAlign.TopLeft, PageFurniture.Signature.Deep);
                    }

                    layout.DrawText(word, font, SkiaPageLayout.Margin + x + numberWidth, layout.Y, wide, line, TextAlign.TopLeft, ink);
                    var left = (float)(SkiaPageLayout.Margin + x) * layout.Sheet.Scale;
                    words.Add(new PrintedWord(left, left + (float)wide * layout.Sheet.Scale, at?.Verse ?? 0, 0));
                    x += wide + space;
                    number = null;
                    started = true;
                }
            }

            Printed(words, line, font);
            layout.Advance(line);
        }

        // A passage that runs on into the next chapter begins its numbers again, "2" or "2:1".
        private void Opened(string number)
        {
            if (at is { } here && int.TryParse(number.Split(':')[^1], System.Globalization.CultureInfo.InvariantCulture, out var verse))
            {
                at = (here.Book, verse <= here.Verse && here.Chapter < BibleCanon.Books[here.Book].Verses.Count ? here.Chapter + 1 : here.Chapter, verse);
            }
        }

        private void Printed(List<PrintedWord> words, double line, SKFont font)
        {
            if (at is { } here && words.Count > 0)
            {
                var scale = layout.Sheet.Scale;
                var verse = words[0].Verse;
                // The verse a line begins in may be the last of the chapter before the one it ends in.
                var chapter = verse > here.Verse ? here.Chapter - 1 : here.Chapter;
                printed.Add((Page, new PrintedLine((float)layout.Y * scale, (float)line * scale, (float)(line + font.Size) / 2 * scale, (float)(SkiaPageLayout.Margin + width) * scale,
                    here.Book, chapter, 0, new WordPlace(verse, 0), PenPlaces.Verse(here.Book, chapter, verse), [.. words])));
            }

            words.Clear();
        }

        private void Need(double height)
        {
            if (layout.Y + height <= layout.BottomY)
            {
                return;
            }

            layout.NewPage();
            Page++;
            OpenPage(anchor: false);
        }
    }
}
