using Codex.Domain.Books;
using Foreword.Domain.Reading;
using Xunit;

namespace Foreword.Tests.Reading;

/// <summary>The owner's translation: which verse the ink belongs to, when a verse is done, and when the chapter is.</summary>
public sealed class TranslationTests
{
    private static readonly DateOnly Monday = new(2031, 3, 3);

    private static PenStroke Line(float left, float top, float right, float bottom) => new([new PenPoint(left, top), new PenPoint((left + right) / 2, bottom), new PenPoint(right, top)], 1.5f, 0, false);

    private static PrintedReading Printed() => new(Monday, 4,
    [
        new PrintedPage(1, PenKind.Interlinear, "", [new PrintedLine(80, 60, 14, 380, 0, 1, 0, new WordPlace(1, 1), "Genesis 1:1", [new PrintedWord(300, 340, 1, 1), new PrintedWord(200, 260, 1, 2)])])
        {
            Blocks = [new PrintedBlock(0, 1, 1, 40, 150, 380, 216), new PrintedBlock(0, 1, 2, 40, 300, 380, 344)],
        },
    ]);

    [Fact]
    public void WhatIsWrittenOnAVersesLinesIsItsTranslation()
    {
        var ink = Assert.Single(TranslationReader.Read(Printed(), [new PenPage(1, [Line(50, 160, 120, 170), Line(130, 160, 200, 170)])]));

        Assert.Equal((0, 1, 1, Monday, 2), (ink.Book, ink.Chapter, ink.Verse, ink.Date, ink.Strokes.Count));
        Assert.Equal(new PenPoint(10, 10), ink.Strokes[0].Points[0]); // from the block's own corner
    }

    [Fact]
    public void ATouchOfTheHandIsNoTranslation() =>
        Assert.Empty(TranslationReader.Read(Printed(), [new PenPage(1, [Line(50, 160, 51, 161)])]));

    [Fact]
    public void WritingAnywhereElseStaysANoteOnItsWord()
    {
        var page = new PenPage(1, [Line(50, 160, 120, 170), Line(205, 84, 250, 96), Line(220, 240, 260, 260)]);

        var notes = PenReader.Read(Printed(), [page]);

        // The translation isn't among them, and the one under the row goes by the row's nearest word.
        Assert.Equal(2, notes.Count);
        Assert.All(notes, note => Assert.Equal((PenKind.Interlinear, true, new WordPlace(1, 2)), (note.Kind, note.OnText, note.At)));
    }

    [Fact]
    public void ADayReadTwiceIsKeptOnceAndAnotherDayIsAdded()
    {
        var first = new VerseInk(0, 1, 1, Monday, [Line(0, 0, 10, 5)]);
        var verses = VerseTranslation.With([], [first]);

        verses = VerseTranslation.With(verses, [first with { Strokes = [Line(0, 0, 10, 5), Line(20, 0, 30, 5)] }]);
        Assert.Equal(2, Assert.Single(verses).Strokes.Count());

        verses = VerseTranslation.With(verses, [first with { Date = Monday.AddDays(1) }, first with { Verse = 2 }]);
        Assert.Equal([3, 1], verses.Select(verse => verse.Strokes.Count()));
    }

    [Fact]
    public void ASecondSheetTheSameDayAddsToTheFirst()
    {
        var first = new VerseInk(0, 1, 1, Monday, [Line(0, 0, 10.04f, 5)]);
        var kept = VerseTranslation.With([], [first]);

        // The second sheet has the first's writing printed on it, so only what is new is ink there.
        var verse = Assert.Single(VerseTranslation.With(kept, [first with { Strokes = [Line(20, 0, 30, 5)] }]));
        Assert.Equal(2, verse.Strokes.Count());
        // Drive keeps a tenth of a point, and the same stroke read again is still the same.
        Assert.Equal(2, VerseTranslation.With([verse], [first with { Strokes = [Line(0, 0, 10, 5)] }])[0].Strokes.Count());
    }

    private static InterlinearChapter Chapter(params int[] verses) => new(0, 1, [.. verses.Select(verse => new InterlinearVerse(verse, [new InterlinearWord("א", "a", "one", "א", "")], []))]);

