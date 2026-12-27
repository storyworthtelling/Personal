using Codex.Domain.Charts;
using Codex.Domain.Music;
using SkiaSharp;
using Storyworthtelling.Paper;
using Storyworthtelling.Paper.Binder;

namespace Codex.ChartPaper;

/// <summary>A chart bound for the reMarkable.</summary>
public sealed record BoundChart(byte[] Pdf, int Pages);

/// <summary>
/// A chart on the reMarkable's own pages (the owner's approved board 13), in the frame every document there wears: a tab for
/// each part ticked, the written parts as many lines to a page as fit, the chords one column with each over its word, and
/// the fingerings on a page of their own, guitar first. A section of the words is never split between two pages.
/// </summary>
public static class ChartDocument
{
    private static readonly SheetSignature Signature =
        new("score", AppIdentityTokens.ScoreMark, AppIdentityTokens.ScoreGround, AppIdentityTokens.ScoreDeep);

    // Read on a music stand, so the page is set in the tablet's own points; the frame is the shared board, scaled onto it.
    private static readonly TabletSheet Frame = SheetFrame.LetterBoard;
    private static readonly float Left = SheetFrame.Margin * Frame.Scale;
    private static readonly float Right = BinderStrip.ContentRight(Frame.DesignWidth) * Frame.Scale;
    private static readonly float Foot = SheetFrame.ContentBottom(Frame) * Frame.Scale;
    private static float Width => Right - Left;

    private const float PianoSpace = 5f;
    private const float LineSpace = 5.6f;
    private const float SystemsApart = 12;
    private const float SectionsApart = 9;
    private const float LinesApart = 5;
    private const float Inset = 30;
    private const float WordApart = 4;
    private const float BarWidth = 62;
    private const float BarHeight = 16;
    private const float BarPadding = 8;
    private const int GuitarAcross = 3;
    private const int PianoAcross = 3;
    private const float KeyboardsApart = 12;
    private const float KeyboardShape = 0.34f; // its height for its width
    private const float BlackLength = 0.6f;
    private const float Hairline = 0.6f;

    /// <summary>Something drawn whole: how tall it is, and how to draw it from its top.</summary>
    private sealed record Block(float Height, Action<SKCanvas, float> Draw);

    /// <summary>Blocks that stay on one page when a page can hold them, and the space after them.</summary>
    private sealed record Group(IReadOnlyList<Block> Blocks, float After);

    private sealed record Page(TabletPart Part, int Number, int Of, IReadOnlyList<(Block Block, float Top)> Placed);

    /// <param name="parts">The parts ticked, in any order; at least one.</param>
    public static BoundChart Bind(SongChart chart, Lyrics words, string title, string artist, IReadOnlyList<TabletPart> parts)
    {
        var bound = TabletPages.Parts(chart).Where(parts.Contains).ToList();
        if (bound.Count == 0)
        {
            throw new ArgumentException("Choose at least one part.", nameof(parts));
        }

        var (name, by) = (ChartLettering.InWords(title), ChartLettering.InWords(artist));
        var tabs = bound.Select(part => new BinderTab(part.ToString(), $"chart-{part}", Signature.Cloth, Signature.Deep)).ToList();
        var pages = bound.SelectMany(part => Paged(part, Content(chart, words, part))).ToList();
        using var sink = new VectorPdfSink(title: name);
        for (var at = 0; at < pages.Count; at++)
        {
            var page = pages[at];
            var canvas = sink.BeginPage(RemarkablePage.Width, RemarkablePage.Height);
            SheetFrame.Clear(canvas);
            canvas.Save();
            canvas.Scale(Frame.Scale);
            SheetFrame.Header(canvas, Frame, name, Signature);
            SheetFrame.Binder(canvas, Frame, tabs, bound.IndexOf(page.Part), anchor: page.Number == 1);
            SheetFrame.Folio(canvas, Frame, TabletPages.Foot(TabletPages.Name(page.Part, words.Timed, Sketch.Is(chart)), page.Number, page.Of), at + 1);
            canvas.Restore();

            Underline(canvas, chart, by, page.Part);
            foreach (var (block, top) in page.Placed)
            {
                block.Draw(canvas, top);
            }
            sink.EndPage();
        }
        return new BoundChart(sink.Close(), pages.Count);
    }

