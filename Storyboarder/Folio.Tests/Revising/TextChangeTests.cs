using Folio.Domain.Revising;

namespace Folio.Tests.Revising;

// Board 5: Folio writes only the words that changed, and shows them before they go: what was taken out
// struck, what was added underlined.
public class TextChangeTests
{
    [Fact]
    public void NothingChangedIsNoEdit()
    {
        Assert.Empty(TextChange.Edits("The yard was empty.", "The yard was empty."));
    }

    [Fact]
    public void OneWordChangedIsOneEditOverThatWord()
    {
        var edits = TextChange.Edits("The yard was empty.", "The yard was cold.");

        var edit = Assert.Single(edits);
        Assert.Equal("empty", "The yard was empty."[edit.Start..edit.End]);
        Assert.Equal("cold", edit.Inserted);
    }

    [Fact]
    public void ApplyingTheEditsGivesTheNewText()
    {
        const string before = "She whispered the word and the door unbarred with a sigh of warm air.";
        const string after = "She tried the latch, then the old key from Corvin’s hook, and the door gave with a sigh of warm air.";

        Assert.Equal(after, TextChange.Apply(before, TextChange.Edits(before, after)));
    }

    [Fact]
    public void ChangesAFewShortWordsApartReadAsOne()
    {
        // The board: the whole phrase struck and the new one underlined, not a word-by-word patchwork
        // keeping "the" and "door" in between.
        const string before = "She whispered the word and the door unbarred with a sigh.";
        const string after = "She tried the latch and the door gave with a sigh.";

        var segments = TextChange.Segments(before, after);

        Assert.Equal(
            ["She ", "-whispered the word and the door unbarred", "+tried the latch and the door gave", " with a sigh."],
            segments.Select(Show));
    }

    [Fact]
    public void AnInsertionTakesNothingOut()
    {
        var edit = Assert.Single(TextChange.Edits("The cold yard.", "The cold, empty yard."));

        Assert.Equal(edit.Start, edit.End);
        Assert.Equal(", empty", edit.Inserted);
    }

    [Fact]
    public void ChangesFarApartStaySeparate()
    {
        const string before = "One two three four five six seven eight nine ten.";
        const string after = "Uno two three four five six seven eight nine diez.";

        Assert.Equal(2, TextChange.Edits(before, after).Count);
    }

    [Fact]
    public void AWholeBookWithOneChangeIsCheap()
    {
        var book = string.Concat(Enumerable.Repeat("The furnace went cold and nobody came. ", 20_000));
        var changed = book.Insert(400_000, "Wren knocked. ");

        var edit = Assert.Single(TextChange.Edits(book, changed));

        Assert.Equal(changed, TextChange.Apply(book, [edit]));
    }

    private static string Show(ChangeSegment segment) => segment.Kind switch
    {
        SegmentKind.Gone => "-" + segment.Text,
        SegmentKind.New => "+" + segment.Text,
        _ => segment.Text,
    };
}
