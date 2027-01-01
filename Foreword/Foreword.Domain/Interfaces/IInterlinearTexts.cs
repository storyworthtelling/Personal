using Foreword.Domain.Reading;

namespace Foreword.Domain.Interfaces;

/// <summary>The Bible in its own languages, a word at a time.</summary>
public interface IInterlinearTexts
{
    /// <summary>A chapter with the Septuagint beside its Hebrew when that is here. Throws when the text isn't on the phone and can't be fetched.</summary>
    Task<InterlinearChapter?> ChapterAsync(int book, int chapter, CancellationToken cancellationToken);

    /// <summary>Brings a book's text to the phone ahead of the day it is wanted. Never throws for a failed fetch.</summary>
    Task PrepareAsync(int book, CancellationToken cancellationToken);
}

/// <summary>The Septuagint, which the owner has to ask for once.</summary>
public interface ISeptuagint
{
    /// <summary>A chapter's Greek by the verses of an English Bible; null when the Septuagint isn't here.</summary>
    Task<IReadOnlyDictionary<int, IReadOnlyList<InterlinearWord>>?> ChapterAsync(int book, int chapter, CancellationToken cancellationToken);
}