    [Fact]
    public void AChapterIsDoneWhenEveryVerseItPrintsHasATranslation()
    {
        var ink = new VerseInk(0, 1, 1, Monday, [Line(0, 0, 10, 5)]);
        var some = new TranslationChapter(Chapter(1, 2, 4), VerseTranslation.With([], [ink, ink with { Verse = 2 }, ink with { Chapter = 2, Verse = 4 }]));

        Assert.False(some.IsDone);
        Assert.Equal(2, some.Done);
        Assert.Equal(4, some.FirstLeft);
        Assert.Equal("Hebrew · 2 of 3 verses translated", some.About);

        var all = some with { Written = VerseTranslation.With(some.Written, [ink with { Verse = 4 }]) };
        Assert.True(all.IsDone);
        Assert.Null(all.FirstLeft);

        var held = all with { Written = [.. all.Written.Select(verse => verse.Verse == 2 ? verse with { NotFinished = true } : verse)] };
        Assert.False(held.IsDone);
        Assert.Equal(2, held.FirstLeft);
    }

    [Fact]
    public void AChapterNothingIsKnownAboutIsNeverDone()
    {
        var ink = new VerseInk(0, 1, 1, Monday, [Line(0, 0, 10, 5)]);
        var unread = new TranslationChapter(Chapter(1), VerseTranslation.With([], [ink])) { Unread = true };

        Assert.False(unread.IsDone);
        Assert.Equal("Hebrew", unread.About);
    }

    [Fact]
    public void RevelationLeadsToGenesisInHebrewAndReadingAloneNeverMovesIt()
    {
        var last = BibleCanon.Books.Count - 1;
        var end = new ReadingPlace(last, BibleCanon.Books[last].Verses.Count, 2);
        var state = new OwnReadingState(end) { Printed = new PrintedPlace(Monday, end, end.NextChapter()) };
        Assert.False(state.Translating);

        state = state.Checked(Monday);
        Assert.Equal((new ReadingPlace(0, 1), true), (state.Place, state.Translating));

        // Read, and nothing translated yet.
        state = state with { Printed = new PrintedPlace(Monday.AddDays(1), state.Place!, state.Place!) };
        Assert.Equal(new ReadingPlace(0, 1), state.Checked(Monday.AddDays(1)).Place);
        Assert.Equal(new ReadingPlace(0, 2), state.Translated().Place);
    }

    [Fact]
    public void TheNewTestamentFollowsInGreek()
    {
        var malachi = InterlinearChapter.FirstOfTheNew - 1;
        var state = new OwnReadingState(new ReadingPlace(malachi, 4)) { Translating = true }.Translated();

        Assert.Equal((InterlinearChapter.FirstOfTheNew, true), (state.Place!.Book, state.Translating));
        Assert.True(OwnReadingState.Read(state.Write()).Translating);
    }

    [Fact]
    public void TheOldTestamentIsReadInHebrewAndAMistakenChoiceIsTakenBack()
    {
        var corinthians = new ReadingPlace(45, 14);
        var chosen = new OwnReadingState(corinthians).At(new ReadingPlace(0, 1));
        Assert.True(chosen.Translating);

        Assert.False(chosen.At(corinthians).Translating);
        Assert.True((chosen with { Place = new ReadingPlace(42, 3) }).At(new ReadingPlace(42, 1)).Translating);
    }

    [Fact]
    public void ThePhoneSaysWhatIsLeftAndNothingIsDue()
    {
        var chapter = new TranslationChapter(Chapter(1, 2, 4), VerseTranslation.With([], [new VerseInk(0, 1, 1, Monday, [Line(0, 0, 10, 5)])]));

        Assert.Equal("1 of 3 verses translated\nIt moves on when every verse has a translation. Nothing is due.", TranslationWords.Where(chapter));
        Assert.Equal("Hebrew, from verse 2", TranslationWords.Tomorrow(chapter));
        Assert.Equal("What you’ve translated couldn’t be opened.\nIt moves on when every verse has a translation. Nothing is due.", TranslationWords.Where(chapter with { Unread = true }));
        Assert.Equal("Hebrew", TranslationWords.Tomorrow(chapter with { Unread = true }));
        static StudyBook Book(CommentaryKind kind, string author) => new(author, "Ruth", author, kind, [7]);
        Assert.Equal("Tyndale and Alter", TranslationWords.Names([Book(CommentaryKind.Tyndale, "Orin Older"), Book(CommentaryKind.Tyndale, "Lena Newer"), Book(CommentaryKind.Alter, "Robert Alter")]));
    }
}
