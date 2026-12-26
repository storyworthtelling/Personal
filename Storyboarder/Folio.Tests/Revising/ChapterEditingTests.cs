using Folio.Domain.Readiness;
using Folio.Domain.Revising;

namespace Folio.Tests.Revising;

// Board 6: any chapter opens to be edited freely, each open mark underlined where it is in the Doc today, the
// chapter saving itself into the Doc a few seconds after the typing stops.
public class ChapterEditingTests
{
    private const string Read =
        "Chapter 1\nThe yard was empty.\nChapter 2\nShe whispered the word and the door unbarred.\nThe guildhall faced east.\n";

    // The Doc today: a line added in chapter 1 since the read.
    private const string Doc =
        "Chapter 1\nThe yard was empty. Snow lay on it.\nChapter 2\nShe whispered the word and the door unbarred.\nThe guildhall faced east.\n";

    private static PhoneMark MarkOn(string words, ReadinessTier tier, string key, int chapter) =>
        new(key, chapter, tier, "Prof. Craft · arc", "A note", Read.IndexOf(words, StringComparison.Ordinal), Read.IndexOf(words, StringComparison.Ordinal) + words.Length);

    private static readonly IReadOnlyList<PhoneMark> Marks =
    [
        MarkOn("The yard was empty.", ReadinessTier.Consider, "f0", 1),
        MarkOn("She whispered the word", ReadinessTier.Must, "f1", 2),
        MarkOn("The guildhall faced east.", ReadinessTier.Should, "f2", 2),
        new PhoneMark("c2", 2, ReadinessTier.Should, "Prof. Craft · pacing", "Slow", 0, 0) { OnAPassage = false },
    ];

    [Fact]
    public void TheChaptersAreTheDocsOwnWithTheirOpenMarksCounted()
    {
        var rows = ChapterEditing.Chapters(Doc, Read, Marks, new HashSet<string> { "f2" });

        Assert.Equal(["Chapter 1", "Chapter 2"], rows.Select(row => row.Heading));
        Assert.Equal(1, rows[0].OpenMarks);
        Assert.Equal(2, rows[1].OpenMarks); // f1 and the chapter note; f2 is settled
        Assert.Equal(Doc.IndexOf("Chapter 2", StringComparison.Ordinal), rows[1].Start);
        Assert.Equal(Doc.Length, rows[1].End);
    }

    [Theory]
    [InlineData(0, "No open marks")]
    [InlineData(1, "1 open mark")]
    [InlineData(4, "4 open marks")]
    public void AChaptersRowSaysHowManyMarksAreOpen(int open, string words) =>
        Assert.Equal(words, ChapterWords.OpenMarks(open));

    [Theory]
    [InlineData("Chapter 7: The cold kiln", "7 · The cold kiln")]
    [InlineData("CHAPTER 7 — The cold kiln", "7 · The cold kiln")]
    [InlineData("Chapter 7", "Chapter 7")]
    [InlineData("Prologue", "Prologue")]
    public void TheEditorIsHeadedByTheChaptersNumberAndName(string heading, string title) =>
        Assert.Equal(title, ChapterWords.Title(heading));

    [Fact]
    public void EachOpenMarkIsUnderlinedWhereItIsInTheDocSolidForMustDashedOtherwise()
    {
        var chapter = ChapterEditing.Chapters(Doc, Read, Marks, new HashSet<string>())[1];
        var text = Doc[chapter.Start..chapter.End];

        var lines = ChapterEditing.Underlines(Doc, chapter, Read, Marks, new HashSet<string> { "f2" });

        var line = Assert.Single(lines);
        Assert.Equal("f1", line.Key);
        Assert.Equal(text.IndexOf("She whispered the word", StringComparison.Ordinal), line.Start);
        Assert.Equal(line.Start + "She whispered the word".Length, line.End);
        Assert.True(line.Solid);
        Assert.Equal("Prof. Craft · arc · must", line.Slip);
    }

    [Fact]
    public void AShouldIsDashed()
    {
        var chapter = ChapterEditing.Chapters(Doc, Read, Marks, new HashSet<string>())[1];

        var lines = ChapterEditing.Underlines(Doc, chapter, Read, Marks, new HashSet<string>());

        Assert.False(lines.Single(line => line.Key == "f2").Solid);
    }

    [Fact]
    public void AMarkWhosePassageChangedInTheDocIsNotUnderlined()
    {
        var changed = Doc.Replace("She whispered the word", "She said the word", StringComparison.Ordinal);
        var chapter = ChapterEditing.Chapters(changed, Read, Marks, new HashSet<string>())[1];

        var lines = ChapterEditing.Underlines(changed, chapter, Read, Marks, new HashSet<string>());

        Assert.DoesNotContain(lines, line => line.Key == "f1");
    }

    [Fact]
    public void APointMarkUnderlinesTheWordAfterIt()
    {
        var at = Read.IndexOf("guildhall", StringComparison.Ordinal);
        var point = new PhoneMark("p", 2, ReadinessTier.Must, "Hugo Hook", "Add a beat", at, at);
        var chapter = ChapterEditing.Chapters(Doc, Read, [point], new HashSet<string>())[1];

        var line = Assert.Single(ChapterEditing.Underlines(Doc, chapter, Read, [point], new HashSet<string>()));

        Assert.Equal("guildhall", Doc[chapter.Start..chapter.End][line.Start..line.End]);
    }

