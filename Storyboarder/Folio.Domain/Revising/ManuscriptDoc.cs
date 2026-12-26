namespace Folio.Domain.Revising;

/// <summary>What the book's manuscript file is: a Google Doc Folio can write into, or any other file, which it can only read.</summary>
public enum DocKind
{
    GoogleDoc,
    File,
}

/// <summary>The Doc's text as it is now, laid out as Folio reads a manuscript, and the revision it was read at.</summary>
public sealed record DocText(string Text, string RevisionId)
{
    /// <summary>The Doc's formatting over the text, shown in the chapter editor and never written from the phone.</summary>
    public IReadOnlyList<StyleRun> Styles { get; init; } = [];
}

/// <summary>The formatting the chapter editor shows (board 6).</summary>
public enum DocStyle
{
    Italic,
    Bold,
    Heading,
}

/// <summary>A run of the text, <c>[Start, End)</c>, in one of the Doc's styles.</summary>
public sealed record StyleRun(int Start, int End, DocStyle Style);

/// <summary>How a write went.</summary>
public enum DocWriteOutcome
{
    /// <summary>Every change was written.</summary>
    Written,

    /// <summary>Nothing was written: a change's passage isn't in the Doc as it was, so it can't be placed.</summary>
    NotPlaced,

    /// <summary>There was nothing to write.</summary>
    NothingChanged,
}

/// <summary>A write's outcome, how many changes it made, and the Doc's text after it (as before it, when nothing was written).</summary>
public sealed record DocWrite(DocWriteOutcome Outcome, int Changes, string Text);

/// <summary>
/// The book's manuscript in Drive, read and written (the Folio card, boards 5 and 6). Only a Google Doc is
/// written to, and only the words that changed: a write is worked out from the text before and after, each change
/// placed in the Doc as it is when the write is made (<see cref="Anchor"/>), and nothing is written unless every
/// change finds its place.
/// </summary>
public interface IManuscriptDoc
{
    Task<DocKind> KindAsync(string fileId, string accessToken, CancellationToken cancellationToken);

    Task<DocText> ReadAsync(string fileId, string accessToken, CancellationToken cancellationToken);

    /// <summary>Writes into the Doc what changed between <paramref name="before"/> and <paramref name="after"/>.</summary>
    Task<DocWrite> WriteAsync(string fileId, string accessToken, string before, string after, CancellationToken cancellationToken);

    /// <summary>Makes a Google Doc copy of a manuscript file beside it, returning the new Doc's id and name.</summary>
    Task<(string Id, string Name)> ConvertAsync(string fileId, string accessToken, CancellationToken cancellationToken);
}