    // ---- The page ----

    private static readonly float LineTop =
        (SheetFrame.Margin + SheetFrame.HeaderHeight + SheetFrame.RuleHeight + (2 * SheetFrame.RuleGap)) * Frame.Scale;

    private static float Top => LineTop + SheetFrame.LineHeight(Small) + 10;

    private static readonly SKFont Small = SheetFrame.Sans(PaperTypeScale.Secondary);
    private static readonly SKFont SmallBold = SheetFrame.Sans(PaperTypeScale.Secondary, bold: true);
    private static readonly SKFont Words = SheetFrame.Sans(PaperTypeScale.Body);
    private static readonly SKFont Chords = SheetFrame.Sans(PaperTypeScale.Body, bold: true);
    private static readonly SKFont Heading = SheetFrame.Serif(PaperTypeScale.Heading);

    private static void Underline(SKCanvas canvas, SongChart chart, string artist, TabletPart part)
    {
        var baseline = LineTop + Ascent(Small);
        ChartLettering.Draw(canvas, TabletPages.Line(chart, artist, part), Left, baseline, Small, SheetFrame.InkSoft);
        if (part == TabletPart.Chords)
        {
            var key = TabletPages.KeyAndCapo(chart);
            ChartLettering.Draw(canvas, key, Right - ChartLettering.Measure(key, SmallBold), baseline, SmallBold, SheetFrame.Ink);
        }
    }

    private static List<Page> Paged(TabletPart part, IReadOnlyList<Group> groups)
    {
        var pages = new List<List<(Block, float)>> { new() };
        var y = Top;
        foreach (var group in groups)
        {
            var tall = group.Blocks.Sum(block => block.Height);
            if (y + tall > Foot && pages[^1].Count > 0 && tall <= Foot - Top)
            {
                Turn();
            }
            foreach (var block in group.Blocks)
            {
                if (y + block.Height > Foot && pages[^1].Count > 0)
                {
                    Turn();
                }
                pages[^1].Add((block, y));
                y += block.Height;
            }
            y += group.After;
        }
        return [.. pages.Select((placed, at) => new Page(part, at + 1, pages.Count, placed))];

        void Turn()
        {
            pages.Add([]);
            y = Top;
        }
    }

    private static IReadOnlyList<Group> Content(SongChart chart, Lyrics words, TabletPart part) => part switch
    {
        TabletPart.Piano when Sketch.Is(chart) => Sketched(chart),
        TabletPart.Piano => Systems(ScoreParts.Piano(chart, words), PianoSpace),
        TabletPart.Bass => Systems(ScoreParts.Bass(chart), LineSpace),
        TabletPart.Sax => Systems(ScoreParts.Alto(chart), LineSpace),
        TabletPart.Fingerings => Fingerings(chart),
        _ => [.. LeadSheet.Of(chart, words).Select(Section)],
    };

    private static List<Group> Systems(WrittenScore score, float space)
    {
        var painter = new ScorePainter(space);
        return
        [
            .. ScoreEngraver.Engrave(score, Width / space, painter.Measure).Select(system => new Group(
                [new Block(ScorePainter.Height(system, space), (canvas, top) => painter.Draw(canvas, system, Left, top))], SystemsApart)),
        ];
    }

