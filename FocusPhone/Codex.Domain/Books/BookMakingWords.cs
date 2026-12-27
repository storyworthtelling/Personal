using System.Globalization;
using Storyworthtelling.Time;

namespace Codex.Domain.Books;

/// <summary>The words of the approved book scanning boards, 6 to 9.</summary>
public static class BookMakingWords
{
    public const string PuttingTogether = "Putting the pages together…";

    public const string Asking = "Claude is looking at the doubtful pages…";

    public const string Binding = "Making the book…";

    public const string SettingForTablet = "Setting it for the reMarkable…";

    public const string Sending = "Sending it to your Library…";

    public const string WhatClaudeDoes = "Your phone has read every page. Claude sees only the places it couldn’t settle: a word it wasn’t sure of, or a note that lost its number.";

    public const string AsItIs = "Tap one to put it right, or make the book as it is: a word nobody could read goes in as a small picture of itself.";

    /// <summary>What was found in the book, a line each: chapters, notes, pictures.</summary>
    public static IReadOnlyList<string> Contents(BookContents book)
    {
        static string Some(int count, string one) => count == 0 ? $"no {one}s" : Quantities.Count(count, one);
        var lines = new List<string>();
        if (book.Chapters > 0)
        {
            lines.Add(Quantities.Count(book.Chapters, "chapter"));
        }
        lines.Add(book.Footnotes + book.Endnotes == 0 ? "No notes" : $"{Capital(Some(book.Footnotes, "footnote"))}, {Some(book.Endnotes, "endnote")}");
        if (book.StudyNotes > 0)
        {
            lines.Add(Quantities.Count(book.StudyNotes, "study note"));
        }
        if (book.Pictures > 0)
        {
            lines.Add(Quantities.Count(book.Pictures, "picture"));
        }
        return lines;
    }

    /// <summary>"287 pages are settled, 25 need Claude, about 5¢."</summary>
    /// <param name="hasKey">Whether this phone can ask Claude at all.</param>
    public static string Settled(BookDraft draft, bool hasKey)
    {
        var asked = draft.NotAsked(BookAsks.Models);
        var doubtful = asked.Select(doubt => doubt.Page).Distinct().Count();
        var settled = draft.Pages.Count - doubtful;
        if (doubtful == 0)
        {
            return draft.ToCheck.Count == 0 ? $"{PagesAre(settled)} settled, so the book costs nothing to make." : Sure(draft);
        }
        var needs = $"{Quantities.Number(doubtful)} {(doubtful == 1 ? "needs" : "need")}";
        return hasKey
            ? $"{PagesAre(settled)} settled, {needs} Claude, {Cost(BookAsks.Cents(asked))}."
            : $"{PagesAre(settled)} settled, {needs} a look from you. There’s no Claude key on this phone.";
    }

    /// <summary>"308 of 312 pages are sure".</summary>
    public static string Sure(BookDraft draft) =>
        $"{Quantities.Number(draft.Pages.Count - PagesToCheck(draft))} of {Quantities.Count(draft.Pages.Count, "page")} are sure";

    public static string ToCheck(BookDraft draft) => $"{Quantities.Count(PagesToCheck(draft), "page")} to check";

    private static int PagesToCheck(BookDraft draft) => draft.ToCheck.Select(check => check.Page).Distinct().Count();

    private static string PagesAre(int count) => count == 1 ? "1 page is" : $"{Quantities.Number(count)} pages are";

    public static string Cost(double cents) => cents < 1 ? "under 1¢"
        : cents < 99.5 ? $"about {Quantities.Number((long)Math.Round(cents))}¢"
        : string.Create(CultureInfo.InvariantCulture, $"about ${cents / 100:0.00}");

    /// <summary>"Page 131", as the book numbers it.</summary>
    public static string PageName(int? number) => number is { } printed ? $"Page {printed.ToString(CultureInfo.InvariantCulture)}" : "A page with no number";

