using Foreword.Domain.Reading;

namespace Foreword.Domain.Interfaces;

/// <summary>A picture of what the owner wrote on one verse's lines.</summary>
/// <param name="Place">"Genesis 1:5".</param>
/// <param name="Corrected">What the owner put an earlier reading right to, when they did.</param>
public sealed record HandwrittenVerse(string Place, byte[] Png, string? Corrected)
{
    public override string ToString() => VerseTranslation.Withheld;
}

/// <summary>Reads the owner's handwritten translation into text. It is given the translation's own lines and nothing else of a page.</summary>
public interface ITranslationReader
{
    /// <summary>False with no key on the phone, when the handwriting stands for itself.</summary>
    bool IsReady { get; }

    /// <summary>By each verse's place in the list; one it made nothing of is left out. Throws when the call fails.</summary>
    Task<IReadOnlyDictionary<int, TypedWords>> ReadAsync(IReadOnlyList<HandwrittenVerse> verses, CancellationToken cancellationToken);
}
