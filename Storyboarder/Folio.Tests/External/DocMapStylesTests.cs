using Folio.Domain.Revising;
using Folio.Infrastructure.External;
using Google.Apis.Docs.v1.Data;

namespace Folio.Tests.External;

// Board 6: the Doc's formatting (italics, bold, headings) is shown in the chapter editor, read where the Doc holds it.
public class DocMapStylesTests
{
    [Fact]
    public void ItalicsBoldAndHeadingsAreReadAsRunsOfTheText()
    {
        var document = new Document
        {
            Body = new Body
            {
                Content =
                [
                    Paragraph(1, "HEADING_1", ("Chapter 7\n", null)),
                    Paragraph(11, "NORMAL_TEXT", ("The ", null), ("cold", new TextStyle { Italic = true }), (" kiln.\n", new TextStyle { Bold = true })),
                ],
            },
        };

        var map = DocMap.From(document);

        Assert.Equal("Chapter 7\nThe cold kiln.\n", map.Text);
        Assert.Contains(new StyleRun(0, 10, DocStyle.Heading), map.Styles);
        Assert.Contains(new StyleRun(14, 18, DocStyle.Italic), map.Styles);
        Assert.Contains(new StyleRun(18, 25, DocStyle.Bold), map.Styles);
        Assert.Equal(3, map.Styles.Count);
    }

    private static StructuralElement Paragraph(int start, string style, params (string Text, TextStyle? Style)[] runs)
    {
        var elements = new List<ParagraphElement>();
        var at = start;
        foreach (var (text, textStyle) in runs)
        {
            elements.Add(new ParagraphElement { StartIndex = at, EndIndex = at + text.Length, TextRun = new TextRun { Content = text, TextStyle = textStyle } });
            at += text.Length;
        }

        return new StructuralElement
        {
            StartIndex = start,
            EndIndex = at,
            Paragraph = new Paragraph { Elements = elements, ParagraphStyle = new ParagraphStyle { NamedStyleType = style } },
        };
    }
}