    // A section's name stays with the first line under it.
    private static List<Group> Sketched(SongChart chart)
    {
        var grids = BarGrid.Of(chart);
        var groups = new List<Group>();
        foreach (var section in Sketch.Of(chart))
        {
            var name = chart.Sections[section.Section].Name;
            if (section.Music is not { } music)
            {
                groups.Add(Section(new LeadSection(name, false, [], LeadSheet.Bars(chart, grids[section.Section], ChartPart.Piano))));
                continue;
            }

            var systems = Systems(music, PianoSpace);
            groups.Add(systems[0] with { Blocks = Kept([Name(name, Left), .. systems[0].Blocks]) });
            groups.AddRange(systems.Skip(1));
        }
        return groups;
    }

    // ---- Words and chords ----

    private static Group Section(LeadSection section)
    {
        var left = Left + (section.Inset ? Inset : 0);
        List<Block> blocks =
        [
            Name(section.Name, left),
            .. section.Lines.SelectMany(line => Wrapped(line, Right - left)).Select(line => Line(line, left)),
            .. section.Bars.Select(row => Bars(row, left)),
        ];
        return new Group(Kept(blocks), SectionsApart);
    }

    private static Block Name(string name, float left) => new(SheetFrame.LineHeight(Small) + 1, (canvas, top) =>
        ChartLettering.Draw(canvas, name, left, top + Ascent(Small), Small, SheetFrame.InkSoft));

    // A name is never left at the foot of a page without the line under it.
    private static List<Block> Kept(List<Block> blocks) => blocks.Count < 2 ? blocks :
    [
        new Block(blocks[0].Height + blocks[1].Height, (canvas, top) =>
        {
            blocks[0].Draw(canvas, top);
            blocks[1].Draw(canvas, top + blocks[0].Height);
        }),
        .. blocks.Skip(2),
    ];

    private static float Wide(LeadPiece piece) => Math.Max(
        piece.Text.Length == 0 ? 0 : Words.MeasureText(piece.Text + " "),
        piece.Chord.Length == 0 ? 0 : ChartLettering.Measure(piece.Chord, Chords) + WordApart);

    // A line too long for the page goes on under itself, cut between words.
    private static List<List<LeadPiece>> Wrapped(LeadLine line, float room)
    {
        var rows = new List<List<LeadPiece>> { new() };
        var used = 0f;
        foreach (var piece in line.Pieces.SelectMany(piece => Wide(piece) <= room ? [piece] : ByWord(piece)))
        {
            var wide = Wide(piece);
            if (used + wide > room && rows[^1].Count > 0)
            {
                rows.Add([]);
                used = 0;
            }
            rows[^1].Add(piece);
            used += wide;
        }
        return rows;

        static IEnumerable<LeadPiece> ByWord(LeadPiece piece) =>
            piece.Text.Split(' ').Select((word, at) => new LeadPiece(at == 0 ? piece.Chord : string.Empty, word));
    }

    private static Block Line(List<LeadPiece> pieces, float left)
    {
        var over = pieces.Any(piece => piece.Chord.Length > 0) ? Chords.Size : 0;
        var under = pieces.Any(piece => piece.Text.Length > 0) ? Words.Size : 0;
        return new Block(over + under + LinesApart, (canvas, top) =>
        {
            var x = left;
            foreach (var piece in pieces)
            {
                ChartLettering.Draw(canvas, piece.Chord, x, top + Ascent(Chords), Chords, SheetFrame.Ink);
                ChartLettering.Draw(canvas, piece.Text, x, top + over + Ascent(Words), Words, SheetFrame.Ink);
                x += Wide(piece);
            }
        });
    }

    private static Block Bars(IReadOnlyList<string> row, float left)
    {
        var wide = Math.Max(BarWidth, row.Max(bar => ChartLettering.Measure(bar, Chords)) + (2 * BarPadding));
        wide = Math.Min(wide, (Right - left) / BarGrid.BarsInALine);
        return new Block(BarHeight, (canvas, top) =>
        {
            using var rule = Stroke(SheetFrame.Ink, 1);
            for (var at = 0; at <= row.Count; at++)
            {
                var x = left + (at * wide);
                canvas.DrawLine(x, top + 1, x, top + BarHeight - 2, rule);
                if (at < row.Count)
                {
                    using var fitted = Fitted(row[at], Chords, wide - (1.5f * BarPadding));
                    ChartLettering.Draw(canvas, row[at], x + BarPadding, top + Ascent(Chords) - 1, fitted, SheetFrame.Ink);
                }
            }
        });
    }

