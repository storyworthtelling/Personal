using Google.Apis.Docs.v1.Data;

namespace Folio.Infrastructure.External;

// Flattens a Google Docs document into plain text by concatenating the text runs of each paragraph, a horizontal
// rule or page break written as the scene-break divider line (R1). The text is DocMap's, so a passage of the stored
// manuscript is looked for in the Doc in exactly the shape it was stored in (the Folio card, boards 5 and 6).
public static class DocumentTextExtractor
{
    public static string Extract(Document document) => DocMap.From(document).Text;
}