    [Fact]
    public void TheChapterIsSavedByReplacingItsTextInTheDocAsLastSaved()
    {
        var chapter = ChapterEditing.Chapters(Doc, Read, Marks, new HashSet<string>())[0];

        var after = ChapterEditing.WithChapter(Doc, chapter, "Chapter 1\nThe yard was bare.\n");

        Assert.StartsWith("Chapter 1\nThe yard was bare.\nChapter 2\n", after, StringComparison.Ordinal);
        Assert.EndsWith("faced east.\n", after, StringComparison.Ordinal);
    }

    // The next save is worked out from what the phone last wrote, never from what someone typed in the Doc
    // meanwhile, so it can't take their words out.
    [Fact]
    public void AfterASaveTheChapterEndsWhereItsNewTextDoes()
    {
        var chapter = ChapterEditing.Chapters(Doc, Read, Marks, new HashSet<string>())[0];
        var written = ChapterEditing.WithChapter(Doc, chapter, "Chapter 1\nThe yard was bare.\n");

        var moved = ChapterEditing.Resized(chapter, "Chapter 1\nThe yard was bare.\n");

        Assert.Equal("Chapter 1\nThe yard was bare.\n", written[moved.Start..moved.End]);
        Assert.Equal(chapter.Number, moved.Number);
    }

    // The break before the next chapter's heading stays out of the editor, so deleting to the end can't join them.
    [Fact]
    public void TheBreakBeforeTheNextChapterIsNotOpenToEditing()
    {
        var chapter = ChapterEditing.Editable(Doc, ChapterEditing.Chapters(Doc, Read, Marks, new HashSet<string>())[0]);

        Assert.EndsWith("Snow lay on it.", Doc[chapter.Start..chapter.End], StringComparison.Ordinal);
        Assert.Contains("\nChapter 2\n", ChapterEditing.WithChapter(Doc, chapter, string.Empty), StringComparison.Ordinal);
    }

    [Fact]
    public void TheNextMarkIsTheFirstAfterTheCursorThenFromTheTop()
    {
        IReadOnlyList<MarkUnderline> lines =
        [
            new("a", 5, 9, ReadinessTier.Must, true, "a"),
            new("b", 20, 30, ReadinessTier.Should, false, "b"),
        ];

        Assert.Equal("b", ChapterEditing.NextMark(lines, 6)!.Key);
        Assert.Equal("a", ChapterEditing.NextMark(lines, 25)!.Key);
        Assert.Null(ChapterEditing.NextMark([], 0));
    }

    [Fact]
    public void TheMarkUnderTheCursorIsTheOneWhoseSlipShows()
    {
        IReadOnlyList<MarkUnderline> lines = [new("a", 5, 9, ReadinessTier.Must, true, "a")];

        Assert.Equal("a", ChapterEditing.MarkAt(lines, 9)!.Key);
        Assert.Null(ChapterEditing.MarkAt(lines, 10));
    }
}

// Board 6: "Saved to the Google Doc a moment ago" — saving a few seconds after the typing stops, never two at once.
public class AutosaveTests
{
    private static readonly DateTimeOffset T0 = new(2026, 12, 26, 9, 0, 0, TimeSpan.Zero);

    [Fact]
    public void NothingIsDueUntilTheTypingHasStoppedForTheWait()
    {
        var save = new Autosave(T0);
        save.Typed(T0);

        Assert.False(save.Due(T0 + TimeSpan.FromSeconds(2)));
        Assert.True(save.Due(T0 + Autosave.Wait));
    }

    [Fact]
    public void TypingAgainPutsTheSaveOff()
    {
        var save = new Autosave(T0);
        save.Typed(T0);
        save.Typed(T0 + TimeSpan.FromSeconds(2));

        Assert.False(save.Due(T0 + Autosave.Wait));
        Assert.True(save.Due(T0 + TimeSpan.FromSeconds(2) + Autosave.Wait));
    }

    [Fact]
    public void OneSaveAtATimeAndTypingDuringItIsSavedNext()
    {
        var save = new Autosave(T0);
        save.Typed(T0);
        var later = T0 + Autosave.Wait;
        save.Begin();
        Assert.False(save.Due(later + TimeSpan.FromMinutes(1)));

        save.Typed(later);
        save.Saved(later + TimeSpan.FromSeconds(1));

        Assert.True(save.Due(later + Autosave.Wait));
    }

    [Fact]
    public void AFailedSaveTriesAgainAfterTheWait()
    {
        var save = new Autosave(T0);
        save.Typed(T0);
        save.Begin();
        save.Failed(T0 + TimeSpan.FromSeconds(4));

        Assert.False(save.Due(T0 + TimeSpan.FromSeconds(5)));
        Assert.True(save.Due(T0 + TimeSpan.FromSeconds(4) + Autosave.Wait));
    }

    [Fact]
    public void TheQuietLineSaysWhenItWasLastSaved()
    {
        var save = new Autosave(T0);
        Assert.Equal("Saved to the Google Doc a moment ago", save.Line(T0 + TimeSpan.FromSeconds(20), TimeZoneInfo.Utc));
        Assert.Equal("Saved to the Google Doc 5m ago", save.Line(T0 + TimeSpan.FromMinutes(5), TimeZoneInfo.Utc));

        save.Typed(T0 + TimeSpan.FromMinutes(5));
        Assert.Equal("Not saved yet", save.Line(T0 + TimeSpan.FromMinutes(5), TimeZoneInfo.Utc));

        save.Begin();
        Assert.Equal("Saving to the Google Doc", save.Line(T0 + TimeSpan.FromMinutes(5), TimeZoneInfo.Utc));
    }
}
