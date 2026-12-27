namespace Codex.Domain.Books;

/// <summary>A word's place in its chapter, the same each time the chapter is set: the verse, and which word of it.</summary>
/// <param name="Verse">The last verse opened before it, or 0 where there is none, as in a commentary.</param>
/// <param name="Nth">Counted from the word the verse opens with.</param>
public sealed record WordPlace(int Verse, int Nth);
