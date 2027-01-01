using Storyworthtelling.Time;

namespace Foreword.Domain.Reading;

/// <summary>The words of the phone's screens once the Bible is read in Hebrew and Greek (the owner's approved boards 5 and 8).</summary>
public static class TranslationWords
{
    /// <summary>Under the chapter's name: how far it is, and when it moves on.</summary>
    public static string Where(TranslationChapter chapter) =>
        $"{(chapter.Unread ? "What you’ve translated couldn’t be opened." : chapter.Progress)}\nIt moves on when every verse has a translation. Nothing is due.";

    /// <summary>"Hebrew and Septuagint, from verse 3".</summary>
    public static string Tomorrow(TranslationChapter chapter) =>
        !chapter.Unread && chapter.FirstLeft is { } verse ? $"{chapter.Text.Languages}, from verse {Quantities.Number(verse)}" : chapter.Text.Languages;

    /// <summary>"Tyndale and Alter", a name once however many of its books there are.</summary>
    public static string Names(IEnumerable<StudyBook> books) => string.Join(" and ", books.Select(book => book.Label).Distinct());
}
