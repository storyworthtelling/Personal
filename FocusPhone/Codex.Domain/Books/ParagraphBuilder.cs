using System.Text;

namespace Codex.Domain.Books;

/// <summary>
/// Joins lines back into paragraphs. A line ends a paragraph when the next line's first word would have fitted on it, and a
/// line starts one when it is indented and the line after it isn't, or when there is white above it.
/// </summary>
internal sealed class ParagraphBuilder(Vocabulary vocabulary, double body)
{
    private const double Indented = 0.6;
    private const double IndentedPastMark = 1.1;
    private const double White = 1.45;
    private const double SmallType = 0.92;

    public List<BookBlock> Build(IReadOnlyList<FlowLine> lines)
    {
        var blocks = new List<BookBlock>();
        var kinds = Kinds(lines);
        for (var from = 0; from < lines.Count;)
        {
            var to = from + 1;
            while (to < lines.Count && !Starts(lines, kinds, to))
            {
                to++;
            }
            blocks.Add(new BookBlock(kinds[from], Pieces(lines, from, to, kinds[from] == BlockKind.Poem), lines[from].Page));
            from = to;
        }
        return blocks;
    }

    /// <summary>A heading's words, with any note it cites.</summary>
    public IReadOnlyList<TextPiece> Heading(FlowLine line) => Pieces([line], 0, 1, false);

    private bool Starts(IReadOnlyList<FlowLine> lines, BlockKind[] kinds, int at)
    {
        var (before, line) = (lines[at - 1], lines[at]);
        if (line.Shape is { } shape)
        {
            return shape.Starts || kinds[at] != kinds[at - 1];
        }
        if (kinds[at] != kinds[at - 1])
        {
            return true;
        }
        var white = line.Placed.Above > line.Leading * White;
        if (kinds[at] == BlockKind.Poem || white)
        {
            return white;
        }
        // Inside a quotation set in from the margins, every line is indented and every line stops short.
        if (kinds[at] == BlockKind.Quotation)
        {
            var (from, to) = (at, at);
            while (from > 0 && kinds[from - 1] == BlockKind.Quotation)
            {
                from--;
            }
            while (to < lines.Count && kinds[to] == BlockKind.Quotation)
            {
                to++;
            }
            return Ended([before, line], lines.Skip(from).Take(to - from).Min(held => held.Placed.Slack)) > 0;
        }
        if (before.EndsEarlyBefore(line))
        {
            return true;
        }
        if (!IsIndented(line))
        {
            return false;
        }
        return at + 1 >= lines.Count || line.EndsEarlyBefore(lines[at + 1])
            || lines[at + 1].Placed.Indent < line.Placed.Indent - line.Size * 0.4 || Finished(before.Text);
    }

    // A mark that didn't fit on the line before stands ahead of the first word, and pushes it in a little.
    private static bool IsIndented(FlowLine line) =>
        line.Placed.Indent > line.Size * (line.Placed.Line.Words[0].Lead.Length > 0 ? IndentedPastMark : Indented)
        && line.Placed.Indent < (line.Placed.Edge - line.Placed.Margin) * 0.4;

    internal static bool Finished(string text) => text.TrimEnd('”', '’', '"', '\'', ')') is { Length: > 0 } bare && bare[^1] is '.' or '!' or '?' or ':' or '—';

    // Runs of lines set in from the margin alike are a quotation when they fill their measure and a poem when they don't. Talk
    // looks like a poem, one short indented line after another, but it opens with quotation marks and ends its sentences.
    private BlockKind[] Kinds(IReadOnlyList<FlowLine> lines)
    {
        if (lines.Count > 0 && lines.All(line => line.Shape is not null))
        {
            return lines.Select(line => line.Shape!.Kind).ToArray();
        }
        var kinds = new BlockKind[lines.Count];
        for (var from = 0; from < lines.Count;)
        {
            var to = from + 1;
            // A short last line can come out small, but it goes on from the one above.
            if (lines[from].Size < body * SmallType
                && (from == 0 || kinds[from - 1] == BlockKind.Quotation || lines[from].Placed.Above > lines[from].Leading * White || lines[from - 1].EndsEarlyBefore(lines[from])))
            {
                while (to < lines.Count && lines[to].Size < body * SmallType)
                {
                    to++;
                }
                Array.Fill(kinds, BlockKind.Quotation, from, to - from);
                from = to;
                continue;
            }
            if (!IsIndented(lines[from]))
            {
                from++;
                continue;
            }

            bool Apart(int at) => lines[at].Placed.Above > lines[at].Leading * White;
            bool Alike(int at) => Math.Abs(lines[at].Placed.Indent - lines[from].Placed.Indent) < lines[at].Size * 0.4;

            // A poem's lines can step in and out; past white, only one that starts where the poem did goes on with it.
            while (to < lines.Count && IsIndented(lines[to]) && Math.Abs(lines[to].Placed.Indent - lines[from].Placed.Indent) < lines[to].Size * 2.5
                && (!Apart(to) || Alike(to)))
            {
                to++;
            }
            if (IsPoem(lines, from, to))
            {
                Array.Fill(kinds, BlockKind.Poem, from, to - from);
                from = to;
                continue;
            }

            to = from + 1;
            while (to < lines.Count && Alike(to) && !Apart(to))
            {
                to++;
            }
            if (IsQuotation(lines, from, to))
            {
                Array.Fill(kinds, BlockKind.Quotation, from, to - from);
            }
            from = to;
        }

        // A sentence cut by the page's turn goes on as what it was, however few of its lines are on the new page.
        for (var i = 1; i < lines.Count; i++)
        {
            if (kinds[i - 1] == BlockKind.Quotation && kinds[i] == BlockKind.Paragraph && lines[i].Page != lines[i - 1].Page
                && !Finished(lines[i - 1].Text) && Math.Abs(lines[i].Placed.Indent - lines[i - 1].Placed.Indent) < lines[i].Size)
            {
                kinds[i] = BlockKind.Quotation;
            }
        }
        return kinds;
    }

