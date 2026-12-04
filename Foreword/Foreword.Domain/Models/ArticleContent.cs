namespace Foreword.Domain.Models;

public class ArticleContent
{
    public required string Title { get; init; }
    public required string Byline { get; init; }
    public required string Section { get; init; }
    public required IReadOnlyList<ContentBlock> Body { get; init; }

    /// <summary>
    /// The full text did not retrieve and this is the abstract standing in for it (bug B1).
    ///
    /// <para>It is on the page, in one plain line under the headline, because otherwise a
    /// two-sentence story looks like a short story rather than a failed download and the reader has
    /// no way to tell the difference. No decoration and no margin symbol — nothing to decode.</para>
    /// </summary>
    public bool AbstractOnly { get; init; }

    /// <summary>
    /// The page ended in NYT's "verifying access" notice, so what is here is only the part the page
    /// showed before it finished loading (or before it accepted the subscription). The notice itself
    /// is never kept as text.
    /// </summary>
    public bool Cut { get; init; }
}