    /// <summary>What is wrong, and the words it is about.</summary>
    public static (string Wrong, string Words) Check(BookCheck check) => check switch
    {
        { Fix: { } fix } => ($"{Letters(fix.Value)}, read by Claude", fix.Value),
        { Doubt: { Kind: DoubtKind.Word } doubt } => ("One word nobody could read", $"…{doubt.Words}…"),
        { Doubt: { Kind: DoubtKind.NoteWithoutPlace } doubt } => ($"{NoteName(doubt.Subject)} has no number in the text", $"“{Short(doubt.Words)}”"),
        { Doubt: { Kind: DoubtKind.PlaceWithoutNote } doubt } => ($"{(doubt.Subject == Unread ? "A small mark" : $"A small {doubt.Subject}")} with no note", $"…{doubt.Words}…"),
        { Doubt: { Kind: DoubtKind.VerseWithoutPlace } doubt } => ($"The number of {doubt.Words} wasn’t made out", ""),
        _ => ("Nothing to read on it", ""),
    };

    /// <summary>What the owner is asked to do about it.</summary>
    public static string HowTo(BookCheck check) => check.Doubt?.Kind switch
    {
        DoubtKind.NoteWithoutPlace when check.Doubt.LookOn.Count == 0 => "Its number wasn’t found in its chapter. The note waits at the back of the book.",
        DoubtKind.NoteWithoutPlace => "Tap the word its number stands after.",
        DoubtKind.VerseWithoutPlace => "Tap the word the verse opens with.",
        DoubtKind.PlaceWithoutNote => "If it’s part of the text, say so. If it isn’t a number at all, take it out.",
        DoubtKind.Blank => "If the page is blank, say so. Otherwise take it again.",
        _ => "The word in color is the doubtful one. Correct it here, or take the page again.",
    };

    /// <summary>Whether it is settled by tapping a word on one of the pages it could stand on.</summary>
    public static bool IsTapped(BookCheck check) => check.Doubt is { Kind: DoubtKind.NoteWithoutPlace or DoubtKind.VerseWithoutPlace, LookOn.Count: > 0 };

    public static string Place(int at, int of) => $"{Quantities.Number(at)} of {Quantities.Number(of)} to check";

    private const string Unread = "?"; // not copy: the reader's sign for a mark it couldn't make out

    private static string NoteName(string mark) => mark == Unread ? "A note" : $"Note {mark}";

    private static string Letters(string word) => word.Any(letter => letter is (>= '\u0590' and < '\u0600') or (>= '\uFB1D' and <= '\uFB4F')) ? "A Hebrew word"
        : word.Any(letter => letter is (>= '\u0370' and < '\u0400') or (>= '\u1F00' and < '\u2000')) ? "A Greek word" : "A word in other letters";

    private static string Short(string words) => words.Length <= 60 ? words : words[..words.LastIndexOf(' ', 60)] + "…";

    private static string Capital(string text) => char.ToUpperInvariant(text[0]) + text[1..];

    /// <summary>A made book that hasn't reached Drive.</summary>
    public const string Waiting = "The book is made and waits to reach Drive.";

    /// <summary>Where a book that reached the Library is.</summary>
    /// <param name="forTablet">Whether a copy was made for the reMarkable.</param>
    /// <param name="owed">Whether that copy is still on its way.</param>
    public static string Where(bool forTablet, bool owed) => !forTablet ? "In Drive" : owed ? "In Drive, and on its way to the reMarkable" : "In Drive and on the reMarkable";

    /// <summary>Under the tick, on a phone with no tablet paired.</summary>
    public const string NotPaired = "Pair it in Settings first, and it goes once it’s paired.";

    public const string NotSet = "The reMarkable copy couldn’t be made. The book itself is in your Library.";

    public const string Unreachable = "Claude couldn’t be reached. Try again, or check the pages yourself.";

    public const string Refused = "Claude turned the key down. Check it in Settings, or check the pages yourself.";

    public const string NotMade = "The book couldn’t be made. Its pages are all still here.";

    public const string NothingOpens = "Nothing on this phone opens an epub. The book is in your Library in Drive.";
}