    // Several chords in one bar are set smaller rather than run over the next.
    private static SKFont Fitted(string text, SKFont font, float room)
    {
        var wide = ChartLettering.Measure(text, font);
        return new SKFont(font.Typeface, wide <= room ? font.Size : font.Size * room / wide) { Edging = font.Edging, Subpixel = true };
    }

    // ---- Fingerings ----

    private static List<Group> Fingerings(SongChart chart)
    {
        var capo = ChartPages.CapoOf(chart);
        var used = ChartPages.Used(chart);
        var positions = PianoHands.Positions(used);
        var shapesIn = chart.PlayedKey.Moved(-capo);
        var guitar = used.Select(chord => chord.Moved(-capo)).Chunk(GuitarAcross).Select(row => GuitarRow(row, shapesIn)).ToList();
        var piano = used.Select((chord, at) => (Chord: chord, Shape: capo == 0 ? string.Empty : chord.Moved(-capo).Name(shapesIn), Held: positions[at]))
            .Chunk(PianoAcross).Select(row => PianoRow(row, chart.PlayedKey)).ToList();
        // Each row can turn the page on its own, with the heading kept to the first.
        return
        [
            .. Kept([Title("Guitar"), .. guitar]).Select(row => new Group([row], 8)),
            .. Kept([Title("Piano"), .. piano]).Select(row => new Group([row], 10)),
        ];

        static Block Title(string said) => new(SheetFrame.LineHeight(Heading) + 6, (canvas, top) =>
            ChartLettering.Draw(canvas, said, Left, top + Ascent(Heading), Heading, SheetFrame.Ink));
    }

    private static readonly SKColor Finger = PaperPalette.ResolveRole(ColorRole.InProgress, ColorTier.Mark, UiColorProfile.App);
    private static readonly SKColor Held = PaperPalette.ResolveRole(ColorRole.InProgress, ColorTier.Fill, UiColorProfile.App);

    private static Block GuitarRow(IReadOnlyList<Chord> row, MusicKey key)
    {
        var name = SheetFrame.LineHeight(Heading);
        return new Block(name + FretDiagram.Height, (canvas, top) =>
        {
            for (var at = 0; at < row.Count; at++)
            {
                var middle = Left + ((at + 0.5f) * Width / GuitarAcross);
                var said = row[at].Name(key);
                ChartLettering.Draw(canvas, said, middle - (ChartLettering.Measure(said, Heading) / 2), top + Ascent(Heading), Heading, SheetFrame.Ink);
                Frets(canvas, GuitarShapes.For(row[at]), middle - FretDiagram.Left - (2.5f * FretDiagram.Across), top + name);
            }
        });
    }

