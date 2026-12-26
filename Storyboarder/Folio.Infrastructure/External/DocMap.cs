using System.Text;
using Folio.Domain.Revising;
using Folio.Domain.Text;
using Google.Apis.Docs.v1.Data;

namespace Folio.Infrastructure.External;

/// <summary>
/// A Google Doc's text as Folio reads a manuscript, with where each character is in the Doc.
///
/// <para>The text is exactly what ingest stored (<see cref="DocumentTextExtractor"/> reads it from here), so a
/// mark's passage is looked for in the same shape it was found in. A horizontal rule or page break is written as
/// a divider line that the Doc doesn't hold; those characters have no place in the Doc (-1), so no change may
/// touch them. A table is not read at all, which leaves a gap in the places: a change across one is refused
/// rather than written over the table.</para>
/// </summary>
public sealed class DocMap
{
    private readonly int[] places;

    private DocMap(string text, int[] places, int end, IReadOnlyList<StyleRun> styles)
    {
        Text = text;
        this.places = places;
        End = end;
        Styles = styles;
    }

    public string Text { get; }

    /// <summary>Where the text is italic, bold or a heading in the Doc, which the chapter editor shows.</summary>
    public IReadOnlyList<StyleRun> Styles { get; }

    /// <summary>The Doc's last index: the body's closing line break, which the Docs API won't let anything delete.</summary>
    public int End { get; }

    public static DocMap From(Document document)
    {
        var builder = new StringBuilder();
        var places = new List<int>();
        var styles = new List<StyleRun>();
        var end = 0;
        foreach (var element in document.Body?.Content ?? [])
        {
            end = Math.Max(end, element.EndIndex ?? 0);
            if (element.Paragraph?.Elements is null)
                continue;

            var paragraphStart = builder.Length;
            foreach (var part in element.Paragraph.Elements)
            {
                if (part.HorizontalRule is not null || part.PageBreak is not null)
                {
                    if (builder.Length > 0 && builder[^1] != '\n')
                        Add(builder, places, "\n", -1);
                    Add(builder, places, SceneBreak.Divider + "\n", -1);
                    continue;
                }

                var run = part.TextRun?.Content;
                if (string.IsNullOrEmpty(run))
                    continue;

                var runStart = builder.Length;
                Add(builder, places, run, part.StartIndex ?? -1);
                if (part.TextRun!.TextStyle?.Italic == true)
                    styles.Add(new StyleRun(runStart, builder.Length, DocStyle.Italic));
                if (part.TextRun.TextStyle?.Bold == true)
                    styles.Add(new StyleRun(runStart, builder.Length, DocStyle.Bold));
            }

            var named = element.Paragraph.ParagraphStyle?.NamedStyleType ?? string.Empty;
            if (builder.Length > paragraphStart
                && (named.StartsWith("HEADING_", StringComparison.Ordinal) || named is "TITLE" or "SUBTITLE"))
                styles.Add(new StyleRun(paragraphStart, builder.Length, DocStyle.Heading));
        }

        return new DocMap(builder.ToString(), [.. places], end, styles);
    }

    /// <summary>
    /// The Docs API requests that make <paramref name="edits"/> (in this text's coordinates), last first so each
    /// leaves the places of the ones before it alone; null when any of them can't be made exactly.
    /// </summary>
    public IList<Request>? Requests(IReadOnlyList<TextEdit> edits)
    {
        var requests = new List<Request>();
        foreach (var edit in edits.OrderByDescending(edit => edit.Start))
        {
            if (Place(edit) is not { } place)
                return null;

            if (place.DeleteEnd > place.At)
            {
                requests.Add(new Request
                {
                    DeleteContentRange = new DeleteContentRangeRequest
                    {
                        Range = new Google.Apis.Docs.v1.Data.Range { StartIndex = place.At, EndIndex = place.DeleteEnd },
                    },
                });
            }

            if (edit.Inserted.Length > 0)
            {
                requests.Add(new Request
                {
                    InsertText = new InsertTextRequest { Location = new Location { Index = place.At }, Text = edit.Inserted },
                });
            }
        }

        return requests;
    }

    // Where an edit goes in the Doc: the index it starts at, and where its deletion ends.
    private (int At, int DeleteEnd)? Place(TextEdit edit)
    {
        if (edit.Start < 0 || edit.End > places.Length || edit.End < edit.Start)
            return null;

        if (edit.End > edit.Start)
        {
            var first = places[edit.Start];
            if (first < 0)
                return null;
            for (var i = edit.Start + 1; i < edit.End; i++)
            {
                if (places[i] != first + (i - edit.Start))
                    return null;
            }

            var deleteEnd = first + (edit.End - edit.Start);
            return deleteEnd >= End ? null : (first, deleteEnd);
        }

        // A point: before the character it sits in front of, else just after the one behind it.
        if (edit.Start < places.Length && places[edit.Start] >= 0)
            return (places[edit.Start], places[edit.Start]);
        if (edit.Start > 0 && places[edit.Start - 1] >= 0 && places[edit.Start - 1] + 1 < End)
            return (places[edit.Start - 1] + 1, places[edit.Start - 1] + 1);
        return null;
    }

    private static void Add(StringBuilder builder, List<int> places, string text, int start)
    {
        builder.Append(text);
        for (var i = 0; i < text.Length; i++)
            places.Add(start < 0 ? -1 : start + i);
    }
}
