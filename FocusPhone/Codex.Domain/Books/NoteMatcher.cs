using System.Text.RegularExpressions;

namespace Codex.Domain.Books;

/// <summary>A note's words before they are tied to their place.</summary>
internal sealed record HeldNote(string Id, string Mark, int Page, List<FlowLine> Lines)
{
    public string Opening => Lines.Count == 0 ? "" : Lines[0].Text;
}

/// <summary>
/// Ties notes to the marks that cite them, on one page for footnotes and through one chapter for endnotes.
///
/// <para>The marks are the smallest print on the page and are often read as something else, or not at all. But notes and
/// marks come in the same order, so the whole run is laid side by side at once: a mark read plainly weighs most, one nobody
/// could read still counts as one, and the arrangement that leaves the least over wins. A note that two arrangements put
/// in different places is left without one, for a person or Claude to settle.</para>
/// </summary>
internal static partial class NoteMatcher
{
    private const int ReadPlainly = 10;
    private const int ReadIntoTheWord = 7;
    private const int NobodyCouldRead = 6;
    private const int ReadAsAnother = 4;
    private const int StraySign = 3;
    private const int WhiteAfterSentence = 1;
    private const int MarkLeftOver = -4;
    private const int NoteLeftOver = -3;

    // A word that may cite a note, and how much each reading of it weighs.
    private sealed record Place(int At, string Mark, bool Stray, bool Loose)
    {
        public int Skipped => Mark.Length > 0 ? MarkLeftOver : 0;
    }

    // A long note can be carried over whole to the foot of the page after its mark.
    private const int OnThePageBefore = -2;

    /// <param name="pages">The page each word is on, for footnotes: a note stands on its mark's page, or the one after.</param>
    /// <returns>The notes nothing in these words cites.</returns>
    public static List<HeldNote> Match(IReadOnlyList<FlowWord> words, IReadOnlyList<HeldNote> notes, IReadOnlyList<int>? pages = null)
    {
        if (notes.Count == 0)
        {
            return [];
        }
        var marks = notes.Select(note => note.Mark).Where(mark => mark != Unread).ToHashSet();
        var places = new List<Place>();
        for (var i = 0; i < words.Count; i++)
        {
            if (words[i].NoteId is null)
            {
                var place = new Place(i, MarkOf(words[i]), IsStray(words, i), words[i].Loose && AfterSentence().IsMatch(words[i].Text));
                if (place.Mark.Length > 0 || place.Stray || place.Loose || FlatMark(words[i].Text) is { } flat && marks.Contains(flat))
                {
                    places.Add(place);
                }
            }
        }

        int? Weight(int n, int p)
        {
            var carried = pages is null ? 0 : notes[n].Page - pages[places[p].At];
            return carried is 0 or 1 ? Reading(n, p) + carried * OnThePageBefore : null;
        }

        int? Reading(int n, int p)
        {
            var (note, place) = (notes[n].Mark, places[p]);
            if (place.Mark.Length > 0)
            {
                return note != Unread && place.Mark == note ? ReadPlainly
                    : note == Unread || !place.Mark.All(char.IsDigit) ? NobodyCouldRead + (EndsSentence().IsMatch(words[place.At].Text) ? WhiteAfterSentence : 0)
                    : ReadAsAnother;
            }
            return note != Unread && FlatMark(words[place.At].Text) == note ? ReadIntoTheWord
                : place.Stray ? StraySign
                : place.Loose ? WhiteAfterSentence
                : null;
        }

        // The best that can be made of the first n notes and p places, and of what is left after them.
        var (rows, columns) = (notes.Count + 1, places.Count + 1);
        var ahead = new int[rows, columns];
        var behind = new int[rows, columns];
        for (var n = 0; n < rows; n++)
        {
            for (var p = 0; p < columns; p++)
            {
                if (n + p > 0)
                {
                    ahead[n, p] = Best(
                        n > 0 ? ahead[n - 1, p] + NoteLeftOver : null,
                        p > 0 ? ahead[n, p - 1] + places[p - 1].Skipped : null,
                        n > 0 && p > 0 ? ahead[n - 1, p - 1] + Weight(n - 1, p - 1) : null);
                }
            }
        }
        for (var n = rows - 1; n >= 0; n--)
        {
            for (var p = columns - 1; p >= 0; p--)
            {
                if (n + p < rows + columns - 2)
                {
                    behind[n, p] = Best(
                        n < notes.Count ? behind[n + 1, p] + NoteLeftOver : null,
                        p < places.Count ? behind[n, p + 1] + places[p].Skipped : null,
                        n < notes.Count && p < places.Count ? behind[n + 1, p + 1] + Weight(n, p) : null);
                }
            }
        }

        var best = ahead[notes.Count, places.Count];
        var homeless = new List<HeldNote>();
        for (var n = 0; n < notes.Count; n++)
        {
            var homes = Enumerable.Range(0, places.Count).Where(p => ahead[n, p] + Weight(n, p) + behind[n + 1, p + 1] == best).ToList();
            var none = Enumerable.Range(0, columns).Any(p => ahead[n, p] + NoteLeftOver + behind[n + 1, p] == best);
            if (homes.Count != 1 || none)
            {
                homeless.Add(notes[n]);
                continue;
            }
            Tidy(words[places[homes[0]].At], places[homes[0]], notes[n].Mark);
            Cite(words, places[homes[0]].At, notes[n]);
        }
        return homeless;
    }