    private static bool IsPoem(IReadOnlyList<FlowLine> lines, int from, int to)
    {
        var run = lines.Skip(from).Take(to - from).ToList();
        if (run.Count < 3 || OpensInTalk(run) * 2 >= run.Count || run.Count(line => Finished(line.Text)) * 2 > run.Count)
        {
            return false;
        }
        // Set in alike from both edges is a quotation; a poem's longest line stops well short, or its lines stop where they like.
        var inset = run.Min(line => line.Placed.Slack);
        return inset > run.Min(line => line.Placed.Indent) + run[0].Size * 5 || Ended(run, inset) * 2 > run.Count - 1;
    }

    // Set in from both edges alike, or from the left alone for several lines together.
    private static bool IsQuotation(IReadOnlyList<FlowLine> lines, int from, int to)
    {
        var run = lines.Skip(from).Take(to - from).ToList();
        if (run.Count < 2 || OpensInTalk(run) * 2 >= run.Count)
        {
            return false;
        }
        var inset = run.Min(line => line.Placed.Slack);
        return Ended(run, inset) == 0 && (run.Count >= 3 || inset > run[0].Size * 0.8);
    }

    // The lines that stop although the next one's first word had room.
    private static int Ended(IReadOnlyList<FlowLine> run, double inset) =>
        run.SkipLast(1).Where((line, i) => line.Placed.Slack - inset > run[i + 1].Placed.Line.Words[0].Box.Width + line.Size * 0.6).Count();

    private static int OpensInTalk(IEnumerable<FlowLine> run) =>
        run.Count(line => line.Text.Length > 0 && line.Text[0] is '“' or '"' or '‘' or '\'' or '—');

    private List<TextPiece> Pieces(IReadOnlyList<FlowLine> lines, int from, int to, bool poem)
    {
        var pieces = new List<TextPiece>();
        var text = new StringBuilder();
        void Flush()
        {
            if (text.Length > 0)
            {
                pieces.Add(new TextPiece(PieceOfText.Words, text.ToString()));
                text.Clear();
            }
        }

        var glued = true;
        for (var i = from; i < to; i++)
        {
            var words = lines[i].Words;
            for (var w = 0; w < words.Count; w++)
            {
                var word = words[w];
                if (word.Verse is { } verse)
                {
                    if (!glued)
                    {
                        text.Append(' ');
                    }
                    glued = true;
                    Flush();
                    pieces.Add(new TextPiece(PieceOfText.Verse, $"{verse}"));
                }
                if (word.Cut)
                {
                    // Words side by side that nobody could read are one picture.
                    var last = w;
                    while (last + 1 < words.Count && words[last + 1].Cut && words[last].NoteId is null)
                    {
                        last++;
                    }
                    var run = words.GetRange(w, last - w + 1);
                    var line = lines[i].Placed.Line.Box;
                    if (!glued)
                    {
                        text.Append(' ');
                    }
                    glued = false;
                    Flush();
                    pieces.Add(new TextPiece(PieceOfText.Cut, string.Join(' ', run.Select(cut => cut.Text)),
                        new PagePlace(lines[i].Page, new Box(run[0].Read.Box.Left, line.Top, run[^1].Read.Box.Right, line.Bottom))));
                    if (words[last].NoteId is { } cited)
                    {
                        pieces.Add(new TextPiece(PieceOfText.Note, cited));
                    }
                    w = last;
                    continue;
                }
                var value = word.Text;
                if (!glued)
                {
                    text.Append(' ');
                }
                glued = false;

                var broken = w == words.Count - 1 && i + 1 < to && (!poem || lines[i + 1].Shape is { GoesOn: true }) && word.NoteId is null && !lines[i + 1].Words[0].Cut && Vocabulary.EndsBroken(value);
                if (broken)
                {
                    var next = lines[i + 1].Words[0];
                    next.Text = vocabulary.Join(value, next.Text);
                    glued = true;
                    continue;
                }
                text.Append(value);
                if (word.NoteId is { } note)
                {
                    Flush();
                    pieces.Add(new TextPiece(PieceOfText.Note, note));
                }
            }
            if (poem && i + 1 < to && lines[i + 1].Shape is not { GoesOn: true })
            {
                Flush();
                pieces.Add(new TextPiece(PieceOfText.LineEnd, ""));
                glued = true;
            }
        }
        Flush();
        return pieces;
    }
}
