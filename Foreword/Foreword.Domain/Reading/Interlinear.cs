using Codex.Domain.Books;

namespace Foreword.Domain.Reading;

/// <summary>A Hebrew or Greek word and what prints under it.</summary>
/// <param name="Sound">The word in English letters.</param>
/// <param name="English">What it says here.</param>
/// <param name="Lemma">The form a dictionary has it under.</param>
/// <param name="Grammar">"noun gen sm".</param>
public sealed record InterlinearWord(string Text, string Sound, string English, string Lemma, string Grammar);

/// <summary>A verse in its own languages.</summary>
/// <param name="Hebrew">Empty in the New Testament.</param>
/// <param name="Greek">The Septuagint's in the Old Testament, or empty where it has nothing for the verse.</param>
public sealed record InterlinearVerse(int Verse, IReadOnlyList<InterlinearWord> Hebrew, IReadOnlyList<InterlinearWord> Greek)
{
    // A line of handwriting on the page holds about this many letters.
    private const int LettersToALine = 36;
    private const int LeastLines = 2;

    /// <summary>How many lines are left for the owner's translation.</summary>
    public int Lines
    {
        get
        {
            var said = (Hebrew.Count > 0 ? Hebrew : Greek).Sum(word => word.English.Length + 1);
            return Math.Max(LeastLines, (said + LettersToALine - 1) / LettersToALine);
        }
    }
}

/// <summary>A chapter to translate.</summary>
/// <param name="Verses">Only the ones its text has: the standard Greek edition leaves some numbers out.</param>
public sealed record InterlinearChapter(int Book, int Chapter, IReadOnlyList<InterlinearVerse> Verses)
{
    public static readonly int FirstOfTheNew = BibleCanon.Books.ToList().FindIndex(book => book.Name == "Matthew"); // not copy: a name

    public bool IsHebrew => Book < FirstOfTheNew;

    /// <summary>Whether the Septuagint is in it.</summary>
    public bool HasSeptuagint => IsHebrew && Verses.Any(verse => verse.Greek.Count > 0);

    /// <summary>"Hebrew and Septuagint".</summary>
    public string Languages => !IsHebrew ? "Greek" : HasSeptuagint ? "Hebrew and Septuagint" : "Hebrew";
}