    private static int Best(params int?[] choices) => choices.Max() ?? 0;

    // Takes the mark back out of the word it was read into.
    private static void Tidy(FlowWord word, Place place, string mark)
    {
        if (place.Mark.Length > 0)
        {
            return;
        }
        if (mark != Unread && FlatMark(word.Text) == mark)
        {
            word.Text = word.Text[..^mark.Length];
        }
        else if (place.Stray)
        {
            word.Text = word.Text[..^1];
        }
    }

    /// <summary>
    /// Fills in the marks nobody could read from the ones on either side, and puts right a figure that breaks the count:
    /// 4, 9, 6 can only be 4, 5, 6.
    /// </summary>
    /// <param name="last">The number the note before these had, or 0.</param>
    /// <param name="again">Whether these start again from 1.</param>
    public static List<HeldNote> Numbered(IReadOnlyList<HeldNote> notes, int last = 0, bool again = true)
    {
        var marks = notes.Select(note => int.TryParse(note.Mark, out var number) ? number : 0).ToArray();
        for (var i = 1; i + 1 < marks.Length; i++)
        {
            if (marks[i] > 0 && marks[i - 1] > 0 && marks[i + 1] == marks[i - 1] + 2)
            {
                marks[i] = marks[i - 1] + 1;
            }
        }

        // 11 with one of its figures lost, after 10.
        for (var i = 1; i < marks.Length; i++)
        {
            var next = $"{marks[i - 1] + 1}";
            if (marks[i - 1] >= 9 && marks[i] > 0 && $"{marks[i]}" != next && notes[i].Page == notes[i - 1].Page && next.Contains($"{marks[i]}"))
            {
                marks[i] = marks[i - 1] + 1;
            }
        }

        var filled = notes.ToList();
        for (var i = 0; i < marks.Length; i++)
        {
            if (marks[i] > 0)
            {
                filled[i] = notes[i] with { Mark = $"{marks[i]}" };
                continue;
            }
            if (notes[i].Mark != Unread && notes[i].Mark != "*")
            {
                continue;
            }
            var before = Array.FindLastIndex(marks, i, number => number > 0);
            var after = Array.FindIndex(marks, i, number => number > 0);
            var fromAfter = after < 0 ? 0 : marks[after] - (after - i);
            // An unread mark just before a 1 is the last chapter's, carried over.
            var goesOn = !again || (after >= 0 && fromAfter <= 0);
            var fromBefore = before >= 0 ? marks[before] + i - before
                : marks.All(number => number == 0) && last == 0 ? 0
                : (goesOn ? last : 0) + i + 1;
            var number = fromBefore == fromAfter || fromAfter <= 0 ? fromBefore : fromAfter;
            if (number > 0)
            {
                filled[i] = notes[i] with { Mark = $"{number}" };
            }
        }
        return filled;
    }

    /// <summary>The mark standing by a word that could cite a note. Raised letters that finish a word, as in 1st, can't.</summary>
    public static string MarkOf(FlowWord word) =>
        word.Trail.Length == 0 ? word.Lead
        : word.Trail.Length > 1 && char.IsLetter(word.Trail[0]) ? ""
        : word.Trail;

    private static readonly string Unread = $"{LineReader.Unread}";

    // A closing mark after a full stop, with nothing open for it to close.
    private static bool IsStray(IReadOnlyList<FlowWord> words, int at)
    {
        var text = words[at].Text;
        if (!StrayMark().IsMatch(text))
        {
            return false;
        }
        if (text[^1] is not ('”' or '"' or '’' or '\''))
        {
            return true;
        }
        var opening = text[^1] is '”' or '"' ? "“\"" : "‘'";
        for (var i = at; i >= 0 && at - i < 120; i--)
        {
            if (i != at && words[i].Text.Length > 0 && (words[i].Text[^1] == text[^1]))
            {
                return true;
            }
            if (words[i].Text.Length > 0 && opening.Contains(words[i].Text[0]))
            {
                return false;
            }
        }
        return true;
    }

    private static void Cite(IReadOnlyList<FlowWord> words, int at, HeldNote note)
    {
        if (at < 0)
        {
            return;
        }
        var word = words[at];
        // A mark standing before a word cites from the end of the word before it.
        if (word.Trail.Length == 0 && word.Lead.Length > 0 && at > 0 && words[at - 1].NoteId is null)
        {
            word.Lead = "";
            words[at - 1].NoteId = note.Id;
            return;
        }
        (word.Lead, word.Trail, word.NoteId) = ("", "", note.Id);
    }

    // The figure at the end of a word that isn't one, as in "ladder.12".
    private static string? FlatMark(string text) =>
        TrailingMark().Match(text) is { Success: true } found ? found.Groups[1].Value : null;

    [GeneratedRegex(@"\p{L}[.,;:!?”’""')\]—–]*(\d{1,3}|[*†‡§])$")]
    private static partial Regex TrailingMark();


    [GeneratedRegex(@"\p{L}[.,;:!?][”’""')]?$")]
    private static partial Regex AfterSentence();

    // Of two marks nobody could read, the one that closes a sentence is likelier a note's.
    [GeneratedRegex(@"\p{L}[.!?][”’""')]?$")]
    private static partial Regex EndsSentence();

    // The signs a tiny figure is taken for, straight after a word's own stop.
    [GeneratedRegex(@"\p{L}[.,;:!?][”’""'?!*«»°®©¢™“‘`]$")]
    private static partial Regex StrayMark();
}
