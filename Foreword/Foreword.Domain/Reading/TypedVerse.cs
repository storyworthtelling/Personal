namespace Foreword.Domain.Reading;

/// <summary>Some of a verse's words, by where they stand in it.</summary>
public readonly record struct WordSpan(int Start, int Length)
{
    public int End => Start + Length;
}

/// <summary>What Claude made of a verse's handwriting.</summary>
/// <param name="Unsure">The words it wasn't sure of.</param>
public sealed record TypedWords(string Words, IReadOnlyList<WordSpan> Unsure)
{
    public override string ToString() => VerseTranslation.Withheld;
}

/// <summary>A verse of the owner's translation as text. The handwriting beside it stays the original.</summary>
/// <param name="Unsure">The words still to check.</param>
/// <param name="Strokes">How many strokes the verse had when this was made; with more, it is read again.</param>
/// <param name="ByHand">The owner put some of it right, which a later reading is told.</param>
public sealed record TypedVerse(string Words, IReadOnlyList<WordSpan> Unsure, int Strokes, bool ByHand = false)
{
    public static readonly TypedVerse None = new("", [], 0);

    public override string ToString() => VerseTranslation.Withheld;

    /// <summary>The owner looked it over against the handwriting.</summary>
    public TypedVerse Checked() => Unsure.Count == 0 ? this : this with { Unsure = [] };

    /// <summary>As the owner typed it. A word they left alone is still to check, wherever it has moved to.</summary>
    public TypedVerse Retyped(string words)
    {
        if (words == Words)
        {
            return this;
        }

        var shorter = Math.Min(words.Length, Words.Length);
        var before = Enumerable.Range(0, shorter).TakeWhile(at => words[at] == Words[at]).Count();
        var after = Enumerable.Range(1, shorter - before).TakeWhile(back => words[^back] == Words[^back]).Count();
        return this with
        {
            Words = words,
            ByHand = true,
            Unsure = [.. Unsure.Where(word => word.End <= before || word.Start >= Words.Length - after)
                .Select(word => word.End <= before ? word : word with { Start = word.Start + words.Length - Words.Length })],
        };
    }
}
