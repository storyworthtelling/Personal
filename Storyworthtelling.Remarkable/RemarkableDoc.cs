using Storyworthtelling.Remarkable.Ink;

namespace Storyworthtelling.Remarkable;

// A document retrieved from the reMarkable cloud, flattened to PDF (annotations included
// when the cloud can render them).
public class RemarkableDoc
{
    public required string Id { get; init; }
    public required string Title { get; init; }
    public required byte[] PdfBytes { get; init; }

    /// <summary>The pen strokes on it, already drawn on <see cref="PdfBytes"/>; empty when the cloud didn't keep them apart.</summary>
    public IReadOnlyList<WrittenPage> Written { get; init; } = [];
}
