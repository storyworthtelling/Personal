using Foreword.Domain.Post;

namespace Foreword.Domain.Interfaces;

/// <summary>What Post has added or changed that no page has listed yet, and the way to say a page listed it.</summary>
public interface IPostAddedLines
{
    IReadOnlyList<PostAddedLine> Waiting();

    void Printed(IEnumerable<string> ids);

    /// <summary>Remembers which of Post's changes a page offered a box for, in box order, for the read of that page the next day.</summary>
    void Shown(DateOnly date, IReadOnlyList<string> undoableIds);

    ShownPostLines? ShownOn(DateOnly date);

    /// <summary>Says the page shown has been read, so it is never read twice.</summary>
    void ReadBack();
}

/// <summary>Reads a page for the boxes the pen marked. The reply is the model's, shaped as <see cref="UndoMarks.Parse"/> reads it.</summary>
public interface IUndoMarkReader
{
    Task<string> ReadAsync(byte[] page, int boxes, CancellationToken cancellationToken);
}

/// <summary>Asks Post to take back the changes with these ids. Fire and forget: Post absent is the ordinary case.</summary>
public interface IPostUndoRequests
{
    void Request(IReadOnlyList<string> changeIds);
}