    private static void Frets(SKCanvas canvas, GuitarShape shape, float left, float top)
    {
        canvas.Save();
        canvas.Translate(left, top);
        using var line = Stroke(SheetFrame.InkSoft, 0.8f);
        using var nut = Stroke(SheetFrame.Ink, 2.4f);
        using var finger = new SKPaint { Color = Finger, IsAntialias = true };
        var (right, foot) = (FretDiagram.Left + (5 * FretDiagram.Across), FretDiagram.Top + (FretDiagram.Frets * FretDiagram.Down));
        for (var fret = 0; fret <= FretDiagram.Frets; fret++)
        {
            var y = FretDiagram.Top + (fret * FretDiagram.Down);
            canvas.DrawLine(FretDiagram.Left, y, right, y, fret == 0 && shape.TopFret == 1 ? nut : line);
        }
        if (shape.TopFret > 1)
        {
            var said = $"{shape.TopFret}";
            ChartLettering.Draw(canvas, said, FretDiagram.Left - 7 - SmallBold.MeasureText(said), FretDiagram.Top + (FretDiagram.Down / 2) + (SmallBold.Size / 3), SmallBold, SheetFrame.Ink);
        }
        for (var at = 0; at < shape.Frets.Count; at++)
        {
            var (x, fret, arm) = (FretDiagram.Left + (at * FretDiagram.Across), shape.Frets[at], FretDiagram.Ring);
            canvas.DrawLine(x, FretDiagram.Top, x, foot, line);
            if (fret == GuitarShape.Muted)
            {
                canvas.DrawLine(x - arm, FretDiagram.RingY - arm, x + arm, FretDiagram.RingY + arm, line);
                canvas.DrawLine(x + arm, FretDiagram.RingY - arm, x - arm, FretDiagram.RingY + arm, line);
            }
            else if (fret == 0)
            {
                canvas.DrawCircle(x, FretDiagram.RingY, arm, line);
            }
            else
            {
                canvas.DrawCircle(x, FretDiagram.DotY(shape, fret), FretDiagram.Dot, finger);
            }
        }
        canvas.Restore();
    }

    private static Block PianoRow(IReadOnlyList<(Chord Chord, string Shape, IReadOnlyList<int> Held)> row, MusicKey key)
    {
        var wide = (Width - ((PianoAcross - 1) * KeyboardsApart)) / PianoAcross;
        var (name, tall, notes) = (SheetFrame.LineHeight(Heading) + 2, wide * KeyboardShape, SheetFrame.LineHeight(Small) + 3);
        return new Block(name + tall + notes, (canvas, top) =>
        {
            for (var at = 0; at < row.Count; at++)
            {
                var x = Left + (at * (wide + KeyboardsApart));
                var end = ChartLettering.Draw(canvas, row[at].Chord.Name(key), x, top + Ascent(Heading), Heading, SheetFrame.Ink);
                ChartLettering.Draw(canvas, row[at].Shape, end + 6, top + Ascent(Heading), Small, SheetFrame.InkSoft);
                Keys(canvas, row[at].Held, new SKRect(x, top + name, x + wide, top + name + tall));
                ChartLettering.Draw(canvas, ChartPages.Notes(row[at].Chord, key, row[at].Held), x, top + name + tall + 3 + Ascent(Small), Small, SheetFrame.InkSoft);
            }
        });
    }

    private static void Keys(SKCanvas canvas, IReadOnlyList<int> held, SKRect box)
    {
        using var line = Stroke(SheetFrame.InkSoft, Hairline);
        using var fill = new SKPaint { IsAntialias = true };
        foreach (var key in PianoHands.Keyboard)
        {
            var down = held.Contains(key.Pitch);
            var left = box.Left + ((float)key.Left * box.Width);
            var shape = new SKRect(left, box.Top, left + ((float)key.Width * box.Width), key.Black ? box.Top + (box.Height * BlackLength) : box.Bottom);
            fill.Color = key.Black ? down ? Finger : SheetFrame.Ink : down ? Held : SheetFrame.Ground;
            canvas.DrawRect(shape, fill);
            if (!key.Black)
            {
                canvas.DrawRect(shape, line);
            }
            if (down)
            {
                // A dot too: in the greys of a tablet with no color, a held black key is as dark as the rest.
                fill.Color = key.Black ? SheetFrame.Ground : SheetFrame.Ink;
                canvas.DrawCircle(shape.MidX, shape.Bottom - (key.Black ? 4.5f : 5), 1.7f, fill);
            }
        }
    }

    private static float Ascent(SKFont font)
    {
        font.GetFontMetrics(out var metrics);
        return -metrics.Ascent;
    }

    private static SKPaint Stroke(SKColor colour, float width) => new() { Color = colour, StrokeWidth = width, IsAntialias = true, IsStroke = true };
}
