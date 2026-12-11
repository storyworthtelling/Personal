using Foreword.Domain.Post;

namespace Foreword.Domain.Interfaces;

/// <summary>What Post has added or changed that no page has listed yet, and the way to say a page listed it.</summary>
public interface IPostAddedLines
{
    IReadOnlyList<PostAddedLine> Waiting();

    void Printed(IEnumerable<string> ids);
}
